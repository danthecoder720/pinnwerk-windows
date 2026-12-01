using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using FluentAvalonia.UI.Controls;
using Pinnwerk.Core;

namespace Pinnwerk.App;

/// Werkzeugleiste links, Stiftleiste, Bilder, Links, Audio, Zwischenablage.
sealed partial class MainWindow
{
    readonly Dictionary<Tool, ToggleButton> toolButtons = new();
    readonly StackPanel penRow = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    List<Card> clipboardCards = new();
    string clipboardText = "";

    Control BuildRail()
    {
        var stack = new StackPanel { Spacing = 2 };
        Button Add(string icon, string tip, Action action)
        {
            var b = Build.IconButton(icon, tip, action);
            b.Padding = new Thickness(9);
            stack.Children.Add(b);
            return b;
        }
        void ToolToggle(Tool t, string icon, string tip)
        {
            var b = new ToggleButton { Content = new Glyph(icon, 18), Padding = new Thickness(9), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            ToolTip.SetTip(b, tip);
            b.Click += (_, _) => SetTool(t);
            toolButtons[t] = b;
            stack.Children.Add(b);
        }
        void Sep() => stack.Children.Add(new Border
        {
            Height = 1, Margin = new Thickness(8, 4),
            [!Border.BackgroundProperty] = new DynamicResourceExtension("DividerStrokeColorDefaultBrush"),
        });
        Add(Icons.Text, "Textkarte anlegen (Strg+N)", () => NewCard(CardKind.Text));
        Add(Icons.Note, "Notiz anlegen (Strg+Umschalt+M)", () => NewCard(CardKind.Note));
        Add(Icons.Tasks, "Aufgabenliste anlegen (Strg+Umschalt+L)", () => NewCard(CardKind.Tasks));
        Sep();
        ToolToggle(Tool.Arrow, Icons.Arrow, "Pfeil: von Karte zu Karte ziehen (A)");
        ToolToggle(Tool.Pen, Icons.Pen, "Stift: frei zeichnen (P)");
        Sep();
        Add(Icons.Board, "Unterboard als Karte anlegen (Strg+Umschalt+B)", NewSubBoardCard);
        Add(Icons.Column, "Spalte anlegen: Karten hineinziehen", () => NewCard(CardKind.Column));
        Sep();
        Add(Icons.Link, "Link hinzufügen (Strg+Umschalt+K)", () => _ = AskLink());
        Add(Icons.Image, "Bild hinzufügen", () => _ = PickFiles(true));
        Add(Icons.Audio, "Audio hinzufügen", () => _ = PickFiles(false));
        Add(Icons.Palette, "Farbkarte anlegen", () => NewCard(CardKind.Swatch));
        Sep();
        var more = Add(Icons.More, "Weitere Karten: Sticker, Formen, Rahmen, Tabelle, Zeitstrahl, Kanban, Mindmap", () => { });
        var menu = new MenuFlyout { Placement = PlacementMode.RightEdgeAlignedTop };
        menu.Items.Add(Build.Item("Sticker", null, () => NewCard(CardKind.Sticker), icon: Icons.Sticker));
        var shapes = new MenuItem { Header = "Form", Icon = new Glyph(Icons.Shape, 16) };
        foreach (var (name, title) in ShapeKinds.All)
            shapes.Items.Add(Build.Item(title, null, () => NewShape(name)));
        menu.Items.Add(shapes);
        menu.Items.Add(Build.Item("Rahmen um die Auswahl", "Strg+G", () => { if (ed.AddFrame() is null) NewCard(CardKind.Frame); }, icon: Icons.Frame));
        menu.Items.Add(new Separator());
        menu.Items.Add(Build.Item("Tabelle", null, () => NewCard(CardKind.Table), icon: Icons.Table));
        menu.Items.Add(Build.Item("Zeitstrahl", null, () => NewCard(CardKind.Timeline), icon: Icons.Timeline));
        menu.Items.Add(Build.Item("Kanban", null, () => NewCard(CardKind.Kanban), icon: Icons.Kanban));
        menu.Items.Add(Build.Item("Mindmap", null, NewMindmap, icon: Icons.Mindmap));
        more.Flyout = menu;

        Floating(rail);
        rail.Child = stack;
        rail.Padding = new Thickness(4);
        rail.HorizontalAlignment = HorizontalAlignment.Left;
        rail.VerticalAlignment = VerticalAlignment.Center;
        rail.Margin = new Thickness(16, 0, 0, 0);
        UpdateRail();
        return rail;
    }

    void UpdateRail()
    {
        foreach (var (t, b) in toolButtons) b.IsChecked = canvas.Tool == t || (t == Tool.Pen && canvas.Tool == Tool.Eraser);
        penBar.IsVisible = ed.Board != null && canvas.Tool is Tool.Pen or Tool.Eraser;
        UpdatePenBar();
    }

    void NewShape(string shape)
    {
        EndEdit();
        if (ed.Board is null) return;
        var c = canvas.ScreenCenter;
        if (ed.AddCard(CardKind.Shape, c.X, c.Y, "sky", card =>
        {
            card.Shape = shape;
            (card.W, card.H) = ShapeKinds.DefaultSize(shape);
        }) is Card created) BeginEdit(created, true);
    }

    void NewMindmap()
    {
        EndEdit();
        if (ed.Board is null) return;
        var c = canvas.ScreenCenter;
        if (ed.AddCard(CardKind.Note, c.X, c.Y, "sky", card => { (card.W, card.H) = Mindmap.NodeSize; card.Text = ""; }, "Mindmap anlegen") is Card root)
        {
            ShowNotice("Mindmap: Tab legt eine Kind-Karte an, Enter eine Geschwister-Karte.");
            BeginEdit(root, true);
        }
    }

    // MARK: Stifte

    Control BuildPenBar()
    {
        Floating(penBar);
        penBar.Child = penRow;
        penBar.Padding = new Thickness(6, 4);
        penBar.HorizontalAlignment = HorizontalAlignment.Center;
        penBar.VerticalAlignment = VerticalAlignment.Top;
        penBar.Margin = new Thickness(0, 12, 0, 0);
        penBar.IsVisible = false;
        return penBar;
    }

    void UpdatePenBar()
    {
        penRow.Children.Clear();
        if (!penBar.IsVisible) return;
        var dark = this.IsDark();
        for (int i = 0; i < Pens.All.Length; i++)
        {
            var p = Pens.All[i];
            var on = canvas.Tool == Tool.Pen && canvas.PenName == p.Name;
            var b = new ToggleButton
            {
                IsChecked = on, Padding = new Thickness(10, 6), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6,
                    Children =
                    {
                        new Border { Width = 18, Height = Math.Min(10, Math.Max(2, p.Width / 2)), CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center,
                            Background = new SolidColorBrush(PenSwatch(on ? canvas.PenColor : ed.Data.Settings.PenColors.GetValueOrDefault(p.Name, p.DefaultColor), dark), p.Opacity) },
                        new TextBlock { Text = p.Title, VerticalAlignment = VerticalAlignment.Center },
                    },
                },
            };
            ToolTip.SetTip(b, p.Help);
            var name = p.Name;
            b.Click += (_, _) => { ChoosePen(name); };
            penRow.Children.Add(b);
        }
        var eraser = new ToggleButton { IsChecked = canvas.Tool == Tool.Eraser, Content = new Glyph(Icons.Eraser, 16), Padding = new Thickness(9, 6), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
        ToolTip.SetTip(eraser, "Radierer: über Striche fahren (4)");
        eraser.Click += (_, _) => { canvas.Tool = Tool.Eraser; RefreshSelection(); };
        penRow.Children.Add(eraser);
        penRow.Children.Add(Divider());
        void Color(string name, string title)
        {
            var on = canvas.Tool == Tool.Pen && canvas.PenColor == name;
            var b = new Button
            {
                Width = 22, Height = 22, Padding = new Thickness(0), CornerRadius = new CornerRadius(11), Margin = new Thickness(2, 0),
                Background = new SolidColorBrush(PenSwatch(name, dark)), VerticalAlignment = VerticalAlignment.Center,
                BorderBrush = new SolidColorBrush(on ? Tokens.AccentOf(this) : Tokens.Stroke(dark)), BorderThickness = new Thickness(on ? 2.5 : 1),
            };
            ToolTip.SetTip(b, title);
            b.Click += (_, _) =>
            {
                canvas.PenColor = name;
                if (canvas.Tool != Tool.Pen) canvas.Tool = Tool.Pen;
                ed.Data.Settings.PenColors[canvas.PenName] = name;
                MarkDirty();
                RefreshSelection();
            };
            penRow.Children.Add(b);
        }
        Color("", "Schwarz");
        foreach (var nc in Palette.NoteColors) Color(nc.Name, nc.Title);
        var done = new Button { Content = "Fertig", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(done, "Zeichnen beenden (Esc)");
        done.Click += (_, _) => SetTool(Tool.Select);
        penRow.Children.Add(done);
    }

    static Color PenSwatch(string name, bool dark) =>
        Palette.Note(name) is { } nc ? Tokens.Rgb(nc.Strong) : dark ? Avalonia.Media.Color.FromRgb(235, 235, 235) : Avalonia.Media.Color.FromRgb(40, 40, 40);

    void ChoosePen(string name)
    {
        canvas.PenName = name;
        canvas.PenColor = ed.Data.Settings.PenColors.TryGetValue(name, out var c) ? c : Pens.Of(name).DefaultColor;
        canvas.Tool = Tool.Pen;
        if (!readOnly) { ed.Data.Settings.Pen = name; MarkDirty(); }
        RefreshSelection();
    }

    // MARK: Links, Bilder, Audio

    async Task AskLink(double? x = null, double? y = null)
    {
        EndEdit();
        if (ed.Board is null) return;
        string initial = "";
        if (Clipboard is { } cb && await ClipboardText(cb) is string t && LinkAddress.Strict(t.Trim()) != null) initial = t.Trim();
        var url = await AskName("Link hinzufügen", initial, "Hinzufügen", "https://…");
        if (string.IsNullOrWhiteSpace(url)) return;
        if (LinkAddress.Parse(url) is not Uri uri) { ShowNotice("Das ist keine gültige Webadresse."); return; }
        var c = canvas.ScreenCenter;
        if (ed.AddLink(uri.ToString(), x ?? c.X, y ?? c.Y) is Card card) LoadPreview(card);
    }

    /// Titel und Vorschaubild im Hintergrund laden. Klappt es nicht, bleibt die Karte mit der Adresse stehen.
    async void LoadPreview(Card card)
    {
        if (readOnly || opt.SelfTest || Environment.GetEnvironmentVariable("PINNWERK_OFFLINE") == "1") return;
        if (card.Kind != CardKind.Link) return;
        var id = card.Id;
        var url = card.LinkUrl;
        canvas.LoadingPreviews.Add(id);
        canvas.InvalidateVisual();
        var result = await LinkPreview.Fetch(url);
        canvas.LoadingPreviews.Remove(id);
        if (result is null)
        {
            canvas.InvalidateVisual();
            ShowNotice("Für diesen Link gab es keine Vorschau. Die Karte bleibt mit der Adresse stehen.");
            return;
        }
        var file = "";
        if (result.Image is { Length: > 0 } bytes)
        {
            try { file = store.Media.Import(bytes, result.ImageExtension); } catch (Exception) { file = ""; }
            if (file.Length > 0 && !ImageCache.IsReadableImage(store.Media.PathOf(file))) file = "";
        }
        ed.SetLinkPreview(id, result.Title, file);
        MarkDirty();
    }

    async Task PickFiles(bool images)
    {
        EndEdit();
        if (ed.Board is null) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = images ? "Bilder hinzufügen" : "Audio hinzufügen",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                images
                    ? new FilePickerFileType("Bilder") { Patterns = MediaStore.ImageExtensions.Select(e => "*" + e).ToArray() }
                    : new FilePickerFileType("Audio") { Patterns = MediaStore.AudioExtensions.Select(e => "*" + e).ToArray() },
            },
        });
        var paths = files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count == 0) return;
        var c = canvas.ScreenCenter;
        AddFiles(paths, c.X, c.Y);
    }

    /// Dateien auf die Fläche legen: Bilder als Bildkarte, Audio als Audiokarte, Textdateien als Text.
    void AddFiles(IReadOnlyList<string> paths, double x, double y)
    {
        if (ed.Board is null) return;
        int added = 0, skipped = 0;
        foreach (var path in paths)
        {
            var card = MakeFileCard(path, x + added * 28, y + added * 28, inbox: null);
            if (card is null) skipped++; else added++;
        }
        if (skipped > 0) ShowNotice(skipped == 1 ? "Eine Datei ließ sich nicht hinzufügen (Pinnwerk nimmt Bilder, Audio und Textdateien)." : $"{skipped} Dateien ließen sich nicht hinzufügen (Pinnwerk nimmt Bilder, Audio und Textdateien).");
    }

    /// Legt eine Karte für eine Datei an: auf der Fläche oder (inbox != null) in „Unsortiert“ dieses Boards.
    Card? MakeFileCard(string path, double x, double y, Board? inbox)
    {
        try
        {
            if (!File.Exists(path)) return null;
            if (MediaStore.IsImage(path) && ImageCache.IsReadableImage(path))
            {
                var (w, h) = ImageCache.SizeOf(path);
                var file = store.Media.Import(path);
                var scale = Math.Min(1, Math.Min(320 / w, 320 / h));
                if (inbox != null) return ed.AddToInbox(inbox, new Card { Kind = CardKind.Image, ImageFile = file, W = Math.Max(80, w * scale), H = Math.Max(60, h * scale) });
                return ed.AddImage(file, Math.Max(80, w * scale), Math.Max(60, h * scale), x, y);
            }
            if (MediaStore.IsAudio(path))
            {
                var file = store.Media.Import(path);
                var title = Path.GetFileNameWithoutExtension(path);
                if (inbox != null) { var (aw, ah) = CardGeometry.Default(CardKind.Audio); return ed.AddToInbox(inbox, new Card { Kind = CardKind.Audio, AudioFile = file, Text = title, W = aw, H = ah }); }
                return ed.AddAudio(file, title, x, y);
            }
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".url" && File.ReadAllLines(path).FirstOrDefault(l => l.StartsWith("URL=", StringComparison.OrdinalIgnoreCase)) is string line
                && LinkAddress.Strict(line[4..].Trim()) is Uri uri)
            {
                if (inbox != null) { var (lw, lh) = CardGeometry.Default(CardKind.Link); return ed.AddToInbox(inbox, new Card { Kind = CardKind.Link, LinkUrl = uri.ToString(), W = lw, H = lh }); }
                var link = ed.AddLink(uri.ToString(), x, y);
                if (link != null) LoadPreview(link);
                return link;
            }
            if (ext is ".txt" or ".md" or ".markdown" or ".csv" && new FileInfo(path).Length < 200_000)
            {
                var text = File.ReadAllText(path).Trim();
                if (text.Length > 20_000) text = text[..20_000];
                if (inbox != null) { var (tw, th) = CardGeometry.Default(CardKind.Text); return ed.AddToInbox(inbox, new Card { Kind = CardKind.Text, Text = text, W = tw, H = th }); }
                return ed.AddCard(CardKind.Text, x, y, setup: c => c.Text = text);
            }
        }
        catch (Exception) { }
        return null;
    }

    // MARK: Zwischenablage

    static async Task<string?> ClipboardText(IClipboard cb)
    {
        try { return await cb.TryGetTextAsync(); } catch (Exception) { return null; }
    }

    async Task CopySelection(bool cut)
    {
        if (ed.Selection.Count == 0) return;
        clipboardCards = ed.CopySelection();
        clipboardText = string.Join("\n\n", ed.SelectedCards.Where(c => !c.IsArrow).Select(CardAsText).Where(t => t.Length > 0));
        try { if (Clipboard is { } cb) await cb.SetTextAsync(clipboardText.Length > 0 ? clipboardText : " "); } catch (Exception) { }
        if (cut) DeleteSelection();
        else ShowNotice(clipboardCards.Count == 1 ? "1 Karte kopiert." : $"{clipboardCards.Count} Karten kopiert.");
    }

    static string CardAsText(Card c) => c.Kind switch
    {
        CardKind.Tasks => string.Join("\n", (c.Items ?? new()).Select(i => (i.Done ? "[x] " : "[ ] ") + i.Text)),
        CardKind.Link => c.LinkUrl,
        CardKind.Swatch => c.Swatch,
        _ => c.Text,
    };

    async Task PasteFromClipboard(bool plain)
    {
        EndEdit();
        if (ed.Board is null || Clipboard is not { } cb) return;
        var at = canvas.ScreenCenter;
        // Eigene Karten: wenn der Text in der Zwischenablage noch derselbe ist, den Pinnwerk hineingelegt hat.
        var text = await ClipboardText(cb);
        if (!plain && clipboardCards.Count > 0 && (text ?? "").Trim() == clipboardText.Trim())
        {
            var pasted = ed.Paste(clipboardCards, at.X, at.Y);
            if (pasted.Any(c => c.Kind == CardKind.Shortcut) && clipboardCards.Any(c => c.Kind == CardKind.Board))
                ShowNotice("Boards wurden als Verknüpfung eingesetzt: Ein Board gibt es nur einmal.");
            return;
        }
        try
        {
#pragma warning disable CS0618
            if (await cb.GetDataAsync(DataFormats.Files) is IEnumerable<IStorageItem> items
                && items.Select(i => i.TryGetLocalPath()).OfType<string>().ToList() is { Count: > 0 } paths)
            {
                AddFiles(paths, at.X, at.Y);
                return;
            }
            // Bild in der Zwischenablage (z. B. ein Bildschirmausschnitt). Windows liefert es als PNG.
            var formats = await cb.GetFormatsAsync();
            var png = formats.FirstOrDefault(f => f.Equals("PNG", StringComparison.OrdinalIgnoreCase) || f == "image/png");
            if (png != null && await cb.GetDataAsync(png) is byte[] bytes && bytes.Length > 0)
            {
                var file = store.Media.Import(bytes, ".png");
                var full = store.Media.PathOf(file);
                if (ImageCache.IsReadableImage(full))
                {
                    var (w, h) = ImageCache.SizeOf(full);
                    var scale = Math.Min(1, Math.Min(320 / w, 320 / h));
                    ed.AddImage(file, Math.Max(80, w * scale), Math.Max(60, h * scale), at.X, at.Y);
                    return;
                }
            }
#pragma warning restore CS0618
        }
        catch (Exception) { }
        if (!string.IsNullOrWhiteSpace(text)) PasteText(text, at.X, at.Y, smart: !plain);
    }

    /// Eingefügter Text: Links werden Linkkarten, Tabellen Tabellen, Listen Aufgaben; sonst eine Textkarte.
    void PasteText(string text, double x, double y, bool smart)
    {
        if (ed.Board is null) return;
        text = text.Replace("\r\n", "\n").Trim();
        if (text.Length == 0) return;
        if (!smart) { ed.AddCard(CardKind.Text, x, y, setup: c => c.Text = text, name: "Als Text einsetzen"); return; }
        var r = SmartPaste.Classify(text);
        switch (r.Kind)
        {
            case SmartPaste.Kind.Links:
                ed.Checkpoint("Links einsetzen");
                var i = 0;
                foreach (var uri in r.Links.Take(20))
                {
                    var (lw, lh) = CardGeometry.Default(CardKind.Link);
                    var b = ed.Board;
                    var card = new Card { Kind = CardKind.Link, LinkUrl = uri.ToString(), W = lw, H = lh, X = x - lw / 2 + i * 24, Y = y - lh / 2 + i * (lh + 16), Z = Store.NextZ(b) };
                    if (SpotifyLink.Is(card.LinkUrl)) { card.Kind = CardKind.Audio; card.Artist = "Spotify"; (card.W, card.H) = CardGeometry.Default(CardKind.Audio); }
                    b.Cards.Add(card);
                    i++;
                }
                ed.Commit("Links einsetzen");
                foreach (var c in ed.Board.Cards.Where(c => c.Kind == CardKind.Link && c.LinkTitle.Length == 0 && c.ImageFile.Length == 0).TakeLast(i)) LoadPreview(c);
                ShowNotice(i == 1 ? "Als Linkkarte eingesetzt. Strg+Umschalt+V setzt nur den Text ein." : $"{i} Linkkarten eingesetzt. Strg+Umschalt+V setzt nur den Text ein.");
                break;
            case SmartPaste.Kind.Table:
                ed.AddCard(CardKind.Table, x, y, setup: c => c.Text = text, name: "Tabelle einsetzen");
                ShowNotice("Als Tabelle eingesetzt. Strg+Umschalt+V setzt nur den Text ein.");
                break;
            case SmartPaste.Kind.Tasks:
                ed.AddCard(CardKind.Tasks, x, y, setup: c =>
                {
                    c.Items = r.Tasks;
                    c.H = TaskLayout.Height(r.Tasks.Count);
                }, name: "Aufgaben einsetzen");
                ShowNotice("Als Aufgabenliste eingesetzt. Strg+Umschalt+V setzt nur den Text ein.");
                break;
            default:
                ed.AddCard(CardKind.Text, x, y, setup: c => c.Text = r.Text, name: "Einsetzen");
                break;
        }
    }

    // MARK: Sticker und Farbkarten

    void ShowStickerPicker()
    {
        var grid = new WrapPanel { Width = 8 * 40 };
        var flyout = new Flyout { Content = grid, Placement = PlacementMode.Pointer };
        foreach (var s in StickerSet.All)
        {
            var b = new Button { Content = new TextBlock { Text = s, FontSize = 20 }, Width = 38, Height = 38, Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            b.Click += (_, _) => { ed.SetSticker(s); flyout.Hide(); };
            grid.Children.Add(b);
        }
        flyout.ShowAt(canvas, true);
    }

    async Task EditSwatch(Card c)
    {
        var picker = new SwatchPicker(SwatchColor.Parse(c.Swatch) ?? SwatchColor.Parse(SwatchColor.Default)!.Value, this.IsDark());
        var d = new ContentDialog { Title = "Farbe wählen", Content = picker, PrimaryButtonText = "Übernehmen", CloseButtonText = "Abbrechen", DefaultButton = ContentDialogButton.Primary };
        if (await d.ShowAsync(this) == ContentDialogResult.Primary && ed.Board?.Card(c.Id) is Card card)
            ed.SetSwatch(card, picker.Value.Hex);
    }
}

