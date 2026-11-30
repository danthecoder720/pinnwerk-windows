using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using FluentAvalonia.Styling;
using Pinnwerk.Core;

namespace Pinnwerk.App;

public sealed class App : Application
{
    public override void Initialize()
    {
        Name = "Pinnwerk";
        // Windows: Akzentfarbe und Hell/Dunkel aus den Systemeinstellungen.
        // Auf dem Mac (nur Prüfläufe) wird das Windows-Standardblau genommen.
        Styles.Add(new FluentAvaloniaTheme
        {
            PreferSystemTheme = true,
            PreferUserAccentColor = OperatingSystem.IsWindows(),
            CustomAccentColor = OperatingSystem.IsWindows() ? null : Color.Parse("#0078D4"),
        });
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var opt = Program.Opt;
        if (opt.Theme == "dark") RequestedThemeVariant = ThemeVariant.Dark;
        if (opt.Theme == "light") RequestedThemeVariant = ThemeVariant.Light;

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var store = new Store(Store.DefaultPath());
            var data = store.Load();
            if (data.Boards.Count == 0 && Environment.GetEnvironmentVariable("PINNWERK_SEED") == "1")
                data = SeedData.Create();
            desktop.MainWindow = new MainWindow(store, data, opt);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
