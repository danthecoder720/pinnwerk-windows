using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using FluentAvalonia.UI.Controls;
using FluentAvalonia.UI.Windowing;
using Pinnwerk.Core;

namespace Pinnwerk.App;

/// Hauptfenster: Titelleiste mit Suche, Boards links, Befehlsleiste, Fläche und Details rechts.
sealed partial class MainWindow : AppWindow
{
    readonly Store store;
    readonly BoardEditor ed;
    readonly Options opt;
    readonly bool readOnly;          // Prüflauf (Bildschirmfoto): nie speichern

    readonly BoardCanvas canvas;
    readonly NavigationView nav = new();
    readonly TextBox search = new();
    readonly StackPanel crumb = new() { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
    readonly Canvas overlay = new();
    readonly Border rail = new(), zoomBar = new(), details = new();
    readonly StackPanel detailsBody = new() { Margin = new Thickness(20, 12, 20, 20) };
    readonly TextBlock paneTitle = new() { Text = "BOARDS", FontSize = 12, FontWeight = FontWeight.SemiBold, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock zoomLabel = new() { VerticalAlignment = VerticalAlignment.Center, MinWidth = 44, TextAlignment = TextAlignment.Center };
    readonly TextBlock saveError = new() { IsVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0) };
    readonly Control emptyHint, noBoards;
    Button undoButton = null!, redoButton = null!;
    readonly ToggleButton detailsButton = new();
    readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(700) };

    TextBox? editor;
    Guid? editingId;
    bool editingNew, dirty, syncingNav;
    string navSignature = "";

