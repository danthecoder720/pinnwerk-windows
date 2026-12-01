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

## Funktionen

Gleicher Stand wie die Mac-App (Phasen 0–11 plus Papierkorb, Gestalten, Vorlagen, Mindmap, Kanban, Schnell-Notiz, Teilen):

- Boards und Unterboards (als Karte auf der Fläche), Verknüpfungen, Farbe und Symbol je Board
- Text-, Notiz-, Aufgaben-, Link-, Bild-, Audio- und Farbkarten, Sticker, Formen, Rahmen, Spalten
- Tabelle mit Summen, Zeitstrahl, Kanban, Mindmap (Tab / Enter)
- Pfeile zwischen Karten, Stifte (Fineliner, Marker, Leuchtstift) und Radierer
- „Unsortiert“ je Board, Schnell-Notiz mit Strg+Alt+N, „Senden an“ im Explorer
- Aufgaben mit Fälligkeit und Erinnerung (solange Pinnwerk läuft)
- Linkvorschau (Titel und Bild), Spotify-Links öffnen die Spotify-App
- Hintergrund je Board (Punkte, Linien, Karo, leer, Farbe, Bild), Schriftart je Karte
- Anordnen, Ausrichten, Hilfslinien, Alt-Ziehen dupliziert, Reihenfolge
- Einfügen mit Verstand (Links, Tabellen, Listen), Kopieren und Einsetzen
- Papierkorb (30 Tage), Sicherung als Datei, tägliche automatische Sicherung, Vorlagen

## Unterschiede zur Mac-App

- Kein Siri und keine Kurzbefehle-App (gibt es unter Windows nicht). Ersatz: `Pinnwerk.exe --note "Text"`.
- Statt des Teilen-Menüs von macOS gibt es „Senden an“ im Explorer (Menü „…“ → „Schnell-Notiz und Senden an“).
- Erinnerungen erscheinen als Fenster in Pinnwerk, nicht als Windows-Mitteilung, und nur, solange die App läuft.
- Spotify spielt in der Spotify-App, nicht in der Karte.

## Phasen

| Phase | Inhalt | Stand |
| --- | --- | --- |
| W1 | Boards, Fläche mit Zoom, Text- und Notizkarten, Rückgängig, sicheres Speichern | fertig |
| W2 | Pfeile, Spalten, Unterboards als Karten, Unsortiert | fertig |
| W3 | Bilder, Links mit Vorschau, Audio | fertig |
| W4 | Stift und Radierer | fertig |
| W5 | Aufgaben, Farbkarten, Erinnerungen, Gestalten | fertig |
| W5+ | Papierkorb, Sicherung, Vorlagen, Strukturkarten, Mindmap, Schnell-Notiz, Senden an | fertig |
| W6 | Feinschliff, Installer, kleinere Datei | offen |
