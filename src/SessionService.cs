using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.ServiceProcess;

namespace BgInfoReloaded;

/// <summary>
/// Der Dienst des Terminalserver-Modus (BGInfo-Reloaded.exe --service, als SYSTEM): bedient alle Sitzungen, ohne
/// dass je Benutzer ein Task oder eine --watch-Instanz laeuft.
/// - Anmelden und Wiederverbinden (RDP/Citrix, auch mit anderer Aufloesung) meldet Windows dem Dienst; dann wird
///   diese eine Sitzung gerendert. Zusaetzlich alle terminalServer.refreshMinutes alle aktiven Sitzungen.
/// - Gerendert wird in der Sitzung selbst: der Dienst startet dort kurz "BGInfo-Reloaded.exe --session-render"
///   (Token des Benutzers, niedrige Prioritaet, hoechstens terminalServer.maxParallel gleichzeitig). Der Prozess
///   setzt das Bild und endet - es bleibt nichts im Speicher.
/// - Sitzungen ohne Desktop (veroeffentlichte Anwendungen: kein explorer.exe) werden uebersprungen.
/// - Werte des Rechners (WMI, Ereignisprotokoll, HKLM, Netz) ermittelt der Dienst einmal je Durchlauf
///   (<see cref="MachineValues"/>); Selbst-Update und Inventar macht er statt der Sitzungen (sofern nicht anders
///   eingestellt).
/// Nicht in den Editor eingebunden (braucht ServiceBase).
/// </summary>
public sealed class SessionService : ServiceBase
{
    private readonly string? _configSource;
    private readonly object _cycleLock = new();
    private readonly ConcurrentDictionary<int, bool> _queued = new();
    private readonly CancellationTokenSource _stopping = new();
    private Timer? _timer;
    private SemaphoreSlim _parallel = new(4);
    private int _maxParallel = 4;

    /// <summary>Werte des Rechners nur neu ermitteln, wenn die abgelegten aelter sind (Anmeldewelle am Morgen).</summary>
    private static readonly TimeSpan MachineValuesFresh = TimeSpan.FromMinutes(10);

    /// <summary>So lange darf ein Lauf in einer Sitzung dauern, dann wird er beendet.</summary>
    private static readonly TimeSpan RenderTimeout = TimeSpan.FromMinutes(3);

    public SessionService(string? configSource)
    {
        _configSource = configSource;
        ServiceName = TerminalServer.ServiceName;
        CanHandleSessionChangeEvent = true;
        CanShutdown = true;
        CanStop = true;
        AutoLog = false;
    }

    /// <summary>Einstieg aus Program.Main bei --service.</summary>
    public static int RunAsService(string[] args, string? configSource)
    {
        RunLog.Start(args, TerminalServer.LogFile);
        // Als SYSTEM darf der Dienst die Ereignisquelle selbst eintragen (z. B. nach einem Update von vor 2.34.0).
        if (!EventLogWriter.IsRegistered())
        {
            try
            {
                Console.WriteLine(EventLogWriter.Register());
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                // ohne Quelle geht es auch - siehe EventLogWriter
            }
        }
        Run(new SessionService(configSource));
        return 0;
    }

