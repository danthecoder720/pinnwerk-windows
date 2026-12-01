using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Pinnwerk.Core;

namespace Pinnwerk.App;

/// Startpunkt.
///   Pinnwerk.exe datei1 datei2 …   Dateien nach „Unsortiert“ (so ruft „Senden an“ die App auf)
///   Pinnwerk.exe --note "Text"     Schnell-Notiz nach „Unsortiert“
/// Läuft Pinnwerk schon, bekommt die laufende Instanz die Dateien bzw. die Notiz.
///
/// Zusätzliche Schalter für Prüfläufe (nie mit echten Daten benutzen):
///   --snapshot datei.png   Fenster zeichnen, als Bild speichern, beenden
///   --dark / --light       Erscheinungsbild erzwingen
///   --details / --inbox    Detailbereich / „Unsortiert“ offen
///   --board Name           dieses Board öffnen
///   --select               erste Karte auswählen
///   --tool pen|arrow       Werkzeug wählen
///   --trash / --templates / --quicknote   Dialog bzw. Schnell-Notiz offen
///   --selftest             Bedienung mit künstlichen Maus- und Tastenereignissen prüfen (Exit-Code 0/1)
static class Program
{
    public static Options Opt { get; private set; } = new();
    static Mutex? single;
    /// Ergebnis des Selbsttests; Avalonia setzt Environment.ExitCode beim Beenden zurück.
    public static int ExitCode;

    [STAThread]
    public static int Main(string[] args)
    {
        Opt = Options.Parse(args);
        if (Opt.Snapshot is null && !Opt.SelfTest)
        {
            // Nur eine Instanz pro Datenordner: eine zweite gibt ihre Aufgabe weiter und beendet sich.
            var store = Store.DefaultPath();
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(store).ToLowerInvariant())))[..16];
            single = new Mutex(true, $"Local\\Pinnwerk-{hash}", out var first);
            if (!first)
            {
                try { Incoming.Write(Path.GetDirectoryName(Path.GetFullPath(store))!, new Incoming.Request(Opt.Note, Opt.Files, true)); }
                catch (Exception) { }
                return 0;
            }
        }
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        GC.KeepAlive(single);
        return Opt.SelfTest ? ExitCode : Environment.ExitCode;
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
}

sealed class Options
{
    public string? Snapshot, Theme, Board, Note;
    public Tool? Tool;
    public bool Details, Inbox, Select, SelfTest, Trash, Templates, QuickNote;
    public List<string> Files = new();
    public double Width = 1440, Height = 900;

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--snapshot" when i + 1 < args.Length: o.Snapshot = args[++i]; break;
                case "--board" when i + 1 < args.Length: o.Board = args[++i]; break;
                case "--note" when i + 1 < args.Length: o.Note = args[++i]; break;
                case "--tool" when i + 1 < args.Length:
                    o.Tool = args[++i] switch { "pen" => global::Pinnwerk.App.Tool.Pen, "arrow" => global::Pinnwerk.App.Tool.Arrow, "eraser" => global::Pinnwerk.App.Tool.Eraser, _ => global::Pinnwerk.App.Tool.Select };
                    break;
                case "--dark": o.Theme = "dark"; break;
                case "--light": o.Theme = "light"; break;
                case "--details": o.Details = true; break;
                case "--inbox": o.Inbox = true; break;
                case "--select": o.Select = true; break;
                case "--selftest": o.SelfTest = true; break;
                case "--trash": o.Trash = true; break;
                case "--templates": o.Templates = true; break;
                case "--quicknote": o.QuickNote = true; break;
                case "--size" when i + 1 < args.Length:
                    var p = args[++i].Split('x');
                    o.Width = double.Parse(p[0]); o.Height = double.Parse(p[1]);
                    break;
                default:
                    if (!args[i].StartsWith("--") && File.Exists(args[i])) o.Files.Add(Path.GetFullPath(args[i]));
                    break;
            }
        }
        return o;
    }
}
