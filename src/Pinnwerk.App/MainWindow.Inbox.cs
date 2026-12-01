using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Pinnwerk.Core;

namespace Pinnwerk.App;

/// „Unsortiert“: Karten eines Boards, die noch keinen Platz auf der Fläche haben
/// (Schnell-Notizen, „Senden an“, „In Unsortiert legen“). Herausziehen legt sie auf die Fläche.
sealed partial class MainWindow
{
    readonly Border inboxPanel = new();
    readonly StackPanel inboxList = new() { Spacing = 8, Margin = new Thickness(12, 0, 12, 16) };
    readonly TextBlock inboxTitle = new() { FontSize = 16, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    string inboxSignature = "";

    void BuildInboxPanel()
    {
        inboxPanel.Width = 280;
        inboxPanel.BorderThickness = new Thickness(1, 0, 0, 0);
        inboxPanel[!Border.BorderBrushProperty] = new DynamicResourceExtension("DividerStrokeColorDefaultBrush");
        inboxPanel[!Border.BackgroundProperty] = new DynamicResourceExtension("LayerFillColorDefaultBrush");
        var dock = new DockPanel();
        var head = new DockPanel { Margin = new Thickness(16, 12, 8, 4) };
        var close = Build.IconButton(Icons.Plus, "Unsortiert schließen (Strg+Umschalt+U)", () => inboxButton.IsChecked = false);
        close.Content = new TextBlock { Text = "✕", FontSize = 12 };
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(inboxTitle);
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head);
        var sub = new TextBlock
        {
            Text = "Zieh eine Karte auf die Fläche, um ihr einen Platz zu geben.", TextWrapping = TextWrapping.Wrap,
            FontSize = 12, Opacity = 0.65, Margin = new Thickness(16, 0, 16, 10),
        };
        DockPanel.SetDock(sub, Dock.Top);
        dock.Children.Add(sub);
        dock.Children.Add(new ScrollViewer { Content = inboxList, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        inboxPanel.Child = dock;
        inboxPanel.IsVisible = false;
    }

    void UpdateInbox()
    {
        var items = ed.Board?.Inbox.ToList() ?? new();
        inboxCount.Text = items.Count.ToString();
        if (!inboxPanel.IsVisible) { inboxSignature = ""; return; }
        var sig = $"{ed.Board?.Id}|{this.IsDark()}|" + string.Join(",", items.Select(c => $"{c.Id}:{c.Text.GetHashCode()}:{c.Kind}:{c.LinkTitle}"));
        if (sig == inboxSignature) return;
        inboxSignature = sig;
        inboxTitle.Text = items.Count > 0 ? $"Unsortiert ({items.Count})" : "Unsortiert";
        inboxList.Children.Clear();
        if (items.Count == 0)
        {
            inboxList.Children.Add(new TextBlock
            {
                Text = "Nichts zu sortieren. Schnell-Notizen (Strg+Alt+N) und Dateien aus „Senden an“ landen hier.",
                TextWrapping = TextWrapping.Wrap, Opacity = 0.6, Margin = new Thickness(4, 12),
            });
            return;
        }
        foreach (var c in items) inboxList.Children.Add(InboxItem(c));
    }

    Control InboxItem(Card c)
    {
        var dark = this.IsDark();
        var (fill, line, ink) = BoardCanvas.ColorsOf(c, dark);
        var title = c.Kind switch
        {
            CardKind.Link => LinkAddress.DisplayTitle(c),
            CardKind.Tasks => TaskList.Text(c.Items ?? new()),
            CardKind.Image => c.Text.Length > 0 ? c.Text : "Bild",
            CardKind.Audio => c.Text.Length > 0 ? c.Text : "Audio",
            _ => c.Text.Length > 0 ? c.Text : Kinds.Title(c.Kind),
        };
        var body = new StackPanel { Spacing = 4 };
        body.Children.Add(new TextBlock { Text = Kinds.Title(c.Kind), FontSize = 11, Opacity = 0.6, Foreground = new SolidColorBrush(ink) });
        body.Children.Add(new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, MaxLines = 4, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = new SolidColorBrush(ink) });
        if (c.Kind == CardKind.Image && store.Media.Exists(c.ImageFile))
        {
            try
            {
                using var s = File.OpenRead(store.Media.PathOf(c.ImageFile));
                body.Children.Insert(1, new Image { Source = Avalonia.Media.Imaging.Bitmap.DecodeToWidth(s, 240), MaxHeight = 120, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left });
            }
            catch (Exception) { }
        }
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 4, 0, 0) };
        var place = new Button { Content = "Auf die Fläche legen", FontSize = 12, Padding = new Thickness(8, 3) };
        place.Click += (_, _) =>
        {
            var at = canvas.ScreenCenter;
            if (ed.Board?.Card(c.Id) is Card card) { ed.PlaceFromInbox(card, at.X, at.Y); canvas.Focus(); }
        };
        var del = Build.IconButton(Icons.Trash, "In den Papierkorb", () =>
        {
            if (ed.Board?.Card(c.Id) is not Card card) return;
            ed.Select(new[] { card.Id });
            DeleteSelection();
        });
        del.Padding = new Thickness(6, 3);
        actions.Children.Add(place);
        actions.Children.Add(del);
        body.Children.Add(actions);

        var border = new Border
        {
            Child = body, Padding = new Thickness(12, 10), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(fill), BorderBrush = new SolidColorBrush(line), Cursor = new Cursor(StandardCursorType.Hand),
        };
        ToolTip.SetTip(border, "Auf die Fläche ziehen");
        Point? down = null;
        border.PointerPressed += (_, e) => { if (e.GetCurrentPoint(border).Properties.IsLeftButtonPressed && e.Source is not Button) down = e.GetPosition(border); };
        border.PointerReleased += (_, _) => down = null;
        border.PointerMoved += async (_, e) =>
        {
            if (down is not Point d) return;
            var p = e.GetPosition(border);
            if (Math.Abs(p.X - d.X) + Math.Abs(p.Y - d.Y) < 6) return;
            down = null;
#pragma warning disable CS0618
            var data = new DataObject();
            data.Set(BoardCanvas.InboxFormat, c.Id.ToString());
            await DragDrop.DoDragDrop(e, data, DragDropEffects.Move);
#pragma warning restore CS0618
        };
        return border;
    }
}
