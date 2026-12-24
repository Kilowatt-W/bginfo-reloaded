# Bildschirmfotos / Screenshots

Die Bilder in `README.md`/`README.en.md` zeigen nur erfundene Werte aus `demo.json` – kein Platzhalter liest
Daten des Rechners. / The images in `README.md`/`README.en.md` show only made-up values from `demo.json` – no
placeholder reads data of the computer.

**Panel (`panel.jpg`):**

```powershell
.\publish_tmp\BGInfo-Reloaded.exe --config .\docs\screenshots\demo.json --preview panel.png
```

Danach auf 1600 Pixel Breite verkleinern und als JPEG speichern. / Then scale it down to 1600 pixels wide and
save it as JPEG.

**Editor (`editor.png`):** `.\publish_tmp\BGInfo-Reloaded-Editor.exe .\docs\screenshots\demo.json`, Fenster auf
1800 × 1100 und abfotografieren. / Set the window to 1800 × 1100 and take a screenshot.

Vor dem Einchecken prüfen / check before committing: die Spalte „Wert“ der Platzhalterliste und die Statuszeile
(„Rechner: …“) zeigen Werte des eigenen Rechners – übermalen bzw. durch den Demo-Namen `PC-4711` ersetzen. / The
“Wert” column of the placeholder list and the status bar (“Rechner: …”) show values of your own computer – paint
them over or replace them with the demo name `PC-4711`.
