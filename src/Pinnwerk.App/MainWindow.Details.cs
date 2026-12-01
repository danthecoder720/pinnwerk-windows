using Avalonia.Platform.Storage;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using FluentAvalonia.UI.Controls;
using Pinnwerk.Core;

namespace Pinnwerk.App;

/// Detailbereich rechts und Kontextmenüs.
sealed partial class MainWindow
{
    void UpdateDetails()
    {
        detailsBody.Children.Clear();
        if (!details.IsVisible) return;
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var close = Build.IconButton(Icons.Plus, "Details schließen (Strg+I)", () => detailsButton.IsChecked = false);
        close.Content = new TextBlock { Text = "✕", FontSize = 12 };
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(new TextBlock { Text = "Details", FontSize = 18, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        detailsBody.Children.Add(head);

        if (ed.Board is not Board board) return;
        var sel = ed.SelectedCards.Where(c => !c.InInbox).ToList();
        if (sel.Count == 0) { BoardDetails(board); AddShortcuts(); return; }

        var kinds = sel.Select(c => c.Kind).Distinct().ToList();
        var one = sel.Count == 1 ? sel[0] : null;
        detailsBody.Children.Add(new TextBlock
        {
            Text = one != null ? (Kinds.Known(one.KindName) ? Kinds.Title(one.Kind) : "Karte aus einer neueren Fassung") : $"{sel.Count} Karten",
            Opacity = 0.65, Margin = new Thickness(0, 4, 0, 0),
        });

        // Farbe: Text/Notiz, Formen, Rahmen, Spalten, Pfeile, Striche, Boardkarten.
        if (sel.All(c => c.Kind is CardKind.Text or CardKind.Note or CardKind.Shape or CardKind.Frame or CardKind.Column or CardKind.Arrow or CardKind.Stroke or CardKind.Board))
            ColorRow(sel);

        if (one?.Kind is CardKind.Board or CardKind.Shortcut && ed.Data.Find(one.TargetBoardId) is Board target)
        {
            detailsBody.Children.Add(Build.Caption("Board"));
            var open = new Button { Content = Labeled(Icons.Board, $"„{target.Name}“ öffnen") };
            open.Click += (_, _) => OpenBoard(target);
            detailsBody.Children.Add(open);
            if (one.Kind == CardKind.Board) SymbolRow(target);
        }

        if (sel.All(c => Kinds.HasFont(c.Kind)))
        {
            detailsBody.Children.Add(Build.Caption("Schrift"));
            var cur = sel.Select(c => c.Font).Distinct().ToList();
            detailsBody.Children.Add(Segmented(CardFonts.All, cur.Count == 1 ? cur[0] : null, ed.SetFont, f => CardFontFaces.Family(f)));
        }
        if (kinds.Count == 1 && kinds[0] == CardKind.Shape)
        {
            detailsBody.Children.Add(Build.Caption("Form"));
            var cur = sel.Select(ShapeKinds.Of).Distinct().ToList();
            detailsBody.Children.Add(Segmented(ShapeKinds.All, cur.Count == 1 ? cur[0] : null, ed.SetShape));
        }
        if (kinds.Count == 1 && kinds[0] == CardKind.Sticker)
        {
            detailsBody.Children.Add(Build.Caption("Sticker"));
            var grid = new WrapPanel();
            foreach (var s in StickerSet.All)
            {
                var b = new Button { Content = new TextBlock { Text = s, FontSize = 18 }, Width = 34, Height = 34, Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
                b.Click += (_, _) => ed.SetSticker(s);
                grid.Children.Add(b);
            }
            detailsBody.Children.Add(grid);
        }
        if (one?.Kind == CardKind.Swatch) SwatchDetails(one);
        if (one?.Kind == CardKind.Tasks) TaskDetails(one);
        if (one?.Kind == CardKind.Link) LinkDetails(one);
        if (one?.Kind == CardKind.Audio) AudioDetails(one);
        if (one?.Kind == CardKind.Table && TableData.Parse(one.Text) is { Count: > 1 } rows)
        {
            detailsBody.Children.Add(Build.Caption("Tabelle"));
            detailsBody.Children.Add(Hint($"{rows.Count - 1} Zeilen, {rows[0].Count} Spalten. Spalten mit Zahlen bekommen eine Summe."));
        }
        if (one?.Kind is CardKind.Timeline or CardKind.Kanban)
            detailsBody.Children.Add(Hint(one.Kind == CardKind.Timeline
                ? "Doppelklicken zum Bearbeiten: eine Zeile pro Termin, z. B. „12.6. Abflug“ oder „2026-07-01 Rückflug“."
                : "Karten zwischen den Spalten ziehen. Doppelklicken zum Bearbeiten: „# Spalte“, darunter eine Karte pro Zeile."));
        if (sel.Any(c => c.IsArrow))
        {
            detailsBody.Children.Add(Build.Caption("Pfeil"));
            var rev = new Button { Content = "Richtung umkehren" };
            rev.Click += (_, _) => ed.ReverseArrows();
            detailsBody.Children.Add(rev);
        }

        if (sel.Any(c => !c.IsArrow))
        {
            detailsBody.Children.Add(Build.Caption("Position"));
            var lockRow = new DockPanel();
            var toggle = new ToggleSwitch { IsChecked = sel.All(c => c.Locked), OnContent = "", OffContent = "", MinWidth = 0 };
            toggle.IsCheckedChanged += (_, _) => ed.ToggleLock();
            DockPanel.SetDock(toggle, Dock.Right);
            lockRow.Children.Add(toggle);
            var lockText = new StackPanel();
            lockText.Children.Add(new TextBlock { Text = "Position fixieren" });
            lockText.Children.Add(new TextBlock { Text = "Fixierte Karten lassen sich nicht verschieben oder löschen.", FontSize = 12, Opacity = 0.65, TextWrapping = TextWrapping.Wrap });
            lockRow.Children.Add(lockText);
            detailsBody.Children.Add(lockRow);
            if (one != null && !one.IsArrow)
                detailsBody.Children.Add(new TextBlock { Text = $"X {Math.Round(one.X)} · Y {Math.Round(one.Y)} · {Math.Round(one.W)} × {Math.Round(one.H)}", FontSize = 12, Opacity = 0.55, Margin = new Thickness(0, 8, 0, 0) });
        }

        if (sel.Count >= 2)
        {
            detailsBody.Children.Add(Build.Caption("Anordnen"));
            var wrap = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
            foreach (var m in Enum.GetValues<ArrangeMode>())
            {
                var b = new Button { Content = Pinnwerk.Core.Arrange.Title(m), FontSize = 12, Padding = new Thickness(8, 4) };
                b.Click += (_, _) => ed.Arrange(m);
                wrap.Children.Add(b);
            }
            detailsBody.Children.Add(wrap);
        }

        detailsBody.Children.Add(Build.Caption("Aktionen"));
        var acts = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        var dup = new Button { Content = Labeled(Icons.Copy, "Duplizieren") };
        dup.Click += (_, _) => ed.Duplicate();
        var inbox = new Button { Content = Labeled(Icons.Inbox, "Nach „Unsortiert“") };
        inbox.Click += (_, _) => ed.MoveToInbox();
        var del = new Button { Content = Labeled(Icons.Trash, "Löschen") };
        del.Click += (_, _) => DeleteSelection();
        acts.Children.Add(dup);
        if (sel.Any(c => !c.IsArrow && c.Kind != CardKind.Board)) acts.Children.Add(inbox);
        acts.Children.Add(del);
        detailsBody.Children.Add(acts);
        AddShortcuts();
    }

    static TextBlock Hint(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.65, FontSize = 12, Margin = new Thickness(0, 6, 0, 0) };

    void BoardDetails(Board board)
    {
        detailsBody.Children.Add(new TextBlock { Text = board.Name, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 12, 0, 2), TextWrapping = TextWrapping.Wrap });
        var n = board.Cards.Count(c => !c.IsArrow && !c.InInbox);
        detailsBody.Children.Add(new TextBlock { Text = $"{n} {(n == 1 ? "Karte" : "Karten")} · angelegt am {board.Created.ToLocalTime():d}", Opacity = 0.65, FontSize = 12 });

        detailsBody.Children.Add(Build.Caption("Farbe"));
        var row = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        foreach (var (name, rgb) in Palette.BoardColors)
        {
            var on = board.Color == name || (board.Color.Length == 0 && name == "blue");
            var b = new Button
            {
                Width = 28, Height = 28, Padding = new Thickness(0), CornerRadius = new CornerRadius(14),
                Background = Tokens.Brush(rgb), BorderBrush = new SolidColorBrush(on ? Tokens.AccentOf(this) : Colors.Transparent), BorderThickness = new Thickness(on ? 2.5 : 0),
            };
            ToolTip.SetTip(b, Palette.BoardColorTitles.GetValueOrDefault(name, name));
            b.Click += (_, _) => ed.SetBoardColor(board, name);
            row.Children.Add(b);
        }
        detailsBody.Children.Add(row);
        SymbolRow(board);

        detailsBody.Children.Add(Build.Caption("Hintergrund"));
        detailsBody.Children.Add(Segmented(BoardPatterns.All, BoardPatterns.Of(board), p => ed.SetBackground(pattern: p)));
        var tints = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        var dark = this.IsDark();
        foreach (var (hex, title) in new[] { ("", "Standard"), ("#EAF2FB", "Himmel"), ("#EEF6EF", "Salbei"), ("#FBF3E4", "Sand"), ("#FBEDEA", "Koralle"), ("#F1EEFA", "Lavendel"), ("#ECECEC", "Grau") })
        {
            var on = board.BackgroundColor == hex;
            var col = hex.Length > 0 ? Tokens.Rgb(SwatchColor.Parse(hex)!.Value.Rgb) : Tokens.Canvas(dark);
            var b = new Button
            {
                Width = 28, Height = 28, Padding = new Thickness(0), CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(col),
                BorderBrush = new SolidColorBrush(on ? Tokens.AccentOf(this) : Tokens.Stroke(dark)), BorderThickness = new Thickness(on ? 2.5 : 1),
            };
            ToolTip.SetTip(b, title);
            b.Click += (_, _) => ed.SetBackground(color: hex);
            tints.Children.Add(b);
        }
        detailsBody.Children.Add(tints);
        var imgRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        var pick = new Button { Content = Labeled(Icons.Image, board.BackgroundImage.Length > 0 ? "Anderes Bild …" : "Bild als Hintergrund …") };
        pick.Click += async (_, _) =>
        {
            var files = await StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
            {
                Title = "Hintergrundbild wählen",
                FileTypeFilter = new[] { new Avalonia.Platform.Storage.FilePickerFileType("Bilder") { Patterns = MediaStore.ImageExtensions.Select(e => "*" + e).ToArray() } },
            });
            if (files.FirstOrDefault()?.TryGetLocalPath() is string path && ImageCache.IsReadableImage(path))
                ed.SetBackground(image: store.Media.Import(path));
        };
        imgRow.Children.Add(pick);
        if (board.BackgroundImage.Length > 0)
        {
            var rm = new Button { Content = "Entfernen" };
            rm.Click += (_, _) => ed.SetBackground(image: "");
            imgRow.Children.Add(rm);
        }
        detailsBody.Children.Add(imgRow);

        detailsBody.Children.Add(Hint("Klicke eine Karte an, um Farbe, Schrift und Position einzustellen."));
    }

    void SymbolRow(Board board)
    {
        detailsBody.Children.Add(Build.Caption("Symbol"));
        var grid = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
        void Add(string name, string title, string path)
        {
            var on = board.Symbol == name;
            var b = new Button
            {
                Width = 34, Height = 34, Padding = new Thickness(0), Content = new Glyph(path, 18),
                BorderBrush = new SolidColorBrush(on ? Tokens.AccentOf(this) : Colors.Transparent), BorderThickness = new Thickness(on ? 2 : 0),
            };
            if (!on) b.Background = Brushes.Transparent;
            ToolTip.SetTip(b, title);
            b.Click += (_, _) => ed.SetBoardSymbol(board, name);
            grid.Children.Add(b);
        }
        Add("", "Kein Symbol", Icons.BoardTile);
        foreach (var (name, title) in BoardSymbols.All) Add(name, title, SymbolIcons.Of(name));
        detailsBody.Children.Add(grid);
    }

    void ColorRow(List<Card> sel)
    {
        detailsBody.Children.Add(Build.Caption("Farbe"));
        var swatches = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        string ColorOf(Card c) => c.Kind == CardKind.Text ? "" : c.Kind == CardKind.Board ? (ed.Data.Find(c.TargetBoardId)?.Color ?? "") : c.Color;
        var current = sel.Select(ColorOf).Distinct().ToList();
        var dark = this.IsDark();
        var strong = sel.All(c => c.Kind is CardKind.Arrow or CardKind.Stroke);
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
            if (name == "" && !strong) b.Content = new Border { Width = 18, Height = 2, Background = new SolidColorBrush(Tokens.Ink3(dark)), RenderTransform = new RotateTransform(-45) };
            ToolTip.SetTip(b, title);
            b.Click += (_, _) => ed.SetColor(name);
            swatches.Children.Add(b);
        }
        if (sel.All(c => c.Kind == CardKind.Board))
        {
            foreach (var (name, rgb) in Palette.BoardColors) Swatch(name, Palette.BoardColorTitles.GetValueOrDefault(name, name), Tokens.Rgb(rgb), Tokens.Rgb(rgb));
        }
        else
        {
            Swatch("", strong ? "Schwarz" : sel.All(c => c.Kind is CardKind.Text or CardKind.Note) ? "Keine Farbe (Textkarte)" : "Keine Farbe",
                strong ? PenSwatch("", dark) : Tokens.Card(dark), Tokens.Stroke(dark));
            foreach (var nc in Palette.NoteColors)
                Swatch(nc.Name, nc.Title, strong ? Tokens.Rgb(nc.Strong) : Tokens.Rgb(dark ? nc.DarkFill : nc.Fill), Tokens.Rgb(dark ? nc.DarkLine : nc.Line));
        }
        detailsBody.Children.Add(swatches);
    }