    public MainWindow(Store store, PinnwerkData data, Options opt)
    {
        this.store = store;
        this.opt = opt;
        readOnly = opt.Snapshot != null;
        ed = new BoardEditor(data);
        canvas = new BoardCanvas(ed);

        Title = "Pinnwerk";
        Width = opt.Width; Height = opt.Height;
        MinWidth = 820; MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ((Window)this).Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Pinnwerk/Assets/app.ico")));
        Icon = new Bitmap(AssetLoader.Open(new Uri("avares://Pinnwerk/Assets/icon.png")));

        emptyHint = BuildEmptyHint();
        noBoards = BuildNoBoards();
        Content = BuildLayout();

        if (OperatingSystem.IsWindows())
        {
            // Eigene Titelleiste mit Suchfeld; Windows zeichnet rechts die Fensterknöpfe.
            TitleBar.ExtendsContentIntoTitleBar = true;
            TitleBar.TitleBarHitTestType = TitleBarHitTestType.Complex;
            TitleBar.Height = 48;
            SetAllowInteractionInTitleBar(search, true);
            // Mica (der getönte Windows-11-Hintergrund), wenn das System es kann.
            TransparencyLevelHint = new[] { WindowTransparencyLevel.Mica, WindowTransparencyLevel.None };
            Background = Brushes.Transparent;
        }

        ed.Changed += _ => { MarkDirty(); RefreshAll(); };
        ed.SelectionChanged += () => { RefreshSelection(); };
        canvas.ViewChanged += () => { MarkDirty(); UpdateZoomLabel(); PlaceEditor(); };
        canvas.EditRequested += BeginEdit;
        canvas.MenuRequested += ShowCanvasMenu;
        canvas.Pressed += EndEdit;
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); SaveNow(); };
        Closing += (_, _) => { EndEdit(); SaveNow(); };
        Opened += OnOpened;
        ActualThemeVariantChanged += (_, _) => { navSignature = ""; RefreshAll(); };

        details.IsVisible = opt.Details;
        detailsButton.IsChecked = opt.Details;
        RefreshAll();
    }

    async void OnOpened(object? sender, EventArgs e)
    {
        if (OperatingSystem.IsWindows() && ActualTransparencyLevel != WindowTransparencyLevel.Mica)
            this[!BackgroundProperty] = new DynamicResourceExtension("SolidBackgroundFillColorBaseBrush");

        if (opt.SelfTest) { await RunSelfTest(); return; }
        if (opt.Snapshot is { } path)
        {
            await Task.Delay(300);
            if (opt.Select && ed.Board?.Cards.Count > 0) ed.Select(new[] { ed.Board.Cards[0].Id });
            await Task.Delay(900);
            var scale = double.TryParse(Environment.GetEnvironmentVariable("PINNWERK_SNAPSHOT_SCALE"), System.Globalization.CultureInfo.InvariantCulture, out var sc) ? sc : 1.0;
            var size = new PixelSize((int)(ClientSize.Width * scale), (int)(ClientSize.Height * scale));
            using var bmp = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
            bmp.Render(this);
            bmp.Save(path);
            Console.WriteLine($"SNAPSHOT {path}");
            Close();
            return;
        }

        canvas.Focus();
        if (store.LoadNotice is { } notice)
            await new ContentDialog { Title = "Daten wiederhergestellt", Content = new TextBlock { Text = notice, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 }, CloseButtonText = "OK" }.ShowAsync(this);
    }

    // MARK: Aufbau

    Control BuildLayout()
    {
        var root = new Grid { RowDefinitions = new RowDefinitions("48,*") };
        if (!OperatingSystem.IsWindows())
            root[!Panel.BackgroundProperty] = new DynamicResourceExtension("SolidBackgroundFillColorBaseBrush");

        root.Children.Add(BuildTitleBar());

        nav.PaneDisplayMode = NavigationViewPaneDisplayMode.Left;
        nav.OpenPaneLength = 272;
        nav.IsSettingsVisible = false;
        nav.IsPaneToggleButtonVisible = false;
        nav.IsBackButtonVisible = false;
        nav.Content = BuildContent();
        nav.SelectionChanged += OnNavSelection;
        var paneHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(16, 4, 8, 4) };
        paneHead.Children.Add(paneTitle);
        var add = Build.IconButton(Icons.Plus, "Neues Board (Strg+Umschalt+N)", () => NewBoard(null));
        add.Padding = new Thickness(6);
        Grid.SetColumn(add, 1);
        paneHead.Children.Add(add);
        nav.PaneHeader = paneHead;
        Grid.SetRow(nav, 1);
        root.Children.Add(nav);
        return root;
    }

    Control BuildTitleBar()
    {
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Background = Brushes.Transparent };
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        brand.Children.Add(new Image { Source = new Bitmap(AssetLoader.Open(new Uri("avares://Pinnwerk/Assets/icon.png"))), Width = 18, Height = 18 });
        brand.Children.Add(new TextBlock { Text = "Pinnwerk", FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        bar.Children.Add(brand);

        search.Watermark = "Boards und Karten durchsuchen";
        search.Width = 380;
        search.HorizontalAlignment = HorizontalAlignment.Center;
        search.VerticalAlignment = VerticalAlignment.Center;
        search.InnerLeftContent = new Glyph(Icons.Search, 14) { Margin = new Thickness(10, 0, 0, 0), Opacity = 0.7 };
        search.InnerRightContent = new TextBlock { Text = "Strg+F", FontSize = 11, Opacity = 0.5, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        search.TextChanged += (_, _) => RebuildNav();
        search.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { search.Text = ""; canvas.Focus(); e.Handled = true; }
            if (e.Key == Key.Enter && FirstNavBoard() is Board b) { OpenBoard(b); canvas.Focus(); e.Handled = true; }
        };
        Grid.SetColumn(search, 1);
        bar.Children.Add(search);

        // Platz für die Fensterknöpfe (Minimieren, Maximieren, Schließen), die Windows zeichnet.
        var caption = new Border { Width = OperatingSystem.IsWindows() ? 140 : 16 };
        Grid.SetColumn(caption, 2);
        bar.Children.Add(caption);
        return bar;
    }

    Control BuildContent()
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions("52,*") };
        grid.Children.Add(BuildCommandBar());

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetRow(body, 1);
        grid.Children.Add(body);

        var host = new Panel { ClipToBounds = true };
        host.Children.Add(canvas);
        host.Children.Add(overlay);
        host.Children.Add(BuildRail());
        host.Children.Add(BuildZoomBar());
        host.Children.Add(emptyHint);
        host.Children.Add(noBoards);
        body.Children.Add(host);

        details.Width = 300;
        details.BorderThickness = new Thickness(1, 0, 0, 0);
        details[!Border.BorderBrushProperty] = new DynamicResourceExtension("DividerStrokeColorDefaultBrush");
        details[!Border.BackgroundProperty] = new DynamicResourceExtension("LayerFillColorDefaultBrush");
        details.Child = new ScrollViewer { Content = detailsBody, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetColumn(details, 1);
        body.Children.Add(details);
        return grid;
    }

    Control BuildCommandBar()
    {
        var bar = new DockPanel { Margin = new Thickness(20, 0, 12, 0) };

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(actions, Dock.Right);

        var newButton = Build.IconButton(Icons.Plus, "Etwas Neues anlegen", () => { }, "Neu");
        var newMenu = new MenuFlyout();
        newMenu.Items.Add(Build.Item("Textkarte", "Strg+N", () => NewCard(CardKind.Text), icon: Icons.Text));
        newMenu.Items.Add(Build.Item("Notiz", "Strg+Umschalt+M", () => NewCard(CardKind.Note), icon: Icons.Note));
        newMenu.Items.Add(new Separator());
        newMenu.Items.Add(Build.Item("Board", "Strg+Umschalt+N", () => NewBoard(null), icon: Icons.Board));
        newMenu.Items.Add(Build.Item("Unterboard im aktuellen Board", null, () => NewBoard(ed.Board?.Id)));
        newButton.Flyout = newMenu;
        actions.Children.Add(newButton);

        undoButton = Build.IconButton(Icons.Undo, "Rückgängig (Strg+Z)", Undo);
        redoButton = Build.IconButton(Icons.Redo, "Wiederholen (Strg+Y)", Redo);
        actions.Children.Add(undoButton);
        actions.Children.Add(redoButton);
        actions.Children.Add(Divider());

        var inbox = Build.IconButton(Icons.Inbox, "Unsortiert: kommt in Phase W2", () => { }, "Unsortiert");
        inbox.IsEnabled = false;
        actions.Children.Add(inbox);

        var dc = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        dc.Children.Add(new Glyph(Icons.Details, 16) { VerticalAlignment = VerticalAlignment.Center });
        dc.Children.Add(new TextBlock { Text = "Details", VerticalAlignment = VerticalAlignment.Center });
        detailsButton.Content = dc;
        detailsButton.Padding = new Thickness(10, 7, 12, 7);
        detailsButton.Margin = new Thickness(2, 0);
        detailsButton.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(detailsButton, "Details ein- oder ausblenden (Strg+I)");
        detailsButton.IsCheckedChanged += (_, _) => { details.IsVisible = detailsButton.IsChecked == true; UpdateDetails(); };
        actions.Children.Add(detailsButton);

        var more = Build.IconButton(Icons.More, "Weitere Befehle", () => { });
        var moreMenu = new MenuFlyout();
        moreMenu.Items.Add(Build.Item("Alles zeigen", "Strg+9", canvas.ShowAll, icon: Icons.Fit));
        moreMenu.Items.Add(Build.Item("Originalgröße (100 %)", "Strg+0", canvas.ZoomReset));
        moreMenu.Items.Add(new Separator());
        moreMenu.Items.Add(Build.Item("Tastenkürzel", "F1", ShowShortcuts));
        moreMenu.Items.Add(Build.Item("Datenordner öffnen", null, OpenDataFolder));
        moreMenu.Items.Add(Build.Item("Über Pinnwerk", null, ShowAbout));
        more.Flyout = moreMenu;
        actions.Children.Add(more);
        bar.Children.Add(actions);

        saveError[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("SystemFillColorCriticalBrush");
        DockPanel.SetDock(saveError, Dock.Right);
        bar.Children.Add(saveError);
        bar.Children.Add(crumb);
        return bar;
    }

    static Control Divider() => new Border
    {
        Width = 1, Height = 20, Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center,
        [!Border.BackgroundProperty] = new DynamicResourceExtension("DividerStrokeColorDefaultBrush"),
    };

    Control BuildRail()
    {
        var stack = new StackPanel { Spacing = 2 };
        void Tool(string icon, string name, string? keys, Action? action, string? phase = null)
        {
            var tip = phase != null ? $"{name}: kommt in Phase {phase}" : keys != null ? $"{name} anlegen ({keys})" : name;
            var b = Build.IconButton(icon, tip, action ?? (() => { }));
            b.Padding = new Thickness(9);
            b.IsEnabled = phase == null;
            stack.Children.Add(b);
        }
        void Sep() => stack.Children.Add(new Border
        {
            Height = 1, Margin = new Thickness(8, 4),
            [!Border.BackgroundProperty] = new DynamicResourceExtension("DividerStrokeColorDefaultBrush"),
        });
        Tool(Icons.Text, "Textkarte", "Strg+N", () => NewCard(CardKind.Text));
        Tool(Icons.Note, "Notiz", "Strg+Umschalt+M", () => NewCard(CardKind.Note));
        Tool(Icons.Tasks, "Aufgabenliste", null, null, "W5");
        Sep();
        Tool(Icons.Arrow, "Pfeil", null, null, "W2");
        Tool(Icons.Pen, "Stift", null, null, "W4");
        Sep();
        Tool(Icons.Board, "Board", null, null, "W2");
        Tool(Icons.Column, "Spalte", null, null, "W2");
        Sep();
        Tool(Icons.Link, "Link", null, null, "W3");
        Tool(Icons.Image, "Bild", null, null, "W3");
        Tool(Icons.Audio, "Audio", null, null, "W3");
        Tool(Icons.Palette, "Farbkarte", null, null, "W5");

        Floating(rail);
        rail.Child = stack;
        rail.Padding = new Thickness(4);
        rail.HorizontalAlignment = HorizontalAlignment.Left;
        rail.VerticalAlignment = VerticalAlignment.Center;
        rail.Margin = new Thickness(16, 0, 0, 0);
        return rail;
    }

    Control BuildZoomBar()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        row.Children.Add(Build.IconButton(Icons.Minus, "Verkleinern (Strg+Minus)", () => canvas.ZoomStep(-1)));
        var label = new Button { Content = zoomLabel, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(4, 6) };
        ToolTip.SetTip(label, "Originalgröße (Strg+0)");
        label.Click += (_, _) => canvas.ZoomReset();
        row.Children.Add(label);
        row.Children.Add(Build.IconButton(Icons.Plus, "Vergrößern (Strg+Plus)", () => canvas.ZoomStep(1)));
        row.Children.Add(new Border
        {
            Width = 1, Height = 18, Margin = new Thickness(4, 0), VerticalAlignment = VerticalAlignment.Center,
            [!Border.BackgroundProperty] = new DynamicResourceExtension("DividerStrokeColorDefaultBrush"),
        });
        row.Children.Add(Build.IconButton(Icons.Fit, "Alles zeigen (Strg+9)", canvas.ShowAll));

        Floating(zoomBar);
        zoomBar.Child = row;
        zoomBar.Padding = new Thickness(4);
        zoomBar.HorizontalAlignment = HorizontalAlignment.Right;
        zoomBar.VerticalAlignment = VerticalAlignment.Bottom;
        zoomBar.Margin = new Thickness(0, 0, 16, 16);
        return zoomBar;
    }

    /// Schwebende Leiste über der Fläche (Werkzeuge, Zoom).
    static void Floating(Border b)
    {
        b.CornerRadius = new CornerRadius(8);
        b.BorderThickness = new Thickness(1);
        b[!Border.BackgroundProperty] = new DynamicResourceExtension("SolidBackgroundFillColorTertiaryBrush");
        b[!Border.BorderBrushProperty] = new DynamicResourceExtension("SurfaceStrokeColorFlyoutBrush");
        b.BoxShadow = BoxShadows.Parse("0 4 12 0 #1F000000");
    }

    Control BuildEmptyHint()
    {
        var s = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Opacity = 0.65 };
        s.Children.Add(new TextBlock { Text = "Dieses Board ist noch leer", FontSize = 16, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
        s.Children.Add(new TextBlock { Text = "Doppelklicke auf die Fläche für eine Textkarte oder nimm links ein Werkzeug.", HorizontalAlignment = HorizontalAlignment.Center });
        return s;
    }

    Control BuildNoBoards()
    {
        var s = new StackPanel { Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 380 };
        s.Children.Add(new Glyph(Icons.BoardTile, 48) { HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0.5 });
        s.Children.Add(new TextBlock { Text = "Noch keine Boards", FontSize = 20, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
        s.Children.Add(new TextBlock { Text = "Ein Board ist eine freie Fläche für Notizen, Ideen und Pläne.", TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Opacity = 0.7 });
        var b = new Button { Content = "Neues Board", HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        b.Classes.Add("accent");
        b.Click += (_, _) => NewBoard(null);
        s.Children.Add(b);
        return s;
    }

    // MARK: Aktualisieren

    void RefreshAll()
    {
        RebuildNav();
        RefreshSelection();
    }

    void RefreshSelection()
    {
        var has = ed.Board != null;
        rail.IsVisible = zoomBar.IsVisible = has;
        noBoards.IsVisible = !has;
        emptyHint.IsVisible = has && ed.Board!.Cards.Count == 0 && editor == null;
        UpdateCrumb();
        UpdateUndo();
        UpdateZoomLabel();
        UpdateDetails();
        SyncNavSelection();
        canvas.InvalidateVisual();
    }

    void UpdateCrumb()
    {
        crumb.Children.Clear();
        var path = new List<Board>();
        for (var b = ed.Board; b != null; b = b.ParentId is Guid p ? ed.Data.Find(p) : null) path.Insert(0, b);
        crumb.Children.Add(new TextBlock { Text = "Boards", Opacity = 0.62, VerticalAlignment = VerticalAlignment.Center, FontSize = 14 });
        foreach (var b in path)
        {
            crumb.Children.Add(new Glyph(Icons.Chevron, 12) { Opacity = 0.5, VerticalAlignment = VerticalAlignment.Center });
            var last = b == path[^1];
            crumb.Children.Add(new TextBlock
            {
                Text = b.Name, FontSize = 14, VerticalAlignment = VerticalAlignment.Center,
                FontWeight = last ? FontWeight.SemiBold : FontWeight.Normal, Opacity = last ? 1 : 0.62,
                TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 280,
            });
        }
    }

    void UpdateUndo()
    {
        undoButton.IsEnabled = ed.UndoName != null;
        redoButton.IsEnabled = ed.RedoName != null;
        ToolTip.SetTip(undoButton, ed.UndoName is { } u ? $"Rückgängig: {u} (Strg+Z)" : "Nichts zum Rückgängigmachen");
        ToolTip.SetTip(redoButton, ed.RedoName is { } r ? $"Wiederholen: {r} (Strg+Y)" : "Nichts zum Wiederholen");
    }

    void UpdateZoomLabel() => zoomLabel.Text = ed.Board is { } b ? $"{Math.Round(b.Zoom * 100)} %" : "";

    // MARK: Navigation

    void RebuildNav()
    {
        var q = search.Text?.Trim() ?? "";
        var sig = string.Join("|", ed.Data.Boards.Select(b => $"{b.Id}:{b.Name}:{b.ParentId}:{b.Color}:{b.Order}")) + "#" + q
            + (q.Length > 0 ? "#" + string.Join(",", ed.Data.Boards.Select(b => b.Cards.Count)) : "");
        if (sig == navSignature && nav.MenuItems.Count > 0) { SyncNavSelection(); return; }
        navSignature = sig;
        syncingNav = true;

        nav.MenuItems.Clear();
        paneTitle.Text = q.Length > 0 ? "TREFFER" : "BOARDS";

        if (q.Length > 0)
        {
            var hits = ed.Data.Boards.Where(b => b.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                || b.Cards.Any(c => c.Text.Contains(q, StringComparison.CurrentCultureIgnoreCase))).ToList();
            foreach (var b in hits)
            {
                var n = b.Cards.Count(c => c.Text.Contains(q, StringComparison.CurrentCultureIgnoreCase));
                nav.MenuItems.Add(MakeItem(b, false, n > 0 ? $"{b.Name}  ·  {n} {(n == 1 ? "Karte" : "Karten")}" : null));
            }
            if (hits.Count == 0)
                nav.MenuItems.Add(new NavigationViewItem { Content = "Nichts gefunden", IsEnabled = false, SelectsOnInvoked = false });
        }
        else
        {
            foreach (var b in ed.Data.Children(null)) nav.MenuItems.Add(MakeItem(b, true));
        }

        nav.FooterMenuItems.Clear();
        var unsorted = new NavigationViewItem
        {
            Content = "Unsortiert", IsEnabled = false, SelectsOnInvoked = false,
            IconSource = new PathIconSource { Data = Geometry.Parse(Icons.Inbox) },
        };
        ToolTip.SetTip(unsorted, "Kommt in Phase W2");
        ToolTip.SetShowOnDisabled(unsorted, true);
        nav.FooterMenuItems.Add(unsorted);

        syncingNav = false;
        SyncNavSelection();
    }

    NavigationViewItem MakeItem(Board b, bool children, string? label = null)
    {
        var item = new NavigationViewItem
        {
            Content = label ?? b.Name,
            Tag = b.Id,
            IconSource = new PathIconSource { Data = Geometry.Parse(Icons.BoardTile), Foreground = Tokens.Brush(Palette.Board(b.Color)) },
            ContextMenu = BoardMenu(b.Id),
        };
        if (children)
        {
            foreach (var c in ed.Data.Children(b.Id)) item.MenuItems.Add(MakeItem(c, true));
            item.IsExpanded = item.MenuItems.Count > 0;
        }
        return item;
    }

    IEnumerable<NavigationViewItem> AllItems(IEnumerable<object> items)
    {
        foreach (var o in items.OfType<NavigationViewItem>())
        {
            yield return o;
            foreach (var c in AllItems(o.MenuItems)) yield return c;
        }
    }

    void SyncNavSelection()
    {
        var id = ed.Board?.Id;
        var item = AllItems(nav.MenuItems).FirstOrDefault(i => i.Tag is Guid g && g == id);
        if (ReferenceEquals(nav.SelectedItem, item)) return;
        syncingNav = true;
        nav.SelectedItem = item;
        syncingNav = false;
    }

    Board? FirstNavBoard() => AllItems(nav.MenuItems).Select(i => i.Tag is Guid g ? ed.Data.Find(g) : null).FirstOrDefault(b => b != null);

    void OnNavSelection(object? sender, NavigationViewSelectionChangedEventArgs e)
    {
        if (syncingNav) return;
        if (e.SelectedItem is NavigationViewItem { Tag: Guid id } && ed.Data.Find(id) is Board b) OpenBoard(b);
    }

    void OpenBoard(Board b)
    {
        EndEdit();
        ed.Open(b);
        MarkDirty();
        RefreshSelection();
    }

    ContextMenu BoardMenu(Guid id)
    {
        var m = new ContextMenu();
        m.Items.Add(Build.Item("Umbenennen …", "F2", () => { if (ed.Data.Find(id) is Board b) _ = Rename(b); }));
        m.Items.Add(Build.Item("Neues Unterboard …", null, () => NewBoard(id)));
        m.Items.Add(new Separator());
        m.Items.Add(Build.Item("Löschen …", null, () => { if (ed.Data.Find(id) is Board b) _ = ConfirmDelete(b); }, icon: Icons.Trash));
        return m;
    }

    // MARK: Boards

    async void NewBoard(Guid? parent)
    {
        EndEdit();
        var name = await AskName(parent is null ? "Neues Board" : "Neues Unterboard", "Neues Board", "Anlegen");
        if (string.IsNullOrWhiteSpace(name)) return;
        ed.CreateBoard(name.Trim(), parent);
        canvas.Focus();
    }

    async Task Rename(Board b)
    {
        var name = await AskName("Board umbenennen", b.Name, "Umbenennen");
        if (name != null) ed.RenameBoard(b, name);
    }

    async Task ConfirmDelete(Board b)
    {
        int sub = 0;
        var stack = new Stack<Guid>(new[] { b.Id });
        while (stack.Count > 0)
            foreach (var c in ed.Data.Children(stack.Pop())) { sub++; stack.Push(c.Id); }
        var cards = b.Cards.Count;
        var what = sub > 0 ? $"Das Board, seine {cards} Karten und {sub} Unterboards werden gelöscht." : $"Das Board und seine {cards} Karten werden gelöscht.";
        var d = new ContentDialog
        {
            Title = $"„{b.Name}“ löschen?",
            Content = new TextBlock { Text = what + " Mit Strg+Z holst du alles zurück.", TextWrapping = TextWrapping.Wrap, MaxWidth = 400 },
            PrimaryButtonText = "Löschen",
            CloseButtonText = "Abbrechen",
            DefaultButton = ContentDialogButton.Close,
        };
        if (await d.ShowAsync(this) == ContentDialogResult.Primary) ed.DeleteBoard(b);
    }

    async Task<string?> AskName(string title, string initial, string primary)
    {
        var tb = new TextBox { Text = initial, Width = 340 };
        var d = new ContentDialog
        {
            Title = title, Content = tb, PrimaryButtonText = primary, CloseButtonText = "Abbrechen",
            DefaultButton = ContentDialogButton.Primary,
        };
        d.Opened += (_, _) => { tb.Focus(); tb.SelectAll(); };
        tb.KeyDown += (_, e) => { if (e.Key == Key.Enter) { d.Hide(ContentDialogResult.Primary); e.Handled = true; } };
        return await d.ShowAsync(this) == ContentDialogResult.Primary ? tb.Text : null;
    }

    // MARK: Karten

    void NewCard(CardKind kind)
    {
        EndEdit();
        if (ed.Board is null) return;
        var c = canvas.ScreenCenter;
        if (ed.AddCard(kind, c.X, c.Y) is Card card) BeginEdit(card, true);
    }

    void BeginEdit(Card card, bool isNew)
    {
        EndEdit();
        if (ed.Board is null) return;
        ed.Select(new[] { card.Id });
        canvas.Reveal(card);
        editingId = card.Id;
        editingNew = isNew;
        canvas.EditingId = card.Id;

        var (fill, _, ink) = BoardCanvas.ColorsOf(card, this.IsDark());
        var tb = new TextBox
        {
            Text = card.Text,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(card.Kind == CardKind.Note ? 6 : 8),
            MinHeight = 0, MinWidth = 0,
            VerticalContentAlignment = VerticalAlignment.Top,
        };
        // Die Fluent-Vorlage färbt fokussierte Textfelder weiß; hier soll die Kartenfarbe bleiben.
        var fillBrush = new SolidColorBrush(fill);
        var inkBrush = new SolidColorBrush(ink);
        foreach (var k in new[] { "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused" }) tb.Resources[k] = fillBrush;
        foreach (var k in new[] { "TextControlForeground", "TextControlForegroundPointerOver", "TextControlForegroundFocused" }) tb.Resources[k] = inkBrush;
        foreach (var k in new[] { "TextControlBorderBrush", "TextControlBorderBrushPointerOver", "TextControlBorderBrushFocused" }) tb.Resources[k] = Brushes.Transparent;
        tb.Background = fillBrush;
        tb.Foreground = inkBrush;

        tb.TextChanged += (_, _) => PlaceEditor();
        tb.LostFocus += (_, _) => EndEdit();
        tb.AddHandler(KeyDownEvent, (object? _, KeyEventArgs e) =>
        {
            if (e.Key == Key.Escape || (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Control)))
            {
                EndEdit();
                canvas.Focus();
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);

        editor = tb;
        overlay.Children.Add(tb);
        PlaceEditor();
        emptyHint.IsVisible = false;
        Dispatcher.UIThread.Post(() => { tb.Focus(); if (isNew) tb.SelectAll(); else tb.CaretIndex = tb.Text?.Length ?? 0; });
        canvas.InvalidateVisual();
    }

    Card? EditingCard => editingId is Guid id ? ed.Board?.Cards.FirstOrDefault(c => c.Id == id) : null;

    void PlaceEditor()
    {
        if (editor is null || EditingCard is not Card c || ed.Board is null) return;
        var z = ed.Board.Zoom;
        var r = canvas.EditorRect(c);
        var grow = Math.Max(c.H, NeededHeight(c, editor.Text ?? ""));
        Canvas.SetLeft(editor, r.X);
        Canvas.SetTop(editor, r.Y);
        editor.Width = r.Width;
        editor.Height = grow * z;
        editor.FontSize = 13 * z;
        editor.Padding = new Thickness(12 * z, 9 * z, 12 * z, 9 * z);
    }

    static double NeededHeight(Card c, string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        var ft = new FormattedText(text + (text.EndsWith('\n') ? " " : ""), System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default), 13, Brushes.Black) { MaxTextWidth = Math.Max(1, c.W - 24), LineHeight = 18 };
        return Math.Ceiling(ft.Height + 22);
    }

    void EndEdit()
    {
        if (editor is null) return;
        var tb = editor;
        var card = EditingCard;
        var wasNew = editingNew;
        editor = null; editingId = null; canvas.EditingId = null;
        overlay.Children.Remove(tb);
        if (card is null) return;
        var text = (tb.Text ?? "").TrimEnd();
        if (wasNew && string.IsNullOrWhiteSpace(text)) ed.Revert();
        else ed.SetText(card, text, NeededHeight(card, text));
        RefreshSelection();
    }

    void Undo() { EndEdit(); ed.Undo(); }
    void Redo() { EndEdit(); ed.Redo(); }

    void ShowCanvasMenu(Card? card, Point world)
    {
        var m = new ContextMenu();
        if (card != null)
        {
            var many = ed.Selection.Count > 1;
            if (!many) m.Items.Add(Build.Item("Text bearbeiten", "F2", () => BeginEdit(card, false), icon: Icons.Text));
            m.Items.Add(Build.Item("Duplizieren", "Strg+D", ed.Duplicate, icon: Icons.Copy));
            var colors = new MenuItem { Header = "Farbe", Icon = new Glyph(Icons.Palette, 16) };
            colors.Items.Add(Build.Item("Keine (Textkarte)", null, () => ed.SetColor("")));
            foreach (var nc in Palette.NoteColors)
            {
                var item = Build.Item(nc.Title, null, () => ed.SetColor(nc.Name));
                item.Icon = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = Tokens.Brush(nc.Fill), BorderBrush = Tokens.Brush(nc.Line), BorderThickness = new Thickness(1) };
                colors.Items.Add(item);
            }
            m.Items.Add(colors);
            var locked = ed.SelectedCards.All(c => c.Locked);
            m.Items.Add(Build.Item(locked ? "Position lösen" : "Position fixieren", null, ed.ToggleLock, icon: Icons.Pin));
            m.Items.Add(new Separator());
            m.Items.Add(Build.Item(many ? $"{ed.Selection.Count} Karten löschen" : "Löschen", "Entf", ed.Delete, icon: Icons.Trash));
        }
        else
        {
            m.Items.Add(Build.Item("Textkarte hier", "Strg+N", () => { if (ed.AddCard(CardKind.Text, world.X, world.Y) is Card c) BeginEdit(c, true); }, icon: Icons.Text));
            m.Items.Add(Build.Item("Notiz hier", "Strg+Umschalt+M", () => { if (ed.AddCard(CardKind.Note, world.X, world.Y) is Card c) BeginEdit(c, true); }, icon: Icons.Note));
            m.Items.Add(new Separator());
            m.Items.Add(Build.Item("Alles auswählen", "Strg+A", ed.SelectAll, ed.Board?.Cards.Count > 0));
            m.Items.Add(Build.Item("Alles zeigen", "Strg+9", canvas.ShowAll, ed.Board?.Cards.Count > 0, Icons.Fit));
        }
        m.Open(canvas);
    }

    // MARK: Details

    void UpdateDetails()
    {
        if (!details.IsVisible) { detailsBody.Children.Clear(); return; }
        detailsBody.Children.Clear();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var close = Build.IconButton(Icons.Plus, "Details schließen (Strg+I)", () => detailsButton.IsChecked = false);
        close.Content = new TextBlock { Text = "✕", FontSize = 12 };
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(new TextBlock { Text = "Details", FontSize = 18, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        detailsBody.Children.Add(head);

        var sel = ed.SelectedCards.ToList();
        if (ed.Board is null) return;
        if (sel.Count == 0)
        {
            detailsBody.Children.Add(new TextBlock { Text = ed.Board.Name, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 12, 0, 2), TextWrapping = TextWrapping.Wrap });
            detailsBody.Children.Add(new TextBlock { Text = $"{ed.Board.Cards.Count} Karten · angelegt am {ed.Board.Created.ToLocalTime():d}", Opacity = 0.65, FontSize = 12 });
            detailsBody.Children.Add(new TextBlock { Text = "Klicke eine Karte an, um Farbe und Position einzustellen.", TextWrapping = TextWrapping.Wrap, Opacity = 0.65, Margin = new Thickness(0, 16, 0, 0) });
            AddShortcuts();
            return;
        }

        detailsBody.Children.Add(new TextBlock { Text = sel.Count == 1 ? (sel[0].Kind == CardKind.Note ? "Notiz" : "Textkarte") : $"{sel.Count} Karten", Opacity = 0.65, Margin = new Thickness(0, 4, 0, 0) });

        detailsBody.Children.Add(Build.Caption("Farbe"));
        var swatches = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        var current = sel.Select(c => c.Kind == CardKind.Note ? c.Color : "").Distinct().ToList();
        var dark = this.IsDark();
        void Swatch(string name, string title, Color fill, Color line)
        {
            var on = current.Count == 1 && current[0] == name;
            var b = new Button
            {
                Width = 32, Height = 32, Padding = new Thickness(0), CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(fill),
                BorderBrush = on ? new SolidColorBrush(Tokens.AccentOf(this)) : new SolidColorBrush(line),
                BorderThickness = new Thickness(on ? 2.5 : 1),
            };
            b.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(fill);
            b.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(fill);
            if (name == "") b.Content = new Border { Width = 18, Height = 2, Background = new SolidColorBrush(Tokens.Ink3(dark)), RenderTransform = new RotateTransform(-45) };
            ToolTip.SetTip(b, title);
            b.Click += (_, _) => ed.SetColor(name);
            swatches.Children.Add(b);
        }
        Swatch("", "Keine Farbe (Textkarte)", Tokens.Card(dark), Tokens.Stroke(dark));
        foreach (var nc in Palette.NoteColors)
            Swatch(nc.Name, nc.Title, Tokens.Rgb(dark ? nc.DarkFill : nc.Fill), Tokens.Rgb(dark ? nc.DarkLine : nc.Line));
        detailsBody.Children.Add(swatches);

        detailsBody.Children.Add(Build.Caption("Position"));
        var lockRow = new DockPanel();
        var toggle = new ToggleSwitch { IsChecked = sel.All(c => c.Locked), OnContent = "", OffContent = "", MinWidth = 0 };
        toggle.IsCheckedChanged += (_, _) => ed.ToggleLock();
        DockPanel.SetDock(toggle, Dock.Right);
        lockRow.Children.Add(toggle);
        var lockText = new StackPanel();
        lockText.Children.Add(new TextBlock { Text = "Position fixieren" });
        lockText.Children.Add(new TextBlock { Text = "Fixierte Karten lassen sich nicht verschieben.", FontSize = 12, Opacity = 0.65, TextWrapping = TextWrapping.Wrap });
        lockRow.Children.Add(lockText);
        detailsBody.Children.Add(lockRow);

        if (sel.Count == 1)
            detailsBody.Children.Add(new TextBlock { Text = $"X {Math.Round(sel[0].X)} · Y {Math.Round(sel[0].Y)} · {Math.Round(sel[0].W)} × {Math.Round(sel[0].H)}", FontSize = 12, Opacity = 0.55, Margin = new Thickness(0, 8, 0, 0) });

        detailsBody.Children.Add(Build.Caption("Aktionen"));
        var acts = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var dup = new Button { Content = Labeled(Icons.Copy, "Duplizieren") };
        dup.Click += (_, _) => ed.Duplicate();
        var del = new Button { Content = Labeled(Icons.Trash, "Löschen") };
        del.Click += (_, _) => ed.Delete();
        acts.Children.Add(dup);
        acts.Children.Add(del);
        detailsBody.Children.Add(acts);
        AddShortcuts();
    }

    static Control Labeled(string icon, string text)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        s.Children.Add(new Glyph(icon, 16) { VerticalAlignment = VerticalAlignment.Center });
        s.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return s;
    }

    static readonly (string Keys, string What)[] Shortcuts =
    {
        ("Doppelklick", "Textkarte anlegen / bearbeiten"),
        ("Strg+N", "Neue Textkarte"),
        ("Strg+Umschalt+M", "Neue Notiz"),
        ("Strg+Umschalt+N", "Neues Board"),
        ("Strg+D", "Duplizieren"),
        ("Entf", "Löschen"),
        ("Strg+Z / Strg+Y", "Rückgängig / Wiederholen"),
        ("Strg+A", "Alles auswählen"),
        ("Pfeiltasten", "Verschieben (mit Umschalt: 10er-Schritte)"),
        ("Strg+Mausrad", "Zoomen"),
        ("Leertaste + Ziehen", "Fläche verschieben"),
        ("Strg+0 / Strg+9", "100 % / Alles zeigen"),
        ("Strg+F", "Suchen"),
        ("Strg+I", "Details"),
    };

    void AddShortcuts()
    {
        detailsBody.Children.Add(Build.Caption("Tastenkürzel"));
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        for (int i = 0; i < Shortcuts.Length; i++)
        {
            g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var k = new TextBlock { Text = Shortcuts[i].Keys, FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 3, 12, 3), Opacity = 0.8 };
            var w = new TextBlock { Text = Shortcuts[i].What, FontSize = 12, Opacity = 0.65, Margin = new Thickness(0, 3), TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(k, i); Grid.SetRow(w, i); Grid.SetColumn(w, 1);
            g.Children.Add(k); g.Children.Add(w);
        }
        detailsBody.Children.Add(g);
    }

    async void ShowShortcuts()
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), MinWidth = 420 };
        for (int i = 0; i < Shortcuts.Length; i++)
        {
            g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var k = new TextBlock { Text = Shortcuts[i].Keys, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 4, 20, 4) };
            var w = new TextBlock { Text = Shortcuts[i].What, Margin = new Thickness(0, 4) };
            Grid.SetRow(k, i); Grid.SetRow(w, i); Grid.SetColumn(w, 1);
            g.Children.Add(k); g.Children.Add(w);
        }
        await new ContentDialog { Title = "Tastenkürzel", Content = g, CloseButtonText = "Schließen" }.ShowAsync(this);
    }

    async void ShowAbout()
    {
        var v = typeof(MainWindow).Assembly.GetName().Version;
        await new ContentDialog
        {
            Title = "Pinnwerk für Windows",
            Content = new TextBlock { Text = $"Version {v?.ToString(3)}\nDeine Boards liegen nur auf diesem PC:\n{store.Path}", TextWrapping = TextWrapping.Wrap, MaxWidth = 420 },
            CloseButtonText = "OK",
        }.ShowAsync(this);
    }

    void OpenDataFolder()
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(store.Path));
        if (dir is null) return;
        Directory.CreateDirectory(dir);
        try { Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true }); } catch { }
    }

    // MARK: Tastatur

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var typing = FocusManager?.GetFocusedElement() is TextBox;
        e.Handled = true;

        if (ctrl && e.Key == Key.F) { search.Focus(); search.SelectAll(); return; }
        if (ctrl && shift && e.Key == Key.N) { NewBoard(null); return; }
        if (ctrl && !shift && e.Key == Key.N) { NewCard(CardKind.Text); return; }
        if (ctrl && shift && e.Key == Key.M) { NewCard(CardKind.Note); return; }
        if (ctrl && e.Key == Key.I) { detailsButton.IsChecked = detailsButton.IsChecked != true; return; }
        if (ctrl && (e.Key == Key.D0 || e.Key == Key.NumPad0)) { canvas.ZoomReset(); return; }
        if (ctrl && (e.Key == Key.D9 || e.Key == Key.NumPad9)) { canvas.ShowAll(); return; }
        if (ctrl && (e.Key == Key.OemPlus || e.Key == Key.Add)) { canvas.ZoomStep(1); return; }
        if (ctrl && (e.Key == Key.OemMinus || e.Key == Key.Subtract)) { canvas.ZoomStep(-1); return; }
        if (e.Key == Key.F1) { ShowShortcuts(); return; }

        if (!typing)
        {
            if (ctrl && !shift && e.Key == Key.Z) { Undo(); return; }
            if ((ctrl && e.Key == Key.Y) || (ctrl && shift && e.Key == Key.Z)) { Redo(); return; }
            if (ctrl && e.Key == Key.D) { ed.Duplicate(); return; }
            if (ctrl && e.Key == Key.A) { ed.SelectAll(); return; }
            switch (e.Key)
            {
                case Key.Delete or Key.Back: ed.Delete(); return;
                case Key.Escape: ed.ClearSelection(); return;
                case Key.F2 or Key.Enter when ed.Selection.Count == 1:
                    BeginEdit(ed.SelectedCards.First(), false); return;
                case Key.Left or Key.Right or Key.Up or Key.Down when ed.Selection.Count > 0:
                    var step = shift ? 10 : 1;
                    var (dx, dy) = e.Key switch { Key.Left => (-step, 0), Key.Right => (step, 0), Key.Up => (0, -step), _ => (0, step) };
                    ed.Checkpoint("Verschieben");
                    ed.MoveSelection(dx, dy);
                    ed.Commit("Verschieben");
                    return;
                case Key.Space:
                    canvas.SpaceHeld = true; return;
            }
        }
        e.Handled = false;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space) canvas.SpaceHeld = false;
    }

    // MARK: Speichern

    void MarkDirty()
    {
        if (readOnly) return;
        dirty = true;
        saveTimer.Stop();
        saveTimer.Start();
    }

    void SaveNow()
    {
        if (readOnly || !dirty) return;
        try
        {
            store.Save(ed.Data);
            dirty = false;
            saveError.IsVisible = false;
        }
        catch (Exception ex)
        {
            // Nichts geht verloren: die Daten bleiben im Speicher, neuer Versuch in ein paar Sekunden.
            saveError.Text = "Speichern fehlgeschlagen, neuer Versuch läuft";
            ToolTip.SetTip(saveError, ex.Message);
            saveError.IsVisible = true;
            saveTimer.Interval = TimeSpan.FromSeconds(5);
            saveTimer.Start();
        }
    }
}