    protected override void OnStart(string[] args)
    {
        Console.WriteLine(L.T($"Dienst gestartet (Version {GitHubUpdater.CurrentVersion}), Konfiguration: {_configSource ?? "Suche wie ohne --config"}",
            $"Service started (version {GitHubUpdater.CurrentVersion}), configuration: {_configSource ?? "search as without --config"}"));
        SecureServiceDirectory();
        // Erster Durchlauf kurz nach dem Start - beim Systemstart ist ohnehin noch niemand angemeldet.
        _timer = new Timer(_ => TimerCycle(), null, TimeSpan.FromSeconds(15), Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// Der Ordner des Diensts: schreiben duerfen nur SYSTEM und Administratoren, lesen alle (die Sitzungen lesen die
    /// Werte des Rechners). Unter %ProgramData% duerfte sonst jeder Benutzer Dateien anlegen.
    /// </summary>
    private static void SecureServiceDirectory()
    {
        try
        {
            var directory = new DirectoryInfo(TerminalServer.ServiceDirectory);
            directory.Create();
            var security = new System.Security.AccessControl.DirectorySecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            const System.Security.AccessControl.InheritanceFlags inherit =
                System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit;
            void Allow(System.Security.Principal.WellKnownSidType sid, System.Security.AccessControl.FileSystemRights rights) =>
                security.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
                    new System.Security.Principal.SecurityIdentifier(sid, null), rights, inherit,
                    System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Allow));
            Allow(System.Security.Principal.WellKnownSidType.LocalSystemSid, System.Security.AccessControl.FileSystemRights.FullControl);
            Allow(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid, System.Security.AccessControl.FileSystemRights.FullControl);
            Allow(System.Security.Principal.WellKnownSidType.BuiltinUsersSid, System.Security.AccessControl.FileSystemRights.ReadAndExecute);
            directory.SetAccessControl(security);
            // Was ein Benutzer vorher dort angelegt haben koennte, gilt nicht.
            foreach (var file in directory.GetFiles("*.tmp"))
            {
                file.Delete();
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine(L.T($"Warnung: Rechte für {TerminalServer.ServiceDirectory} nicht gesetzt: {ex.Message}",
                $"Warning: permissions for {TerminalServer.ServiceDirectory} not set: {ex.Message}"));
        }
    }

    protected override void OnStop() => Shutdown(L.T("Dienst wird beendet.", "Service is stopping."));

    protected override void OnShutdown() => Shutdown(L.T("Windows wird heruntergefahren.", "Windows is shutting down."));

    private void Shutdown(string reason)
    {
        Console.WriteLine(reason);
        _stopping.Cancel();
        _timer?.Dispose();
    }

    protected override void OnSessionChange(SessionChangeDescription change)
    {
        switch (change.Reason)
        {
            case SessionChangeReason.SessionLogon:
                Queue(change.SessionId, L.T("Anmeldung", "logon"), waitForDesktop: true);
                break;
            case SessionChangeReason.RemoteConnect:
            case SessionChangeReason.ConsoleConnect:
                // Wiederverbinden - oft von einem anderen Client mit anderer Aufloesung.
                Queue(change.SessionId, L.T("Wiederverbunden", "reconnected"), waitForDesktop: false);
                break;
        }
    }

    private void TimerCycle()
    {
        var minutes = 0;
        try
        {
            minutes = FullCycle();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(L.T($"Durchlauf fehlgeschlagen: {ex.Message}", $"Cycle failed: {ex.Message}"));
            minutes = 30;
        }
        // Der Dienst laeuft wochenlang - je Durchlauf ein Eintrag im Ereignisprotokoll (eventLog.level).
        RunLog.WriteEvent(failed: false);
        if (_stopping.IsCancellationRequested)
        {
            return;
        }
        // 0 = nur bei Anmelden/Wiederverbinden; der Dienst schaut trotzdem einmal am Tag nach Updates.
        var next = minutes > 0 ? TimeSpan.FromMinutes(minutes) : TimeSpan.FromHours(24);
        try
        {
            _timer?.Change(next, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // beim Beenden
        }
    }

    /// <summary>Regelmaessiger Durchlauf: Update, Inventar, Werte des Rechners, alle aktiven Sitzungen. Liefert das Intervall.</summary>
    private int FullCycle()
    {
        RunLog.Rotate();
        AppConfig config;
        lock (_cycleLock)
        {
            config = PrepareMachine(full: true);
        }
        RunLog.EventLevel = config.EventLog.Level;
        var settings = config.TerminalServer ?? new TerminalServerConfig();
        if (_stopping.IsCancellationRequested)
        {
            return settings.RefreshMinutes;
        }

        var sessions = ActiveDesktopSessions();
        Console.WriteLine(settings.RefreshMinutes > 0
            ? L.T($"Durchlauf: {sessions.Count} Sitzung(en) mit Desktop, nächster in {settings.RefreshMinutes} min.",
                $"Cycle: {sessions.Count} session(s) with desktop, next in {settings.RefreshMinutes} min.")
            : L.T($"Durchlauf: {sessions.Count} Sitzung(en) mit Desktop (sonst nur bei Anmelden/Wiederverbinden).",
                $"Cycle: {sessions.Count} session(s) with desktop (otherwise only at logon/reconnect)."));
        foreach (var session in sessions)
        {
            Queue(session, null, waitForDesktop: false);
        }
        return settings.RefreshMinutes;
    }

    /// <summary>
    /// Laedt die Konfiguration und legt die Werte des Rechners ab (bei <paramref name="full"/> immer, sonst nur, wenn
    /// sie aelter als 10 Minuten sind); bei <paramref name="full"/> ausserdem Selbst-Update und Inventar.
    /// </summary>
    private AppConfig PrepareMachine(bool full)
    {
        var refresh = full || MachineValues.FileAge() is not { } age || age > MachineValuesFresh;
        var recorder = refresh ? MachineValues.StartRecording() : null;
        MachineValues.Current = recorder;
        try
        {
            var (config, source) = AppConfig.Load(_configSource);
            var settings = config.TerminalServer ?? new TerminalServerConfig();
            ApplyParallel(settings.MaxParallel);

            // Ordner (update.path) oder, ohne Ordner, GitHub (update.repo, hoechstens alle 20 Stunden).
            if (full && !settings.SessionUpdate && config.Update.Auto)
            {
                EntryPoint.RunAutomaticUpdate(config);
                if (NewerVersionOnDisk() is { } newer)
                {
                    Console.WriteLine(L.T($"Im Programmordner liegt jetzt Version {newer}.", $"The program folder now contains version {newer}."));
                    RestartForUpdate();
                }
            }

            if (recorder != null)
            {
                // Dieselben Zeilen wie in den Sitzungen - so steht genau das in der Datei, was gebraucht wird.
                var panelAllowed = config.Hosts.Allows(new[] { Environment.MachineName, new ValueResolver().Expand("{fqdn}") }, out _);
                var lines = panelAllowed ? SystemInfoCollector.Collect(config) : new List<InfoLine>();
                if (full && !settings.SessionInventory)
                {
                    // Ein Bericht fuer den Rechner (als SYSTEM) statt je Benutzer - auf einem Terminalserver
                    // ueberschrieben sich sonst die Sitzungen gegenseitig die Datei <Rechner>.json.
                    InventoryReport.WriteConfigured(config, source, panelAllowed ? lines : null);
                }
                if (recorder.TrySave())
                {
                    Console.WriteLine(L.T($"Werte des Rechners abgelegt: {recorder.Count} ({MachineValues.FilePath})", $"Computer values stored: {recorder.Count} ({MachineValues.FilePath})"));
                }
            }
            return config;
        }
        finally
        {
            MachineValues.Current = null;
        }
    }

    /// <summary>Die Version der exe auf der Platte, wenn sie hoeher ist als die laufende - sonst null.</summary>
    private static Version? NewerVersionOnDisk()
    {
        try
        {
            var text = FileVersionInfo.GetVersionInfo(Environment.ProcessPath!).FileVersion;
            return Version.TryParse(text, out var onDisk) && onDisk > GitHubUpdater.CurrentVersion ? onDisk : null;
        }
        catch
        {
            return null;
        }
    }

    private void ApplyParallel(int maxParallel)
    {
        maxParallel = Math.Clamp(maxParallel, 1, 32);
        if (maxParallel != _maxParallel)
        {
            // Laufende Starts behalten ihren alten Zaehler; neue nehmen den neuen.
            _parallel = new SemaphoreSlim(maxParallel);
            _maxParallel = maxParallel;
        }
    }

    /// <summary>
    /// Das Update hat eine neue exe hingelegt: der Dienst endet mit Fehlercode, die Dienststeuerung startet ihn nach
    /// einer Minute mit der neuen Version (Wiederherstellung, siehe TerminalServer.Register).
    /// </summary>
    private void RestartForUpdate()
    {
        Console.WriteLine(L.T("Neue Version geholt - der Dienst beendet sich und wird mit ihr neu gestartet.", "New version fetched - the service exits and is restarted with it."));
        ExitCode = 1;
        _stopping.Cancel();
        Task.Run(Stop);
    }

    /// <summary>Eine Sitzung zum Rendern vormerken; ist sie schon vorgemerkt oder in Arbeit, wird sie danach noch einmal gerendert.</summary>
    private void Queue(int sessionId, string? reason, bool waitForDesktop)
    {
        if (sessionId <= 0 || _stopping.IsCancellationRequested)
        {
            return;
        }
        if (!_queued.TryAdd(sessionId, false))
        {
            _queued[sessionId] = true; // noch einmal, wenn der laufende fertig ist
            return;
        }
        if (reason != null)
        {
            Console.WriteLine(L.T($"Sitzung {sessionId}: {reason}.", $"Session {sessionId}: {reason}."));
        }
        _ = Task.Run(async () =>
        {
            try
            {
                do
                {
                    _queued[sessionId] = false;
                    if (waitForDesktop && !await WaitForDesktop(sessionId))
                    {
                        Console.WriteLine(L.T($"Sitzung {sessionId}: kein Desktop (veröffentlichte Anwendung oder abgemeldet) - übersprungen.",
                            $"Session {sessionId}: no desktop (published application or logged off) - skipped."));
                        break;
                    }
                    waitForDesktop = false;
                    if (reason != null)
                    {
                        // Einzelne Sitzung ausserhalb eines Durchlaufs: Werte des Rechners nur auffrischen, wenn noetig.
                        lock (_cycleLock)
                        {
                            PrepareMachine(full: false);
                        }
                    }
                    await RenderSession(sessionId);
                }
                while (_queued.TryGetValue(sessionId, out var again) && again && !_stopping.IsCancellationRequested);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(L.T($"Sitzung {sessionId}: {ex.Message}", $"Session {sessionId}: {ex.Message}"));
            }
            finally
            {
                _queued.TryRemove(sessionId, out _);
            }
        });
    }

    /// <summary>Nach der Anmeldung warten, bis der Desktop (explorer.exe) da ist - hoechstens 3 Minuten.</summary>
    private async Task<bool> WaitForDesktop(int sessionId)
    {
        for (var i = 0; i < 36 && !_stopping.IsCancellationRequested; i++)
        {
            if (HasDesktop(sessionId))
            {
                // Explorer braucht nach dem Start noch einen Moment, bis er ein neues Hintergrundbild annimmt.
                await Task.Delay(TimeSpan.FromSeconds(5), _stopping.Token);
                return true;
            }
            await Task.Delay(TimeSpan.FromSeconds(5), _stopping.Token);
        }
        return false;
    }

    private async Task RenderSession(int sessionId)
    {
        var semaphore = _parallel;
        await semaphore.WaitAsync(_stopping.Token);
        try
        {
            if (!IsActive(sessionId) || !HasDesktop(sessionId))
            {
                return;
            }
            var exe = Environment.ProcessPath ?? throw new InvalidOperationException(L.T("Pfad der exe unbekannt.", "Path of the exe unknown."));
            var arguments = TerminalServer.SessionRenderArgument + (_configSource != null ? $" --config \"{_configSource}\"" : "");
            var watch = Stopwatch.StartNew();
            var exitCode = SessionProcess.RunAsUser(sessionId, exe, arguments, RenderTimeout);
            Console.WriteLine(exitCode switch
            {
                null => L.T($"Sitzung {sessionId} ({UserOf(sessionId)}): nach {RenderTimeout.TotalMinutes:0} min abgebrochen.",
                    $"Session {sessionId} ({UserOf(sessionId)}): aborted after {RenderTimeout.TotalMinutes:0} min."),
                0 => L.T($"Sitzung {sessionId} ({UserOf(sessionId)}): gerendert in {watch.Elapsed.TotalSeconds:0.0} s.",
                    $"Session {sessionId} ({UserOf(sessionId)}): rendered in {watch.Elapsed.TotalSeconds:0.0} s."),
                _ => L.T($"Sitzung {sessionId} ({UserOf(sessionId)}): Lauf endete mit Exit-Code {exitCode} - Details im Log des Benutzers.",
                    $"Session {sessionId} ({UserOf(sessionId)}): run ended with exit code {exitCode} - details in the user's log.")
            });
            // Kleine Pause, damit nicht alle Sitzungen im selben Augenblick starten.
            await Task.Delay(250, _stopping.Token);
        }
        catch (OperationCanceledException)
        {
            // Dienst endet
        }
        catch (Win32Exception ex)
        {
            Console.Error.WriteLine(L.T($"Sitzung {sessionId}: Start in der Sitzung fehlgeschlagen: {ex.Message}", $"Session {sessionId}: start in the session failed: {ex.Message}"));
        }
        finally
        {
            semaphore.Release();
        }
    }

    private static string UserOf(int sessionId) => SessionProcess.UserName(sessionId) ?? "?";

    private static bool IsActive(int sessionId) => SessionProcess.ActiveSessions().Contains(sessionId);

    private static bool HasDesktop(int sessionId)
    {
        var explorers = Process.GetProcessesByName("explorer");
        try
        {
            return explorers.Any(process => process.SessionId == sessionId);
        }
        finally
        {
            foreach (var process in explorers)
            {
                process.Dispose();
            }
        }
    }

    private static List<int> ActiveDesktopSessions() =>
        SessionProcess.ActiveSessions().Where(HasDesktop).ToList();
}

/// <summary>Sitzungen auflisten und einen Prozess mit dem Token des angemeldeten Benutzers in einer Sitzung starten.</summary>
internal static class SessionProcess
{
    private const int WTSActive = 0;
    private const int WTSUserName = 5;
    private const int WTSDomainName = 7;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WTS_SESSION_INFO
    {
        public int SessionId;
        public IntPtr WinStationName;
        public int State;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess, hThread;
        public int dwProcessId, dwThreadId;
    }

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSEnumerateSessions(IntPtr server, int reserved, int version, out IntPtr sessionInfo, out int count);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr memory);

    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool WTSQuerySessionInformation(IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytes);

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQueryUserToken(int sessionId, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DuplicateTokenEx(IntPtr token, uint access, IntPtr attributes, int impersonationLevel, int tokenType, out IntPtr newToken);

    [DllImport("userenv.dll", SetLastError = true)]
    private static extern bool CreateEnvironmentBlock(out IntPtr environment, IntPtr token, bool inherit);

    [DllImport("userenv.dll", SetLastError = true)]
    private static extern bool DestroyEnvironmentBlock(IntPtr environment);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessAsUser(IntPtr token, string? application, System.Text.StringBuilder commandLine, IntPtr processAttributes,
        IntPtr threadAttributes, bool inheritHandles, uint creationFlags, IntPtr environment, string? currentDirectory, ref STARTUPINFO startupInfo,
        out PROCESS_INFORMATION processInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(IntPtr process, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    /// <summary>Kennungen aller aktiven (verbundenen, angemeldeten) Sitzungen ausser Sitzung 0.</summary>
    public static List<int> ActiveSessions()
    {
        var result = new List<int>();
        if (!WTSEnumerateSessions(IntPtr.Zero, 0, 1, out var buffer, out var count))
        {
            return result;
        }
        try
        {
            var size = Marshal.SizeOf<WTS_SESSION_INFO>();
            for (var i = 0; i < count; i++)
            {
                var info = Marshal.PtrToStructure<WTS_SESSION_INFO>(buffer + i * size);
                if (info.SessionId > 0 && info.State == WTSActive && !string.IsNullOrEmpty(UserName(info.SessionId)))
                {
                    result.Add(info.SessionId);
                }
            }
        }
        finally
        {
            WTSFreeMemory(buffer);
        }
        return result;
    }

    /// <summary>DOMAENE\Benutzer der Sitzung, oder null.</summary>
    public static string? UserName(int sessionId)
    {
        var user = QueryString(sessionId, WTSUserName);
        if (string.IsNullOrEmpty(user))
        {
            return null;
        }
        var domain = QueryString(sessionId, WTSDomainName);
        return string.IsNullOrEmpty(domain) ? user : $"{domain}\\{user}";
    }

    private static string? QueryString(int sessionId, int infoClass)
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, sessionId, infoClass, out var buffer, out _))
        {
            return null;
        }
        try
        {
            return Marshal.PtrToStringUni(buffer);
        }
        finally
        {
            WTSFreeMemory(buffer);
        }
    }

    /// <summary>
    /// Startet die exe als angemeldeter Benutzer in seiner Sitzung (Desktop winsta0\default, ohne Fenster, niedrige
    /// Prioritaet) und wartet auf das Ende. Liefert den Exit-Code, null bei Zeitueberschreitung (dann beendet).
    /// Braucht SYSTEM (WTSQueryUserToken).
    /// </summary>
    public static int? RunAsUser(int sessionId, string exe, string arguments, TimeSpan timeout)
    {
        if (!WTSQueryUserToken(sessionId, out var userToken))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        IntPtr primary = IntPtr.Zero, environment = IntPtr.Zero;
        try
        {
            const uint MAXIMUM_ALLOWED = 0x02000000;
            const int SecurityIdentification = 1, TokenPrimary = 1;
            if (!DuplicateTokenEx(userToken, MAXIMUM_ALLOWED, IntPtr.Zero, SecurityIdentification, TokenPrimary, out primary))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            if (!CreateEnvironmentBlock(out environment, primary, false))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            const uint CREATE_UNICODE_ENVIRONMENT = 0x400, BELOW_NORMAL_PRIORITY_CLASS = 0x4000, CREATE_NO_WINDOW = 0x08000000;
            var startup = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), lpDesktop = @"winsta0\default" };
            var commandLine = new System.Text.StringBuilder($"\"{exe}\" {arguments}");
            if (!CreateProcessAsUser(primary, exe, commandLine, IntPtr.Zero, IntPtr.Zero, false,
                    CREATE_UNICODE_ENVIRONMENT | BELOW_NORMAL_PRIORITY_CLASS | CREATE_NO_WINDOW, environment,
                    Path.GetDirectoryName(exe), ref startup, out var process))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            try
            {
                const uint WAIT_TIMEOUT = 0x102;
                if (WaitForSingleObject(process.hProcess, (uint)timeout.TotalMilliseconds) == WAIT_TIMEOUT)
                {
                    TerminateProcess(process.hProcess, 1);
                    return null;
                }
                return GetExitCodeProcess(process.hProcess, out var code) ? (int)code : -1;
            }
            finally
            {
                CloseHandle(process.hThread);
                CloseHandle(process.hProcess);
            }
        }
        finally
        {
            if (environment != IntPtr.Zero)
            {
                DestroyEnvironmentBlock(environment);
            }
            if (primary != IntPtr.Zero)
            {
                CloseHandle(primary);
            }
            CloseHandle(userToken);
        }
    }
}