    Control Segmented((string Name, string Title)[] items, string? current, Action<string> pick, Func<string, FontFamily>? font = null)
    {
        var wrap = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
        foreach (var (name, title) in items)
        {
            var b = new Avalonia.Controls.Primitives.ToggleButton { Content = title, IsChecked = current == name, Padding = new Thickness(10, 5), FontSize = 12 };
            if (font != null) b.FontFamily = font(name);
            b.Click += (_, _) => pick(name);
            wrap.Children.Add(b);
        }
        return wrap;
    }

    void SwatchDetails(Card c)
    {
        detailsBody.Children.Add(Build.Caption("Farbwert"));
        var col = SwatchColor.Parse(c.Swatch) ?? SwatchColor.Parse(SwatchColor.Default)!.Value;
        var tb = new TextBox { Text = col.Format(c.SwatchFormat), Watermark = "#4A90D9, rgb(…) oder hsl(…)" };
        tb.LostFocus += (_, _) =>
        {
            if (ed.Board?.Card(c.Id) is not Card card) return;
            if (!ed.SetSwatch(card, tb.Text ?? "")) ShowNotice("Diesen Farbwert kenne ich nicht. Beispiele: #4A90D9, rgb(74, 144, 217), hsl(210, 64%, 57%).");
        };
        tb.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) { canvas.Focus(); e.Handled = true; } };
        detailsBody.Children.Add(tb);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        var pick = new Button { Content = Labeled(Icons.Palette, "Farbe wählen …") };
        pick.Click += (_, _) => _ = EditSwatch(c);
        var copy = new Button { Content = Labeled(Icons.Copy, "Kopieren") };
        copy.Click += async (_, _) => { if (Clipboard is { } cb) { await cb.SetTextAsync(col.Format(c.SwatchFormat)); ShowNotice($"{col.Format(c.SwatchFormat)} kopiert."); } };
        row.Children.Add(pick);
        row.Children.Add(copy);
        detailsBody.Children.Add(row);
        detailsBody.Children.Add(Build.Caption("Format"));
        detailsBody.Children.Add(Segmented(new[] { ("hex", "Hex"), ("rgb", "RGB"), ("hsl", "HSL") }, c.SwatchFormat.Length > 0 ? c.SwatchFormat : "hex", ed.SetSwatchFormat));
    }

    void TaskDetails(Card c)
    {
        var items = c.Items ?? new();
        detailsBody.Children.Add(Build.Caption("Aufgaben"));
        detailsBody.Children.Add(new TextBlock { Text = TaskList.Summary(items), Opacity = 0.65, FontSize = 12, Margin = new Thickness(0, 0, 0, 6) });
        for (int i = 0; i < items.Count; i++)
        {
            var it = items[i];
            var index = i;
            var box = new StackPanel { Spacing = 4, Margin = new Thickness(0, 4, 0, 8) };
            var check = new CheckBox { Content = it.Text, IsChecked = it.Done };
            check.IsCheckedChanged += (_, _) => { if (ed.Board?.Card(c.Id) is Card card && (card.Items?[index].Done ?? false) != (check.IsChecked == true)) ed.ToggleTask(card, index); };
            box.Children.Add(check);
            if (!it.Done)
            {
                var due = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(28, 0, 0, 0) };
                if (it.Due is DateTime d)
                {
                    var date = new CalendarDatePicker { SelectedDate = d.Date, Width = 140, FontSize = 12 };
                    var time = new TimePicker { SelectedTime = d.TimeOfDay, ClockIdentifier = "24HourClock", MinuteIncrement = 5, FontSize = 12 };
                    void Apply()
                    {
                        if (ed.Board?.Card(c.Id) is not Card card || date.SelectedDate is not DateTime sd) return;
                        var nd = sd.Date + (time.SelectedTime ?? TimeSpan.FromHours(9));
                        if (card.Items?[index].Due != nd) ed.SetTaskDue(card, index, nd, card.Items![index].Remind);
                    }
                    date.SelectedDateChanged += (_, _) => Apply();
                    time.SelectedTimeChanged += (_, _) => Apply();
                    due.Children.Add(date);
                    due.Children.Add(time);
                    var bell = new Avalonia.Controls.Primitives.ToggleButton { IsChecked = it.Remind, Content = new TextBlock { Text = "🔔", FontSize = 12 }, Padding = new Thickness(6, 3) };
                    ToolTip.SetTip(bell, "Erinnern, wenn die Aufgabe fällig ist (solange Pinnwerk offen ist)");
                    bell.Click += (_, _) => { if (ed.Board?.Card(c.Id) is Card card) ed.SetTaskDue(card, index, card.Items![index].Due, bell.IsChecked == true); };
                    due.Children.Add(bell);
                    var clear = new Button { Content = new TextBlock { Text = "✕", FontSize = 11 }, Padding = new Thickness(6, 3) };
                    ToolTip.SetTip(clear, "Fälligkeit entfernen");
                    clear.Click += (_, _) => { if (ed.Board?.Card(c.Id) is Card card) ed.SetTaskDue(card, index, null, false); };
                    due.Children.Add(clear);
                    var w = new WrapPanel { Margin = new Thickness(28, 0, 0, 0) };
                    box.Children.Add(due);
                    if (TaskList.Overdue(it, DateTime.Now))
                        box.Children.Add(new TextBlock { Text = "Überfällig", Foreground = new SolidColorBrush(Color.FromRgb(196, 43, 28)), FontSize = 12, Margin = new Thickness(28, 0, 0, 0) });
                }
                else
                {
                    var add = new Button { Content = "Fälligkeit …", FontSize = 12, Padding = new Thickness(8, 3), Margin = new Thickness(28, 0, 0, 0) };
                    add.Click += (_, _) => { if (ed.Board?.Card(c.Id) is Card card) ed.SetTaskDue(card, index, TaskList.DefaultDue(DateTime.Now), true); };
                    box.Children.Add(add);
                }
            }
            detailsBody.Children.Add(box);
        }
        detailsBody.Children.Add(Hint("Doppelklicken, um Aufgaben zu schreiben: eine pro Zeile. Erinnerungen erscheinen, solange Pinnwerk läuft."));
    }

    void LinkDetails(Card c)
    {
        detailsBody.Children.Add(Build.Caption("Link"));
        detailsBody.Children.Add(new TextBlock { Text = c.LinkUrl, TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.75 });
        var row = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        var open = new Button { Content = Labeled(Icons.Link, "Im Browser öffnen") };
        open.Click += (_, _) => OpenUrl(c.LinkUrl);
        var reload = new Button { Content = canvas.LoadingPreviews.Contains(c.Id) ? "Lädt …" : "Vorschau neu laden", IsEnabled = !canvas.LoadingPreviews.Contains(c.Id) };
        reload.Click += (_, _) => LoadPreview(c);
        row.Children.Add(open);
        row.Children.Add(reload);
        detailsBody.Children.Add(row);
    }

    void AudioDetails(Card c)
    {
        detailsBody.Children.Add(Build.Caption("Audio"));
        var spotify = c.LinkUrl.Length > 0 && SpotifyLink.Is(c.LinkUrl);
        detailsBody.Children.Add(new TextBlock
        {
            Text = spotify ? "Spielt in der Spotify-App (oder auf der Spotify-Webseite)." : store.Media.Exists(c.AudioFile) ? Path.GetFileName(c.AudioFile) : "Die Audiodatei fehlt im Medienordner.",
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.7,
        });
        var playing = canvas.Audio.Card == c.Id && canvas.Audio.Playing;
        var play = new Button { Content = Labeled(playing ? Icons.Pause : Icons.Play, playing ? "Anhalten" : "Abspielen"), Margin = new Thickness(0, 8, 0, 0) };
        play.Click += (_, _) => { Play(c); UpdateDetails(); };
        detailsBody.Children.Add(play);
    }

    static Control Labeled(string icon, string text)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        s.Children.Add(new Glyph(icon, 16) { VerticalAlignment = VerticalAlignment.Center });
        s.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return s;
    }

    // MARK: Tastenkürzel

    static readonly (string Keys, string What)[] Shortcuts =
    {
        ("Doppelklick", "Textkarte anlegen / bearbeiten / öffnen"),
        ("Strg+N / Strg+Umschalt+M", "Neue Textkarte / Notiz"),
        ("Strg+Umschalt+L", "Neue Aufgabenliste"),
        ("Strg+Umschalt+K", "Link hinzufügen"),
        ("Strg+Umschalt+N / B", "Neues Board / Unterboard hier"),
        ("Strg+Alt+N", "Schnell-Notiz (auch aus anderen Programmen)"),
        ("A / P / E / V", "Pfeil / Stift / Radierer / Auswählen"),
        ("1 – 4", "Fineliner, Marker, Leuchtstift, Radierer"),
        ("Tab / Enter", "Mindmap: Kind- / Geschwister-Karte"),
        ("Strg+C / X / V", "Kopieren / Ausschneiden / Einsetzen"),
        ("Strg+Umschalt+V", "Nur als Text einsetzen"),
        ("Strg+D", "Duplizieren (oder Alt beim Ziehen)"),
        ("Strg+G", "Rahmen um die Auswahl"),
        ("Strg+K", "Auswahl mit Pfeilen verbinden"),
        ("Strg+L", "Position fixieren / lösen"),
        ("Strg+E", "Nach „Unsortiert“ legen"),
        ("Strg+Alt+↑ / ↓", "Nach vorne / hinten (mit Umschalt: ganz)"),
        ("Entf", "In den Papierkorb"),
        ("Strg+Z / Strg+Y", "Rückgängig / Wiederholen"),
        ("Strg+A", "Alles auswählen"),
        ("Pfeiltasten", "Verschieben (mit Umschalt: 10er-Schritte)"),
        ("Strg+Mausrad", "Zoomen"),
        ("Leertaste + Ziehen", "Fläche verschieben"),
        ("Strg+0 / Strg+9", "100 % / Alles zeigen"),
        ("Strg+F", "Suchen"),
        ("Strg+I / Strg+Umschalt+U", "Details / Unsortiert"),
    };

    void AddShortcuts()
    {
        detailsBody.Children.Add(Build.Caption("Tastenkürzel"));
        // Schmaler Bereich: Kürzel über der Beschreibung statt in zwei Spalten.
        var list = new StackPanel { Spacing = 6 };
        foreach (var (keys, what) in Shortcuts)
        {
            var item = new StackPanel();
            item.Children.Add(new TextBlock { Text = keys, FontSize = 12, FontWeight = FontWeight.SemiBold, Opacity = 0.8, TextWrapping = TextWrapping.Wrap });
            item.Children.Add(new TextBlock { Text = what, FontSize = 12, Opacity = 0.65, TextWrapping = TextWrapping.Wrap });
            list.Children.Add(item);
        }
        detailsBody.Children.Add(list);
        detailsBody.Children.Add(Hint("Alle Kürzel auch mit F1."));
    }

    static Grid ShortcutGrid(double size, double opacity)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        for (int i = 0; i < Shortcuts.Length; i++)
        {
            g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var k = new TextBlock { Text = Shortcuts[i].Keys, FontSize = size, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 3, 12, 3), Opacity = opacity };
            var w = new TextBlock { Text = Shortcuts[i].What, FontSize = size, Opacity = opacity - 0.15, Margin = new Thickness(0, 3), TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(k, i); Grid.SetRow(w, i); Grid.SetColumn(w, 1);
            g.Children.Add(k); g.Children.Add(w);
        }
        return g;
    }

    async void ShowShortcuts()
    {
        var g = ShortcutGrid(13, 1);
        g.MinWidth = 460;
        await new ContentDialog { Title = "Tastenkürzel", Content = new ScrollViewer { Content = g, MaxHeight = 520 }, CloseButtonText = "Schließen" }.ShowAsync(this);
    }

    // MARK: Kontextmenüs

    ContextMenu BoardMenu(Guid id)
    {
        var m = new ContextMenu();
        Board? B() => ed.Data.Find(id);
        m.Items.Add(Build.Item("Umbenennen …", "F2", () => { if (B() is Board b) _ = Rename(b); }));
        m.Items.Add(Build.Item("Neues Unterboard …", null, () => NewBoard(id)));
        var colors = new MenuItem { Header = "Farbe", Icon = new Glyph(Icons.Palette, 16) };
        foreach (var (name, rgb) in Palette.BoardColors)
        {
            var item = Build.Item(Palette.BoardColorTitles.GetValueOrDefault(name, name), null, () => { if (B() is Board b) ed.SetBoardColor(b, name); });
            item.Icon = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = Tokens.Brush(rgb) };
            colors.Items.Add(item);
        }
        m.Items.Add(colors);
        var symbols = new MenuItem { Header = "Symbol" };
        symbols.Items.Add(Build.Item("Kein Symbol", null, () => { if (B() is Board b) ed.SetBoardSymbol(b, ""); }));
        foreach (var (name, title) in BoardSymbols.All)
            symbols.Items.Add(Build.Item(title, null, () => { if (B() is Board b) ed.SetBoardSymbol(b, name); }, icon: SymbolIcons.Of(name)));
        m.Items.Add(symbols);
        m.Items.Add(new Separator());
        m.Items.Add(Build.Item("Nach oben", null, () => { if (B() is Board b) ed.MoveBoard(b, -1); }));
        m.Items.Add(Build.Item("Nach unten", null, () => { if (B() is Board b) ed.MoveBoard(b, 1); }));
        m.Items.Add(Build.Item("Als Vorlage sichern …", null, () => { if (B() is Board b) _ = SaveAsTemplate(b); }, icon: Icons.Template));
        m.Items.Add(new Separator());
        m.Items.Add(Build.Item("In den Papierkorb …", null, () => { if (B() is Board b) _ = ConfirmDelete(b); }, icon: Icons.Trash));
        return m;
    }

    void ShowCanvasMenu(Card? card, Point world)
    {
        var m = new ContextMenu();
        if (card != null)
        {
            var sel = ed.SelectedCards.ToList();
            var many = sel.Count > 1;
            var one = many ? null : card;
            if (one != null)
            {
                switch (one.Kind)
                {
                    case CardKind.Board or CardKind.Shortcut:
                        m.Items.Add(Build.Item("Board öffnen", "Enter", () => Activate(one), icon: Icons.Board)); break;
                    case CardKind.Link:
                        m.Items.Add(Build.Item("Im Browser öffnen", "Enter", () => OpenUrl(one.LinkUrl), icon: Icons.Link));
                        m.Items.Add(Build.Item("Vorschau neu laden", null, () => LoadPreview(one)));
                        m.Items.Add(Build.Item("Titel bearbeiten", "F2", () => BeginEdit(one, false), icon: Icons.Text));
                        break;
                    case CardKind.Audio:
                        m.Items.Add(Build.Item(canvas.Audio.Card == one.Id && canvas.Audio.Playing ? "Anhalten" : "Abspielen", null, () => Play(one), icon: Icons.Play)); break;
                    case CardKind.Image:
                        m.Items.Add(Build.Item("Bild öffnen", null, () => Activate(one), icon: Icons.Image));
                        m.Items.Add(Build.Item("Beschriftung", "F2", () => BeginEdit(one, false), icon: Icons.Text));
                        break;
                    case CardKind.Swatch:
                        m.Items.Add(Build.Item("Farbe wählen …", null, () => _ = EditSwatch(one), icon: Icons.Palette)); break;
                    case CardKind.Sticker:
                        m.Items.Add(Build.Item("Anderer Sticker …", null, ShowStickerPicker, icon: Icons.Sticker)); break;
                    case CardKind.Arrow or CardKind.Stroke: break;
                    default:
                        m.Items.Add(Build.Item("Bearbeiten", "F2", () => BeginEdit(one, false), icon: Icons.Text)); break;
                }
                if (one.Kind is CardKind.Note or CardKind.Text or CardKind.Shape)
                    m.Items.Add(Build.Item("Kind-Karte (Mindmap)", "Tab", () => { if (ed.AddMindmapNode(one.Id, false) is Card n) BeginEdit(n, true); }, icon: Icons.Mindmap));
                if (one.Kind == CardKind.Board && ed.Data.Find(one.TargetBoardId) is Board tb)
                    m.Items.Add(Build.Item("Verknüpfung erstellen", null, () => ed.AddShortcut(tb.Id, one.X + one.W + 40 + one.W / 2, one.CY), icon: Icons.Shortcut));
                m.Items.Add(new Separator());
            }
            m.Items.Add(Build.Item("Kopieren", "Strg+C", () => _ = CopySelection(false), icon: Icons.Copy));
            m.Items.Add(Build.Item("Duplizieren", "Strg+D", ed.Duplicate));
            if (sel.Any(c => c.Kind is CardKind.Text or CardKind.Note or CardKind.Shape or CardKind.Frame or CardKind.Column or CardKind.Arrow or CardKind.Stroke))
            {
                var colors = new MenuItem { Header = "Farbe", Icon = new Glyph(Icons.Palette, 16) };
                colors.Items.Add(Build.Item("Keine", null, () => ed.SetColor("")));
                foreach (var nc in Palette.NoteColors)
                {
                    var item = Build.Item(nc.Title, null, () => ed.SetColor(nc.Name));
                    item.Icon = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = Tokens.Brush(nc.Fill), BorderBrush = Tokens.Brush(nc.Line), BorderThickness = new Thickness(1) };
                    colors.Items.Add(item);
                }
                m.Items.Add(colors);
            }
            if (many)
            {
                var arrange = new MenuItem { Header = "Anordnen", Icon = new Glyph(Icons.Arrange, 16) };
                foreach (var mode in Enum.GetValues<ArrangeMode>()) arrange.Items.Add(Build.Item(Pinnwerk.Core.Arrange.Title(mode), null, () => ed.Arrange(mode)));
                m.Items.Add(arrange);
                m.Items.Add(Build.Item("Mit Pfeilen verbinden", "Strg+K", () => { if (ed.ConnectSelection() == 0) ShowNotice("Diese Karten sind schon verbunden."); }, icon: Icons.Arrow));
            }
            if (sel.Any(c => !c.IsArrow))
                m.Items.Add(Build.Item("Rahmen drumherum", "Strg+G", () => ed.AddFrame(), icon: Icons.Frame));
            if (sel.Any(c => c.IsArrow))
                m.Items.Add(Build.Item("Pfeilrichtung umkehren", null, ed.ReverseArrows));
            var order = new MenuItem { Header = "Reihenfolge" };
            order.Items.Add(Build.Item("Ganz nach vorne", "Strg+Alt+Umschalt+↑", () => ed.Reorder(2)));
            order.Items.Add(Build.Item("Nach vorne", "Strg+Alt+↑", () => ed.Reorder(1)));
            order.Items.Add(Build.Item("Nach hinten", "Strg+Alt+↓", () => ed.Reorder(-1)));
            order.Items.Add(Build.Item("Ganz nach hinten", "Strg+Alt+Umschalt+↓", () => ed.Reorder(-2)));
            m.Items.Add(order);
            m.Items.Add(new Separator());
            var move = new MenuItem { Header = "In Board legen", Icon = new Glyph(Icons.Board, 16) };
            void AddTargets(MenuItem parent, Guid? parentId, int depth)
            {
                foreach (var b in ed.Data.Children(parentId))
                {
                    var target = b;
                    var item = Build.Item(new string(' ', depth * 3) + b.Name, null, () =>
                    {
                        var n = ed.MoveToBoard(target);
                        if (n > 0) ShowNotice($"{n} {(n == 1 ? "Karte" : "Karten")} nach „{target.Name}“ verschoben.");
                        else ShowNotice("Ein Board kann nicht in sich selbst oder seine Unterboards gelegt werden.");
                    }, b.Id != ed.Board?.Id);
                    parent.Items.Add(item);
                    AddTargets(parent, b.Id, depth + 1);
                }
            }
            AddTargets(move, null, 0);
            m.Items.Add(move);
            if (sel.Any(c => !c.IsArrow && c.Kind != CardKind.Board))
                m.Items.Add(Build.Item("In „Unsortiert“ legen", "Strg+E", () => ed.MoveToInbox(), icon: Icons.Inbox));
            var locked = sel.All(c => c.Locked);
            m.Items.Add(Build.Item(locked ? "Position lösen" : "Position fixieren", "Strg+L", ed.ToggleLock, icon: Icons.Pin));
            m.Items.Add(new Separator());
            m.Items.Add(Build.Item(many ? $"{sel.Count} Karten löschen" : "Löschen", "Entf", DeleteSelection, icon: Icons.Trash));
        }
        else
        {
            void At(CardKind kind) { if (ed.AddCard(kind, world.X, world.Y) is Card c && (Kinds.HasText(kind) || kind == CardKind.Kanban)) BeginEdit(c, true); }
            m.Items.Add(Build.Item("Textkarte hier", "Strg+N", () => At(CardKind.Text), icon: Icons.Text));
            m.Items.Add(Build.Item("Notiz hier", "Strg+Umschalt+M", () => At(CardKind.Note), icon: Icons.Note));
            m.Items.Add(Build.Item("Aufgabenliste hier", null, () => At(CardKind.Tasks), icon: Icons.Tasks));
            m.Items.Add(Build.Item("Link hier …", null, () => _ = AskLink(world.X, world.Y), icon: Icons.Link));
            m.Items.Add(Build.Item("Spalte hier", null, () => At(CardKind.Column), icon: Icons.Column));
            m.Items.Add(Build.Item("Einsetzen", "Strg+V", () => _ = PasteFromClipboard(false), icon: Icons.Copy));
            m.Items.Add(new Separator());
            m.Items.Add(Build.Item("Alles auswählen", "Strg+A", ed.SelectAll, ed.Board?.OnCanvas.Any() == true));
            m.Items.Add(Build.Item("Alles zeigen", "Strg+9", canvas.ShowAll, ed.Board?.OnCanvas.Any() == true, Icons.Fit));
        }
        m.Open(canvas);
    }
}
