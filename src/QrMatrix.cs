using QRCoder;

namespace BgInfoReloaded;

/// <summary>
/// Erzeugt die Module eines QR-Codes ueber QRCoder (MIT). Nur die Matrix kommt von dort - gezeichnet
/// wird selbst mit GDI+ (<see cref="WallpaperRenderer"/>), damit Groesse und Kanten exakt auf ganze
/// Pixel fallen.
/// </summary>
public static class QrMatrix
{
    /// <summary>
    /// Die Module samt Ruhezone (4 Module je Seite), true = dunkel; [Zeile, Spalte]. Fehlerkorrektur M
    /// (etwa 15 %): reicht fuer einen Bildschirm, der Code bleibt kleiner als mit Q oder H.
    /// Null, wenn der Text leer ist oder nicht in einen QR-Code passt.
    /// </summary>
    public static bool[,]? TryCreate(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }
        try
        {
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
            var rows = data.ModuleMatrix;
            var size = rows.Count;
            var matrix = new bool[size, size];
            for (var row = 0; row < size; row++)
            {
                for (var column = 0; column < size; column++)
                {
                    matrix[row, column] = rows[row][column];
                }
            }
            return matrix;
        }
        catch
        {
            return null; // z. B. Text laenger als die groesste QR-Version fasst
        }
    }
}
