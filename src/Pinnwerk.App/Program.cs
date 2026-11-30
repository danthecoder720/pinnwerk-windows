using Avalonia;

namespace Pinnwerk.App;

/// Startpunkt. Zusätzliche Schalter für Prüfläufe (nie mit echten Daten benutzen):
///   --snapshot datei.png   Fenster zeichnen, als Bild speichern, beenden
///   --dark / --light       Erscheinungsbild erzwingen
///   --details              Detailbereich offen
///   --select               erste Karte auswählen
///   --selftest             Bedienung mit künstlichen Maus- und Tastenereignissen prüfen (Exit-Code 0/1)
static class Program
{
    public static Options Opt { get; private set; } = new();

    [STAThread]
    public static int Main(string[] args)
    {
        Opt = Options.Parse(args);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return Environment.ExitCode;
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
}

sealed class Options
{
    public string? Snapshot;
    public string? Theme;
    public bool Details, Select, SelfTest;
    public double Width = 1440, Height = 900;

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--snapshot" when i + 1 < args.Length: o.Snapshot = args[++i]; break;
                case "--dark": o.Theme = "dark"; break;
                case "--light": o.Theme = "light"; break;
                case "--details": o.Details = true; break;
                case "--select": o.Select = true; break;
                case "--selftest": o.SelfTest = true; break;
                case "--size" when i + 1 < args.Length:
                    var p = args[++i].Split('x');
                    o.Width = double.Parse(p[0]); o.Height = double.Parse(p[1]);
                    break;
            }
        }
        return o;
    }
}
