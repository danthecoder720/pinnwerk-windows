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

/// Hauptfenster: Titelleiste mit Suche, Boards links, Befehlsleiste, Fläche, „Unsortiert“ und Details rechts.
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
    readonly Border rail = new(), zoomBar = new(), details = new(), penBar = new(), hintBar = new();
    readonly TextBlock hintText = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 560 };
    readonly StackPanel detailsBody = new() { Margin = new Thickness(20, 12, 20, 20) };
    readonly TextBlock paneTitle = new() { Text = "BOARDS", FontSize = 12, FontWeight = FontWeight.SemiBold, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock zoomLabel = new() { VerticalAlignment = VerticalAlignment.Center, MinWidth = 44, TextAlignment = TextAlignment.Center };
    readonly TextBlock saveError = new() { IsVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0) };
    readonly Control emptyHint, noBoards;
    Button undoButton = null!, redoButton = null!;
    readonly ToggleButton detailsButton = new(), inboxButton = new();
    readonly TextBlock inboxCount = new() { FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
    readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(700) };
    readonly DispatcherTimer hintTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    readonly DispatcherTimer clockTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    readonly DispatcherTimer audioTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };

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
        canvas = new BoardCanvas(ed, store.Media);
        canvas.PenName = data.Settings.Pen;
        canvas.PenColor = data.Settings.PenColors.TryGetValue(canvas.PenName, out var pc) ? pc : Pens.Of(canvas.PenName).DefaultColor;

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
        canvas.ActivateRequested += Activate;
        canvas.PlayRequested += Play;
        canvas.MenuRequested += ShowCanvasMenu;
        canvas.Pressed += EndEdit;
        canvas.ToolChanged += () => { UpdateRail(); UpdateHint(); };
        canvas.Notice += ShowNotice;
        canvas.FilesDropped += (files, at) => AddFiles(files, at.X, at.Y);
        canvas.TextDropped += (text, at) => PasteText(text, at.X, at.Y, smart: true);
        canvas.InboxDropped += (id, at) => { if (ed.Board?.Card(id) is Card c) ed.PlaceFromInbox(c, at.X, at.Y); };
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); SaveNow(); };
        hintTimer.Tick += (_, _) => { hintTimer.Stop(); notice = null; UpdateHint(); };
        clockTimer.Tick += (_, _) => { CheckReminders(); RunAutoBackup(false); };
        audioTimer.Tick += (_, _) => { if (canvas.Audio.Card != null) canvas.InvalidateVisual(); else audioTimer.Stop(); };
        Closing += (_, _) => { EndEdit(); canvas.Audio.Stop(); SaveNow(); StopIntegration(); };
        Opened += OnOpened;
        ActualThemeVariantChanged += (_, _) => { navSignature = ""; RefreshAll(); };

        if (opt.Board is { } boardName && data.Boards.FirstOrDefault(b => b.Name.Equals(boardName, StringComparison.CurrentCultureIgnoreCase)) is Board start)
            ed.Open(start);
        var showDetails = opt.Details || (!readOnly && data.Settings.DetailsOpen);
        details.IsVisible = showDetails;
        detailsButton.IsChecked = showDetails;
        inboxPanel.IsVisible = opt.Inbox;
        inboxButton.IsChecked = opt.Inbox;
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
            if (opt.Select && ed.Board?.OnCanvas.FirstOrDefault(c => !c.IsArrow) is Card first) ed.Select(new[] { first.Id });
            if (opt.Tool is { } t) SetTool(t);
            await Task.Delay(300);
            if (opt.Trash) ShowTrash();
            if (opt.Templates) ShowTemplates();
            if (opt.QuickNote) OpenQuickNote("Packliste: Sonnencreme, Badetuch");
            await Task.Delay(900);
            var scale = double.TryParse(Environment.GetEnvironmentVariable("PINNWERK_SNAPSHOT_SCALE"), System.Globalization.CultureInfo.InvariantCulture, out var sc) ? sc : 1.0;
            var size = new PixelSize((int)(ClientSize.Width * scale), (int)(ClientSize.Height * scale));
            using var bmp = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
            bmp.Render(this);
            // Offene Dialoge liegen in einer eigenen Ebene über dem Fenster und werden mitgezeichnet.
            bmp.Save(path);
            if (quickNote is { } qn)
            {
                var qsize = new PixelSize((int)(qn.ClientSize.Width * scale), (int)(qn.ClientSize.Height * scale));
                using var qbmp = new RenderTargetBitmap(qsize, new Vector(96 * scale, 96 * scale));
                qbmp.Render(qn);
                qbmp.Save(Path.ChangeExtension(path, null) + "-quicknote.png");
                qn.Close();
            }
            Console.WriteLine($"SNAPSHOT {path}");
            Close();
            return;
        }

        canvas.Focus();
        clockTimer.Start();
        StartIntegration();
        CheckReminders();
        RunAutoBackup(false);
        if (opt.Note is { } note) AddQuickNote(note);
        if (opt.Files.Count > 0) ReceiveFiles(opt.Files);
        if (store.LoadNotice is { } loadNotice)
            await new ContentDialog { Title = "Daten wiederhergestellt", Content = new TextBlock { Text = loadNotice, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 }, CloseButtonText = "OK" }.ShowAsync(this);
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
        nav.ItemInvoked += OnNavInvoked;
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

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        Grid.SetRow(body, 1);
        grid.Children.Add(body);

        var host = new Panel { ClipToBounds = true };
        host.Children.Add(canvas);
        host.Children.Add(overlay);
        host.Children.Add(BuildRail());
        host.Children.Add(BuildPenBar());
        host.Children.Add(BuildZoomBar());
        host.Children.Add(BuildHintBar());
        host.Children.Add(emptyHint);
        host.Children.Add(noBoards);
        body.Children.Add(host);

        BuildInboxPanel();
        Grid.SetColumn(inboxPanel, 1);
        body.Children.Add(inboxPanel);

        details.Width = 300;
        details.BorderThickness = new Thickness(1, 0, 0, 0);
        details[!Border.BorderBrushProperty] = new DynamicResourceExtension("DividerStrokeColorDefaultBrush");
        details[!Border.BackgroundProperty] = new DynamicResourceExtension("LayerFillColorDefaultBrush");
        details.Child = new ScrollViewer { Content = detailsBody, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetColumn(details, 2);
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
        newMenu.Items.Add(Build.Item("Aufgabenliste", "Strg+Umschalt+L", () => NewCard(CardKind.Tasks), icon: Icons.Tasks));
        newMenu.Items.Add(Build.Item("Link …", "Strg+Umschalt+K", () => _ = AskLink(), icon: Icons.Link));
        newMenu.Items.Add(Build.Item("Bild …", null, () => _ = PickFiles(true), icon: Icons.Image));
        newMenu.Items.Add(Build.Item("Audio …", null, () => _ = PickFiles(false), icon: Icons.Audio));
        newMenu.Items.Add(new Separator());
        newMenu.Items.Add(Build.Item("Board", "Strg+Umschalt+N", () => NewBoard(null), icon: Icons.Board));
        newMenu.Items.Add(Build.Item("Unterboard hier", "Strg+Umschalt+B", NewSubBoardCard, ed.Board != null));
        newMenu.Items.Add(Build.Item("Aus Vorlage …", null, ShowTemplates, icon: Icons.Template));
        newMenu.Items.Add(Build.Item("Schnell-Notiz …", "Strg+Alt+N", () => OpenQuickNote(), icon: Icons.Bolt));
        newButton.Flyout = newMenu;
        actions.Children.Add(newButton);

        undoButton = Build.IconButton(Icons.Undo, "Rückgängig (Strg+Z)", Undo);
        redoButton = Build.IconButton(Icons.Redo, "Wiederholen (Strg+Y)", Redo);
        actions.Children.Add(undoButton);
        actions.Children.Add(redoButton);
        actions.Children.Add(Divider());

        var ic = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        ic.Children.Add(new Glyph(Icons.Inbox, 16) { VerticalAlignment = VerticalAlignment.Center });
        ic.Children.Add(new TextBlock { Text = "Unsortiert", VerticalAlignment = VerticalAlignment.Center });
        var pill = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 0), MinWidth = 18, Child = inboxCount };
        pill[!Border.BackgroundProperty] = new DynamicResourceExtension("ControlFillColorSecondaryBrush");
        inboxCount.HorizontalAlignment = HorizontalAlignment.Center;
        ic.Children.Add(pill);
        inboxButton.Content = ic;
        inboxButton.Padding = new Thickness(10, 7, 12, 7);
        inboxButton.Margin = new Thickness(2, 0);
        inboxButton.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(inboxButton, "Unsortiert: Karten, die noch keinen Platz auf der Fläche haben (Strg+Umschalt+U)");
        inboxButton.IsCheckedChanged += (_, _) => { inboxPanel.IsVisible = inboxButton.IsChecked == true; UpdateInbox(); };
        actions.Children.Add(inboxButton);

        var dc = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        dc.Children.Add(new Glyph(Icons.Details, 16) { VerticalAlignment = VerticalAlignment.Center });
        dc.Children.Add(new TextBlock { Text = "Details", VerticalAlignment = VerticalAlignment.Center });
        detailsButton.Content = dc;
        detailsButton.Padding = new Thickness(10, 7, 12, 7);
        detailsButton.Margin = new Thickness(2, 0);
        detailsButton.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(detailsButton, "Details ein- oder ausblenden (Strg+I)");
        detailsButton.IsCheckedChanged += (_, _) =>
        {
            details.IsVisible = detailsButton.IsChecked == true;
            if (!readOnly && ed.Data.Settings.DetailsOpen != details.IsVisible) { ed.Data.Settings.DetailsOpen = details.IsVisible; MarkDirty(); }
            UpdateDetails();
        };
        actions.Children.Add(detailsButton);

        var more = Build.IconButton(Icons.More, "Weitere Befehle", () => { });
        var moreMenu = new MenuFlyout();
        moreMenu.Items.Add(Build.Item("Alles zeigen", "Strg+9", canvas.ShowAll, icon: Icons.Fit));
        moreMenu.Items.Add(Build.Item("Originalgröße (100 %)", "Strg+0", canvas.ZoomReset));
        moreMenu.Items.Add(new Separator());
        moreMenu.Items.Add(Build.Item("Papierkorb …", null, ShowTrash, icon: Icons.Trash));
        moreMenu.Items.Add(Build.Item("Vorlagen …", null, ShowTemplates, icon: Icons.Template));
        moreMenu.Items.Add(Build.Item("Board als Vorlage sichern …", null, () => _ = SaveAsTemplate()));
        moreMenu.Items.Add(new Separator());
        moreMenu.Items.Add(Build.Item("Sicherung exportieren …", null, () => _ = ExportBackup(), icon: Icons.Backup));
        moreMenu.Items.Add(Build.Item("Sicherung wiederherstellen …", null, () => _ = ImportBackup()));
        moreMenu.Items.Add(Build.Item("Automatische Sicherung …", null, ShowAutoBackup));
        moreMenu.Items.Add(new Separator());
        moreMenu.Items.Add(Build.Item("Schnell-Notiz und „Senden an“ …", null, ShowCaptureSettings, icon: Icons.Send));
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

    Control BuildHintBar()
    {
        Floating(hintBar);
        hintBar.Child = hintText;
        hintBar.Padding = new Thickness(14, 8);
        hintBar.HorizontalAlignment = HorizontalAlignment.Center;
        hintBar.VerticalAlignment = VerticalAlignment.Bottom;
        hintBar.Margin = new Thickness(0, 0, 0, 16);
        hintBar.IsHitTestVisible = false;
        hintBar.IsVisible = false;
        return hintBar;
    }

    /// Schwebende Leiste über der Fläche (Werkzeuge, Zoom, Hinweise).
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
        s.Children.Add(new TextBlock { Text = "Doppelklicke auf die Fläche für eine Textkarte, nimm links ein Werkzeug oder ziehe Bilder hierher.", HorizontalAlignment = HorizontalAlignment.Center });
        return s;
    }

    Control BuildNoBoards()
    {
        var s = new StackPanel { Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 380 };
        s.Children.Add(new Glyph(Icons.BoardTile, 48) { HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0.5 });
        s.Children.Add(new TextBlock { Text = "Noch keine Boards", FontSize = 20, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
        s.Children.Add(new TextBlock { Text = "Ein Board ist eine freie Fläche für Notizen, Ideen und Pläne.", TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Opacity = 0.7 });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        var b = new Button { Content = "Neues Board" };
        b.Classes.Add("accent");
        b.Click += (_, _) => NewBoard(null);
        var t = new Button { Content = "Aus Vorlage …" };
        t.Click += (_, _) => ShowTemplates();
        row.Children.Add(b);
        row.Children.Add(t);
        s.Children.Add(row);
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
        penBar.IsVisible = has && canvas.Tool is Tool.Pen or Tool.Eraser;
        noBoards.IsVisible = !has;
        emptyHint.IsVisible = has && ed.Board!.Cards.Count == 0 && editor == null;
        UpdateCrumb();
        UpdateUndo();
        UpdateZoomLabel();
        UpdateInbox();
        UpdateDetails();
        UpdateHint();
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
            var t = new TextBlock
            {
                Text = b.Name, FontSize = 14, VerticalAlignment = VerticalAlignment.Center,
                FontWeight = last ? FontWeight.SemiBold : FontWeight.Normal, Opacity = last ? 1 : 0.62,
                TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 280,
            };
            if (!last)
            {
                var target = b;
                var btn = new Button { Content = t, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(2, 2) };
                ToolTip.SetTip(btn, $"„{b.Name}“ öffnen");
                btn.Click += (_, _) => OpenBoard(target);
                crumb.Children.Add(btn);
            }
            else crumb.Children.Add(t);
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

    // MARK: Hinweise

    string? notice;

    void ShowNotice(string text)
    {
        notice = text;
        hintTimer.Stop();
        hintTimer.Start();
        UpdateHint();
    }

    void UpdateHint()
    {
        var text = notice ?? canvas.Tool switch
        {
            Tool.Arrow => "Pfeil: von einer Karte auf eine andere ziehen. Esc beendet.",
            Tool.Pen => $"{Pens.Of(canvas.PenName).Title}: auf der Fläche zeichnen. 1–3 wechselt den Stift, 4 radiert, Esc beendet.",
            Tool.Eraser => "Radierer: über Striche fahren. Esc beendet.",
            _ => editor != null && EditingCard is Card c && IsMindmapNode(c)
                ? "Mindmap: Tab legt eine Kind-Karte an, Enter eine Geschwister-Karte, Umschalt+Enter macht eine neue Zeile."
                : null,
        };
        hintText.Text = text ?? "";
        hintBar.IsVisible = text != null && ed.Board != null;
    }

    // MARK: Navigation

    void RebuildNav()
    {
        var q = search.Text?.Trim() ?? "";
        var sig = string.Join("|", ed.Data.Boards.Select(b => $"{b.Id}:{b.Name}:{b.ParentId}:{b.Color}:{b.Symbol}:{b.Order}")) + "#" + q
            + "#" + ed.Data.Trash.Count
            + (q.Length > 0 ? "#" + string.Join(",", ed.Data.Boards.Select(b => b.Cards.Count + ":" + b.Cards.Sum(c => c.Text.Length))) : "");
        if (sig == navSignature && nav.MenuItems.Count > 0) { SyncNavSelection(); return; }
        navSignature = sig;
        syncingNav = true;

        nav.MenuItems.Clear();
        paneTitle.Text = q.Length > 0 ? "TREFFER" : "BOARDS";

        if (q.Length > 0)
        {
            bool Hit(Card c) => c.Text.Contains(q, StringComparison.CurrentCultureIgnoreCase) || c.LinkTitle.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                || (c.Items?.Any(i => i.Text.Contains(q, StringComparison.CurrentCultureIgnoreCase)) ?? false);
            var hits = ed.Data.Boards.Where(b => b.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || b.Cards.Any(Hit)).ToList();
            foreach (var b in hits)
            {
                var n = b.Cards.Count(Hit);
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
        var trash = new NavigationViewItem
        {
            Content = ed.Data.Trash.Count > 0 ? $"Papierkorb ({ed.Data.Trash.Count})" : "Papierkorb", SelectsOnInvoked = false, Tag = "trash",
            IconSource = new PathIconSource { Data = Geometry.Parse(Icons.Trash) },
        };
        ToolTip.SetTip(trash, "Gelöschte Karten und Boards 30 Tage lang zurückholen");
        nav.FooterMenuItems.Add(trash);

        syncingNav = false;
        SyncNavSelection();
    }

    NavigationViewItem MakeItem(Board b, bool children, string? label = null)
    {
        var item = new NavigationViewItem
        {
            Content = label ?? b.Name,
            Tag = b.Id,
            IconSource = new PathIconSource { Data = Geometry.Parse(b.Symbol.Length > 0 ? SymbolIcons.Of(b.Symbol) : Icons.BoardTile), Foreground = Tokens.Brush(Palette.Board(b.Color)) },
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

    void OnNavInvoked(object? sender, NavigationViewItemInvokedEventArgs e)
    {
        if (e.InvokedItemContainer is NavigationViewItem { Tag: "trash" }) ShowTrash();
    }

    void OpenBoard(Board b)
    {
        EndEdit();
        canvas.Tool = Tool.Select;
        ed.Open(b);
        MarkDirty();
        RefreshSelection();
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

    /// Unterboard als Karte auf der aktuellen Fläche (Doppelklick öffnet es).
    async void NewSubBoardCard()
    {
        EndEdit();
        if (ed.Board is null) return;
        var name = await AskName("Neues Unterboard", "Neues Board", "Anlegen");
        if (string.IsNullOrWhiteSpace(name)) return;
        var c = canvas.ScreenCenter;
        ed.AddSubBoard(name.Trim(), c.X, c.Y);
        canvas.Focus();
    }

    async Task Rename(Board b)
    {
        var name = await AskName("Board umbenennen", b.Name, "Umbenennen");
        if (name != null) ed.RenameBoard(b, name);
    }

    async Task ConfirmDelete(Board b)
    {
        var sub = ed.Data.Subtree(b).Count - 1;
        var cards = b.Cards.Count(c => !c.IsArrow);
        var what = sub > 0 ? $"Das Board, seine {cards} Karten und {sub} Unterboards kommen in den Papierkorb." : $"Das Board und seine {cards} Karten kommen in den Papierkorb.";
        var d = new ContentDialog
        {
            Title = $"„{b.Name}“ löschen?",
            Content = new TextBlock { Text = what + " Dort kannst du alles 30 Tage lang zurückholen.", TextWrapping = TextWrapping.Wrap, MaxWidth = 400 },
            PrimaryButtonText = "In den Papierkorb",
            CloseButtonText = "Abbrechen",
            DefaultButton = ContentDialogButton.Close,
        };
        if (await d.ShowAsync(this) == ContentDialogResult.Primary) ed.DeleteBoard(b);
    }

    async Task<string?> AskName(string title, string initial, string primary, string? watermark = null)
    {
        var tb = new TextBox { Text = initial, Width = 340, Watermark = watermark };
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
        canvas.Tool = Tool.Select;
        var c = canvas.ScreenCenter;
        if (ed.AddCard(kind, c.X, c.Y) is not Card card) return;
        if (Kinds.HasText(kind) || kind == CardKind.Kanban) BeginEdit(card, true);
    }

    /// Doppelklick auf Karten ohne Textfeld: Board öffnen, Link im Browser, Audio abspielen …
    void Activate(Card c)
    {
        switch (c.Kind)
        {
            case CardKind.Board or CardKind.Shortcut:
                if (ed.Data.Find(c.TargetBoardId) is Board b) OpenBoard(b);
                else ShowNotice("Das Board dieser Verknüpfung gibt es nicht mehr.");
                break;
            case CardKind.Link: OpenUrl(c.LinkUrl); break;
            case CardKind.Image:
                if (store.Media.Exists(c.ImageFile)) OpenPath(store.Media.PathOf(c.ImageFile));
                else ShowNotice("Die Bilddatei fehlt im Medienordner.");
                break;
            case CardKind.Audio: Play(c); break;
            case CardKind.Sticker: ShowStickerPicker(); break;
            case CardKind.Swatch: _ = EditSwatch(c); break;
        }
    }

    void Play(Card c)
    {
        if (c.LinkUrl.Length > 0 && SpotifyLink.Uri(c.LinkUrl) is string uri)
        {
            // Spotify spielt in der Spotify-App; ohne App öffnet sich die Webseite.
            if (!OpenUrl(uri, quiet: true)) OpenUrl(c.LinkUrl);
            return;
        }
        if (!canvas.Audio.Toggle(c.Id, store.Media.PathOf(c.AudioFile)))
        {
            ShowNotice(store.Media.Exists(c.AudioFile) ? "Diese Audiodatei kann Windows nicht abspielen." : "Die Audiodatei fehlt im Medienordner.");
            return;
        }
        audioTimer.Start();
        canvas.InvalidateVisual();
    }

    bool OpenUrl(string url, bool quiet = false)
    {
        try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); return true; }
        catch (Exception) { if (!quiet) ShowNotice("Die Adresse ließ sich nicht öffnen."); return false; }
    }

    void OpenPath(string path)
    {
        try { Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true }); }
        catch (Exception) { ShowNotice("Die Datei ließ sich nicht öffnen."); }
    }

    // MARK: Bearbeiten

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
        if (card.Kind == CardKind.Frame) fill = Colors.Transparent;
        if (card.Kind == CardKind.Column) fill = this.IsDark() ? Color.FromRgb(42, 43, 46) : Color.FromRgb(234, 233, 228);
        var singleLine = card.Kind is CardKind.Frame or CardKind.Column or CardKind.Link or CardKind.Image or CardKind.Swatch or CardKind.Audio;
        var text = card.Kind switch
        {
            CardKind.Tasks => TaskList.Text(card.Items ?? new()),
            CardKind.Link => card.LinkTitle,
            CardKind.Kanban => card.Text.Length > 0 ? card.Text : KanbanBoard.Standard,
            _ => card.Text,
        };
        var tb = new TextBox
        {
            Text = text,
            AcceptsReturn = !singleLine,
            AcceptsTab = false,
            TextWrapping = singleLine ? TextWrapping.NoWrap : TextWrapping.Wrap,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(card.Kind == CardKind.Note ? 6 : 8),
            MinHeight = 0, MinWidth = 0,
            VerticalContentAlignment = VerticalAlignment.Top,
            FontFamily = CardFontFaces.Family(card.Font),
            TextAlignment = card.Kind == CardKind.Shape ? TextAlignment.Center : TextAlignment.Left,
            FontWeight = card.Kind is CardKind.Frame or CardKind.Column ? FontWeight.SemiBold : FontWeight.Normal,
            Watermark = card.Kind switch
            {
                CardKind.Tasks => "Eine Aufgabe pro Zeile",
                CardKind.Table => "Spalten mit Tab, | oder ; trennen",
                CardKind.Timeline => "Eine Zeile pro Termin, z. B. „12.6. Abflug“",
                CardKind.Kanban => "# Spalte, darunter eine Karte pro Zeile",
                CardKind.Link => "Titel",
                CardKind.Image or CardKind.Swatch or CardKind.Audio => "Beschriftung",
                _ => null,
            },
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
        tb.AddHandler(KeyDownEvent, (object? _, KeyEventArgs e) => EditorKey(tb, e), RoutingStrategies.Tunnel);

        editor = tb;
        overlay.Children.Add(tb);
        PlaceEditor();
        emptyHint.IsVisible = false;
        UpdateHint();
        Dispatcher.UIThread.Post(() => { tb.Focus(); if (isNew || card.Kind == CardKind.Kanban && card.Text.Length == 0) tb.SelectAll(); else tb.CaretIndex = tb.Text?.Length ?? 0; });
        canvas.InvalidateVisual();
    }

    bool IsMindmapNode(Card c) =>
        c.Kind is CardKind.Note or CardKind.Text or CardKind.Shape && ed.Board?.OnCanvas.Any(a => a.IsArrow && (a.FromCard == c.Id || a.ToCard == c.Id)) == true;

    void EditorKey(TextBox tb, KeyEventArgs e)
    {
        var card = EditingCard;
        if (e.Key == Key.Escape || (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Control)))
        {
            EndEdit();
            canvas.Focus();
            e.Handled = true;
            return;
        }
        if (card is null) return;
        var mindmapable = card.Kind is CardKind.Note or CardKind.Text or CardKind.Shape;
        // Mindmap: Tab legt eine Kind-Karte an, Enter (in einer Mindmap) eine Geschwister-Karte.
        if (e.Key == Key.Tab && mindmapable && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            e.Handled = true;
            var id = card.Id;
            EndEdit();
            if (ed.Board?.Card(id) is not null && ed.AddMindmapNode(id, sibling: false) is Card child) BeginEdit(child, true);
            return;
        }
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && IsMindmapNode(card) && ed.MindmapParent(card.Id) != null)
        {
            e.Handled = true;
            var id = card.Id;
            EndEdit();
            if (ed.Board?.Card(id) is not null && ed.AddMindmapNode(id, sibling: true) is Card sib) BeginEdit(sib, true);
            return;
        }
        if (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Shift) && tb.AcceptsReturn)
        {
            var at = tb.CaretIndex;
            tb.Text = (tb.Text ?? "").Insert(at, "\n");
            tb.CaretIndex = at + 1;
            e.Handled = true;
        }
    }

    Card? EditingCard => editingId is Guid id ? ed.Board?.Cards.FirstOrDefault(c => c.Id == id) : null;

    void PlaceEditor()
    {
        if (editor is null || EditingCard is not Card c || ed.Board is null) return;
        var z = ed.Board.Zoom;
        var r = canvas.EditorRect(c);
        Canvas.SetLeft(editor, r.X);
        Canvas.SetTop(editor, r.Y);
        editor.Width = r.Width;
        var size = c.Kind is CardKind.Frame or CardKind.Column ? 14 : c.Kind == CardKind.Shape ? 14 : 13;
        editor.FontSize = size * z;
        if (c.Kind is CardKind.Frame or CardKind.Column or CardKind.Link or CardKind.Image or CardKind.Swatch or CardKind.Audio)
        {
            editor.Height = r.Height;
            editor.Padding = new Thickness(8 * z, 4 * z);
            return;
        }
        var grow = c.Kind == CardKind.Shape ? c.H : Math.Max(c.H, NeededHeight(c, editor.Text ?? ""));
        editor.Height = c.Kind == CardKind.Shape ? r.Height : grow * z;
        editor.Padding = new Thickness(12 * z, 9 * z, 12 * z, 9 * z);
    }

    static double NeededHeight(Card c, string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        var lineH = c.Kind == CardKind.Tasks ? TaskLayout.Row : 18;
        var ft = new FormattedText(text + (text.EndsWith('\n') ? " " : ""), System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(CardFontFaces.Family(c.Font)), 13, Brushes.Black) { MaxTextWidth = Math.Max(1, c.W - 24), LineHeight = lineH };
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
        if (card is null) { UpdateHint(); return; }
        var text = (tb.Text ?? "").TrimEnd();
        var removable = card.Kind is CardKind.Text or CardKind.Note or CardKind.Tasks or CardKind.Table or CardKind.Timeline;
        if (wasNew && removable && string.IsNullOrWhiteSpace(text) && !IsMindmapNode(card)) ed.Revert();
        else ed.SetText(card, text, NeededHeight(card, text));
        RefreshSelection();
    }

    void Undo() { EndEdit(); ed.Undo(); }
    void Redo() { EndEdit(); ed.Redo(); }

    void SetTool(Tool t)
    {
        EndEdit();
        canvas.Tool = canvas.Tool == t && t != Tool.Select ? Tool.Select : t;
        if (canvas.Tool != Tool.Select) ed.ClearSelection();
        canvas.Focus();
        RefreshSelection();
    }

    // MARK: Tastatur

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        var typing = FocusManager?.GetFocusedElement() is TextBox;
        e.Handled = true;

        if (ctrl && e.Key == Key.F) { search.Focus(); search.SelectAll(); return; }
        if (ctrl && alt && e.Key == Key.N) { OpenQuickNote(); return; }
        if (ctrl && shift && e.Key == Key.N) { NewBoard(null); return; }
        if (ctrl && !shift && e.Key == Key.N) { NewCard(CardKind.Text); return; }
        if (ctrl && shift && e.Key == Key.M) { NewCard(CardKind.Note); return; }
        if (ctrl && shift && e.Key == Key.L) { NewCard(CardKind.Tasks); return; }
        if (ctrl && shift && e.Key == Key.K) { _ = AskLink(); return; }
        if (ctrl && shift && e.Key == Key.B) { NewSubBoardCard(); return; }
        if (ctrl && shift && e.Key == Key.U) { inboxButton.IsChecked = inboxButton.IsChecked != true; return; }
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
            if (ctrl && e.Key == Key.C) { _ = CopySelection(cut: false); return; }
            if (ctrl && e.Key == Key.X) { _ = CopySelection(cut: true); return; }
            if (ctrl && e.Key == Key.V) { _ = PasteFromClipboard(plain: shift); return; }
            if (ctrl && e.Key == Key.G) { ed.AddFrame(); return; }
            if (ctrl && e.Key == Key.L) { ed.ToggleLock(); return; }
            if (ctrl && alt && e.Key is Key.Up or Key.Down)
            {
                ed.Reorder((e.Key == Key.Up ? 1 : -1) * (shift ? 2 : 1));
                return;
            }
            if (ctrl && e.Key == Key.E && ed.Selection.Count > 0) { ed.MoveToInbox(); return; }
            if (ctrl && e.Key == Key.K && ed.Selection.Count >= 2) { if (ed.ConnectSelection() == 0) ShowNotice("Diese Karten sind schon verbunden."); return; }
            if (!ctrl && !alt)
            {
                switch (e.Key)
                {
                    case Key.V: SetTool(Tool.Select); return;
                    case Key.A: SetTool(Tool.Arrow); return;
                    case Key.P: SetTool(Tool.Pen); return;
                    case Key.E: SetTool(Tool.Eraser); return;
                    case Key.D1 or Key.D2 or Key.D3 when canvas.Tool is Tool.Pen or Tool.Eraser:
                        ChoosePen(Pens.All[e.Key - Key.D1].Name); return;
                    case Key.D4 when canvas.Tool is Tool.Pen or Tool.Eraser:
                        SetTool(Tool.Eraser); return;
                }
            }
            switch (e.Key)
            {
                case Key.Delete or Key.Back: DeleteSelection(); return;
                case Key.Escape:
                    if (canvas.Tool != Tool.Select) { SetTool(Tool.Select); return; }
                    ed.ClearSelection(); return;
                case Key.Tab when ed.Selection.Count == 1 && ed.SelectedCards.First() is Card mm && mm.Kind is CardKind.Note or CardKind.Text or CardKind.Shape:
                    if (ed.AddMindmapNode(mm.Id, sibling: shift) is Card node) BeginEdit(node, true);
                    return;
                case Key.F2 or Key.Enter when ed.Selection.Count == 1:
                    var sel = ed.SelectedCards.First();
                    if (Kinds.HasText(sel.Kind) || sel.Kind is CardKind.Kanban or CardKind.Link or CardKind.Image or CardKind.Swatch or CardKind.Audio || !Kinds.Known(sel.KindName))
                        BeginEdit(sel, false);
                    else Activate(sel);
                    return;
                case Key.Left or Key.Right or Key.Up or Key.Down when ed.Selection.Count > 0:
                    var step = shift ? 10 : 1;
                    var (dx, dy) = e.Key switch { Key.Left => (-step, 0), Key.Right => (step, 0), Key.Up => (0, -step), _ => (0, step) };
                    ed.Checkpoint("Verschieben");
                    ed.DetachFromColumns();
                    ed.MoveSelection(dx, dy, ed.Followers());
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

    void DeleteSelection()
    {
        if (ed.Selection.Count == 0) return;
        var locked = ed.SelectedCards.Count(c => c.Locked);
        var n = ed.Delete();
        if (n > 0) ShowNotice(n == 1 ? "1 Karte liegt im Papierkorb. Strg+Z holt sie zurück." : $"{n} Karten liegen im Papierkorb. Strg+Z holt sie zurück.");
        else if (locked > 0) ShowNotice("Fixierte Karten werden nicht gelöscht. Löse zuerst die Position.");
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

    void OpenDataFolder()
    {
        var dir = store.Folder;
        Directory.CreateDirectory(dir);
        OpenPath(dir);
    }

    async void ShowAbout()
    {
        var v = typeof(MainWindow).Assembly.GetName().Version;
        await new ContentDialog
        {
            Title = "Pinnwerk für Windows",
            Content = new TextBlock { Text = $"Version {v?.ToString(3)}\nDeine Boards liegen nur auf diesem PC:\n{store.Path}\n\nIns Netz geht Pinnwerk nur, um Titel und Vorschaubild eines Links zu laden, den du selbst hinzufügst.", TextWrapping = TextWrapping.Wrap, MaxWidth = 440 },
            CloseButtonText = "OK",
        }.ShowAsync(this);
    }
}
