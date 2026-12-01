using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using FluentAvalonia.UI.Controls;
using Pinnwerk.Core;

namespace Pinnwerk.App;

/// Papierkorb, Sicherungen und Vorlagen.
sealed partial class MainWindow
{
    int openDialogs;
    bool dialogOpen => openDialogs > 0;

    /// Zeigt einen Dialog. Liegt schon einer offen (z. B. beim Schließen des vorigen), wird kurz gewartet.
    async Task<ContentDialogResult> Show(ContentDialog d)
    {
        openDialogs++;
        try
        {
            for (int i = 0; i < 20 && openDialogs > 1 && TopLevel.GetTopLevel(this) is not null; i++) await Task.Delay(50);
            return await d.ShowAsync(this);
        }
        finally { openDialogs--; }
    }

    // MARK: Papierkorb

    async void ShowTrash()
    {
        EndEdit();
        var list = new StackPanel { Spacing = 8, Width = 480 };
        var d = new ContentDialog { Title = "Papierkorb", Content = new ScrollViewer { Content = list, MaxHeight = 460 }, CloseButtonText = "Schließen" };
        void Fill()
        {
            list.Children.Clear();
            Trash.Purge(ed.Data, DateTime.UtcNow);
            var items = ed.Data.Trash.OrderByDescending(t => t.DeletedAt).ToList();
            list.Children.Add(new TextBlock
            {
                Text = "Gelöschte Karten und Boards bleiben 30 Tage hier, dann werden sie endgültig entfernt.",
                TextWrapping = TextWrapping.Wrap, Opacity = 0.7, Margin = new Thickness(0, 0, 0, 6),
            });
            if (items.Count == 0)
            {
                list.Children.Add(new TextBlock { Text = "Der Papierkorb ist leer.", Opacity = 0.6, Margin = new Thickness(0, 12) });
                d.PrimaryButtonText = "";
                return;
            }
            foreach (var t in items)
            {
                var row = new DockPanel { Margin = new Thickness(0, 2) };
                var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
                var restore = new Button { Content = "Zurückholen" };
                restore.Click += (_, _) =>
                {
                    ed.RestoreTrash(t);
                    ShowNotice(t.Kind == "board" ? $"„{t.Title}“ ist wieder da." : "Wiederhergestellt.");
                    Fill();
                };
                var forever = Build.IconButton(Icons.Trash, "Endgültig löschen", async () =>
                {
                    d.Hide();
                    if (await ConfirmForever($"„{t.Title}“ endgültig löschen?", "Das lässt sich nicht rückgängig machen.")) ed.DeleteTrashForever(t);
                    ShowTrash();
                });
                buttons.Children.Add(restore);
                buttons.Children.Add(forever);
                DockPanel.SetDock(buttons, Dock.Right);
                row.Children.Add(buttons);
                var text = new StackPanel { Spacing = 2 };
                text.Children.Add(new TextBlock { Text = t.Title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                var what = t.Kind == "board" ? $"Board mit {t.CardCount} {(t.CardCount == 1 ? "Karte" : "Karten")}" : $"{t.CardCount} {(t.CardCount == 1 ? "Karte" : "Karten")} aus „{t.OriginName}“";
                text.Children.Add(new TextBlock { Text = $"{what} · {Trash.Age(t.DeletedAt, DateTime.UtcNow)}", FontSize = 12, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis });
                row.Children.Add(text);
                list.Children.Add(row);
            }
            d.PrimaryButtonText = "Papierkorb leeren …";
        }
        Fill();
        d.PrimaryButtonClick += (s, e) => { e.Cancel = true; _ = EmptyTrash(d); };
        await Show(d);
    }

    async Task EmptyTrash(ContentDialog d)
    {
        d.Hide();
        var n = ed.Data.Trash.Count;
        if (await ConfirmForever("Papierkorb leeren?", $"{n} {(n == 1 ? "Eintrag wird" : "Einträge werden")} endgültig gelöscht. Das lässt sich nicht rückgängig machen."))
            ed.EmptyTrash();
    }

    async Task<bool> ConfirmForever(string title, string text)
    {
        var d = new ContentDialog
        {
            Title = title, Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 400 },
            PrimaryButtonText = "Endgültig löschen", CloseButtonText = "Abbrechen", DefaultButton = ContentDialogButton.Close,
        };
        return await Show(d) == ContentDialogResult.Primary;
    }

    // MARK: Sicherung

    static readonly FilePickerFileType BackupType = new("Pinnwerk-Sicherung") { Patterns = new[] { "*." + Backup.Extension } };

    async Task ExportBackup()
    {
        EndEdit();
        SaveNow();
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Sicherung exportieren",
            SuggestedFileName = $"Pinnwerk {DateTime.Now:yyyy-MM-dd}",
            DefaultExtension = Backup.Extension,
            FileTypeChoices = new[] { BackupType },
        });
        if (file?.TryGetLocalPath() is not string path) return;
        try
        {
            Backup.Write(ed.Data, store.Media, path);
            ShowNotice($"Sicherung gespeichert: {Path.GetFileName(path)}");
        }
        catch (Exception ex) { await Info("Sicherung fehlgeschlagen", ex.Message); }
    }

    async Task ImportBackup(string? path = null)
    {
        EndEdit();
        if (path is null)
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Sicherung wiederherstellen", FileTypeFilter = new[] { BackupType } });
            path = files.FirstOrDefault()?.TryGetLocalPath();
        }
        if (path is null) return;
        PinnwerkData data;
        try { data = Backup.Read(path, store.Media, DateTime.UtcNow); }
        catch (Exception ex) { await Info("Sicherung nicht lesbar", "Diese Datei ist keine gültige Pinnwerk-Sicherung.\n" + ex.Message); return; }
        var n = data.Boards.Count;
        var d = new ContentDialog
        {
            Title = "Sicherung wiederherstellen?",
            Content = new TextBlock
            {
                Text = $"Die Sicherung enthält {n} {(n == 1 ? "Board" : "Boards")}. Sie ersetzt deine jetzigen Boards.\n\nVorher legt Pinnwerk von deinem jetzigen Stand eine Sicherung im Datenordner an, und Strg+Z macht das Wiederherstellen rückgängig.",
                TextWrapping = TextWrapping.Wrap, MaxWidth = 420,
            },
            PrimaryButtonText = "Wiederherstellen", CloseButtonText = "Abbrechen", DefaultButton = ContentDialogButton.Close,
        };
        if (await Show(d) != ContentDialogResult.Primary) return;
        try
        {
            var safety = Path.Combine(store.Folder, "Sicherungen");
            Directory.CreateDirectory(safety);
            Backup.Write(ed.Data, store.Media, Path.Combine(safety, $"Vor dem Wiederherstellen {DateTime.Now:yyyy-MM-dd HH-mm-ss}.{Backup.Extension}"));
        }
        catch (Exception ex) { await Info("Wiederherstellen abgebrochen", "Der jetzige Stand ließ sich nicht sichern, deshalb wurde nichts ersetzt.\n" + ex.Message); return; }
        ed.ReplaceData(data);
        SaveNow();
        ShowNotice("Sicherung wiederhergestellt. Strg+Z macht es rückgängig.");
    }

    Task Info(string title, string text) =>
        Show(new ContentDialog { Title = title, Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 }, CloseButtonText = "OK" });

    /// Einmal am Tag eine Kopie in den gewählten Ordner. Läuft beim Start und stündlich.
    void RunAutoBackup(bool force)
    {
        if (readOnly) return;
        var folder = ed.Data.Settings.BackupFolder;
        if (folder.Length == 0) return;
        SaveNow();
        var (result, path) = AutoBackup.Run(ed.Data, store.Media, folder, DateTime.Now, force, f => { try { File.Delete(f); } catch (Exception) { } });
        if (result == AutoBackup.Outcome.Written) { ed.Data.Settings.LastAutoBackup = DateTime.Now; MarkDirty(); if (force) ShowNotice($"Gesichert: {Path.GetFileName(path)}"); }
        if (result == AutoBackup.Outcome.FolderMissing && force) ShowNotice("Der Sicherungsordner ist nicht erreichbar (z. B. Platte nicht angeschlossen).");
        if (result == AutoBackup.Outcome.Failed && force) ShowNotice("Die Sicherung ist fehlgeschlagen.");
    }

    async void ShowAutoBackup()
    {
        EndEdit();
        var s = ed.Data.Settings;
        var panel = new StackPanel { Spacing = 10, Width = 460 };
        var d = new ContentDialog { Title = "Automatische Sicherung", Content = panel, CloseButtonText = "Schließen" };
        void Fill()
        {
            panel.Children.Clear();
            panel.Children.Add(new TextBlock
            {
                Text = "Pinnwerk legt einmal am Tag eine vollständige Kopie (Boards und Medien) in einen Ordner deiner Wahl, z. B. auf eine externe Platte oder in OneDrive. Die letzten 14 Kopien bleiben erhalten.",
                TextWrapping = TextWrapping.Wrap, Opacity = 0.75,
            });
            var row = new DockPanel();
            var choose = new Button { Content = s.BackupFolder.Length > 0 ? "Ändern …" : "Ordner wählen …", Margin = new Thickness(8, 0, 0, 0) };
            choose.Click += async (_, _) =>
            {
                var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Ordner für die Sicherungen" });
                if (folders.FirstOrDefault()?.TryGetLocalPath() is string f)
                {
                    s.BackupFolder = f; MarkDirty();
                    RunAutoBackup(false);
                    Fill();
                }
            };
            DockPanel.SetDock(choose, Dock.Right);
            row.Children.Add(choose);
            row.Children.Add(new TextBlock { Text = s.BackupFolder.Length > 0 ? s.BackupFolder : "Aus (kein Ordner gewählt)", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeight.SemiBold });
            panel.Children.Add(row);
            if (s.BackupFolder.Length == 0) return;
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var now = new Button { Content = "Jetzt sichern" };
            now.Click += (_, _) => { RunAutoBackup(true); Fill(); };
            var off = new Button { Content = "Ausschalten" };
            off.Click += (_, _) => { s.BackupFolder = ""; MarkDirty(); Fill(); };
            actions.Children.Add(now);
            actions.Children.Add(off);
            panel.Children.Add(actions);
            if (s.LastAutoBackup is DateTime last)
                panel.Children.Add(new TextBlock { Text = $"Letzte Sicherung: {last:g}", FontSize = 12, Opacity = 0.65 });
            var entries = Directory.Exists(s.BackupFolder) ? AutoBackup.Entries(s.BackupFolder) : new();
            if (!Directory.Exists(s.BackupFolder))
                panel.Children.Add(new TextBlock { Text = "Der Ordner ist gerade nicht erreichbar. Pinnwerk sichert, sobald er wieder da ist.", TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(196, 43, 28)) });
            if (entries.Count == 0) return;
            panel.Children.Add(Build.Caption("Vorhandene Sicherungen"));
            var list = new StackPanel { Spacing = 4 };
            foreach (var en in entries.Take(14))
            {
                var r = new DockPanel();
                var restore = new Button { Content = "Wiederherstellen …", FontSize = 12, Padding = new Thickness(8, 3) };
                var p = en.Path;
                restore.Click += (_, _) => { d.Hide(); _ = ImportBackup(p); };
                DockPanel.SetDock(restore, Dock.Right);
                r.Children.Add(restore);
                r.Children.Add(new TextBlock { Text = $"{en.Date:dddd, d. MMMM yyyy} · {en.Size / 1024.0 / 1024.0:0.0} MB", VerticalAlignment = VerticalAlignment.Center, FontSize = 12 });
                list.Children.Add(r);
            }
            panel.Children.Add(new ScrollViewer { Content = list, MaxHeight = 220 });
        }
        Fill();
        await Show(d);
    }

    // MARK: Vorlagen

    async void ShowTemplates()
    {
        EndEdit();
        var panel = new StackPanel { Spacing = 10, Width = 452 };
        var d = new ContentDialog { Title = "Vorlagen", Content = new ScrollViewer { Content = panel, MaxHeight = 520, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled }, CloseButtonText = "Abbrechen" };
        panel.Children.Add(new TextBlock { Text = "Ein fertiges Board als Startpunkt. Du kannst danach alles ändern.", Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
        var grid = new WrapPanel { ItemSpacing = 10, LineSpacing = 10 };
        Control Tile(string title, string desc, string icon, Action pick)
        {
            var s = new StackPanel { Spacing = 4, Width = 184 };
            s.Children.Add(new Glyph(icon, 22) { HorizontalAlignment = HorizontalAlignment.Left });
            s.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold });
            s.Children.Add(new TextBlock { Text = desc, FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
            var b = new Button { Content = s, Padding = new Thickness(14, 12), HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top, MinHeight = 108 };
            b.Click += (_, _) => { d.Hide(); pick(); };
            return b;
        }
        foreach (var t in Templates.All)
        {
            var id = t.Id;
            grid.Children.Add(Tile(t.Title, t.Description, SymbolIcons.Of(t.Symbol), () =>
            {
                var board = Templates.Create(id, DateTime.Now);
                ed.AddBoards(new List<Board> { board }, $"Vorlage „{board.Name}“");
                canvas.Focus();
            }));
        }
        panel.Children.Add(grid);
        var own = Templates.Own(store);
        panel.Children.Add(Build.Caption("Eigene Vorlagen"));
        if (own.Count == 0)
            panel.Children.Add(new TextBlock { Text = "Noch keine. Rechtsklick auf ein Board → „Als Vorlage sichern …“.", Opacity = 0.6, TextWrapping = TextWrapping.Wrap });
        var ownGrid = new WrapPanel { ItemSpacing = 10, LineSpacing = 10 };
        foreach (var (path, title) in own)
        {
            var p = path;
            ownGrid.Children.Add(Tile(title, "Eigene Vorlage", Icons.Template, () =>
            {
                try
                {
                    var boards = Templates.Load(p, store.Media);
                    if (boards.Count > 0) ed.AddBoards(boards, $"Vorlage „{title}“");
                }
                catch (Exception ex) { _ = Info("Vorlage nicht lesbar", ex.Message); }
            }));
        }
        panel.Children.Add(ownGrid);
        if (own.Count > 0)
        {
            var open = new Button { Content = "Vorlagenordner öffnen" };
            open.Click += (_, _) => { Directory.CreateDirectory(Templates.Folder(store)); OpenPath(Templates.Folder(store)); };
            panel.Children.Add(open);
        }
        await Show(d);
    }

    async Task SaveAsTemplate(Board? board = null)
    {
        EndEdit();
        board ??= ed.Board;
        if (board is null) return;
        var name = await AskName("Als Vorlage sichern", board.Name, "Sichern");
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            var copy = Copy.Boards(ed.Data.Subtree(board));
            copy[0].Name = name.Trim();
            var temp = new PinnwerkData { Boards = copy };
            Templates.Save(copy[0], temp, store);
            ShowNotice($"Vorlage „{name.Trim()}“ gesichert. Du findest sie unter Neu → Aus Vorlage.");
        }
        catch (Exception ex) { await Info("Vorlage nicht gesichert", ex.Message); }
    }
}
