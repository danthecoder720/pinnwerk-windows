# Pinnwerk für Windows

Windows-Fassung von Pinnwerk, gebaut mit .NET 11, Avalonia 11.3 und FluentAvalonia 2.5 (Windows-11-Look).

## Auf dem PC starten

1. `publish/Pinnwerk-Windows-x64.zip` auf den PC kopieren und entpacken.
2. `Pinnwerk.exe` doppelklicken. Es muss nichts installiert werden, .NET steckt in der Datei.
3. Windows SmartScreen warnt beim ersten Start, weil die Datei nicht signiert ist:
   „Weitere Informationen“ → „Trotzdem ausführen“.

Die Daten liegen unter `%APPDATA%\Pinnwerk\pinnwerk.json` (daneben `pinnwerk.json.bak` als Sicherung
der vorigen Fassung). Menü „…“ → „Datenordner öffnen“ zeigt den Ordner.

## Auf dem Mac bauen und prüfen

```bash
dotnet run --project tests/Pinnwerk.Tests                      # Kern-Tests, eigene Temp-Ordner
PINNWERK_DATA=/tmp/pw/p.json PINNWERK_SEED=1 dotnet src/Pinnwerk.App/bin/Debug/net11.0/Pinnwerk.dll --selftest
dotnet publish src/Pinnwerk.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish/win-x64
```

`PINNWERK_DATA` lenkt die App auf eine Testdatei; der Selbsttest läuft ohne sie gar nicht los.

## Phasen

| Phase | Inhalt | Stand |
| --- | --- | --- |
| W1 | Boards, Fläche mit Zoom, Text- und Notizkarten, Rückgängig, sicheres Speichern | fertig |
| W2 | Pfeile, Spalten, Unterboards als Karten, Unsortiert | offen |
| W3 | Bilder, Links mit Vorschau, Audio | offen |
| W4 | Stift | offen |
| W5 | Aufgaben, Farbkarten, Erinnerungen | offen |
| W6 | Feinschliff, Installer, kleinere Datei | offen |