/// Eigene Farbauswahl (FluentAvalonia bringt keine mit): Farbton, Sättigung, Helligkeit, Hex-Feld und Vorgaben.
sealed class SwatchPicker : StackPanel
{
    public SwatchColor Value { get; private set; }
    readonly Border preview = new() { Height = 56, CornerRadius = new CornerRadius(8) };
    readonly Slider hue = new() { Minimum = 0, Maximum = 360 }, sat = new() { Minimum = 0, Maximum = 100 }, light = new() { Minimum = 0, Maximum = 100 };
    readonly TextBox hex = new() { Width = 120 };
    bool syncing;

    public SwatchPicker(SwatchColor start, bool dark)
    {
        Spacing = 10;
        Width = 340;
        Children.Add(preview);
        Row("Farbton", hue);
        Row("Sättigung", sat);
        Row("Helligkeit", light);
        var hexRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        hexRow.Children.Add(new TextBlock { Text = "Hex", Width = 80, VerticalAlignment = VerticalAlignment.Center });
        hexRow.Children.Add(hex);
        Children.Add(hexRow);
        var presets = new WrapPanel();
        foreach (var p in new[] { "#E0503C", "#F08A24", "#F2C230", "#2F9E62", "#2BA5A0", "#2E7CD6", "#5B6CD8", "#7C5BD8", "#D2477A", "#8A6A4F", "#4A4A4A", "#FFFFFF" })
        {
            var col = SwatchColor.Parse(p)!.Value;
            var b = new Button
            {
                Width = 24, Height = 24, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(0), CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromRgb(col.R, col.G, col.B)), BorderBrush = new SolidColorBrush(Tokens.Stroke(dark)), BorderThickness = new Thickness(1),
            };
            ToolTip.SetTip(b, p);
            b.Click += (_, _) => Set(col, fromSliders: false);
            presets.Children.Add(b);
        }
        Children.Add(presets);
        foreach (var s in new[] { hue, sat, light }) s.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty && !syncing) Set(SwatchColor.FromHsl(hue.Value, sat.Value / 100, light.Value / 100), fromSliders: true); };
        hex.TextChanged += (_, _) => { if (!syncing && SwatchColor.Parse(hex.Text) is SwatchColor c) Set(c, fromSliders: false, fromHex: true); };
        Set(start, fromSliders: false);
    }

    void Row(string label, Slider s)
    {
        var g = new DockPanel();
        var t = new TextBlock { Text = label, Width = 80, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(t, Dock.Left);
        g.Children.Add(t);
        g.Children.Add(s);
        Children.Add(g);
    }

    void Set(SwatchColor c, bool fromSliders, bool fromHex = false)
    {
        Value = c;
        syncing = true;
        preview.Background = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
        if (!fromSliders) { var (h, s, l) = c.Hsl; hue.Value = h; sat.Value = s * 100; light.Value = l * 100; }
        if (!fromHex) hex.Text = c.Hex;
        syncing = false;
    }
}
