using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace Pinnwerk.App;

/// Eigene Symbole, auf einem 24er-Raster gezeichnet (keine fremden Icons).
static class Icons
{
    public const string Text = "M4,4 H20 V8 H18 V6 H13 V18 H15.5 V20 H8.5 V18 H11 V6 H6 V8 H4 Z";
    public const string Note = "M5.5,4 H18.5 A1.5,1.5 0 0 1 20,5.5 V14.5 L14.5,20 H5.5 A1.5,1.5 0 0 1 4,18.5 V5.5 A1.5,1.5 0 0 1 5.5,4 Z M6,6 V18 H13 V13 H18 V6 Z";
    public const string Tasks = "M4,5 H9 V10 H4 Z M5.5,6.5 V8.5 H7.5 V6.5 Z M11,6.5 H20 V8.5 H11 Z M4,14 H9 V19 H4 Z M5.5,15.5 V17.5 H7.5 V15.5 Z M11,15.5 H20 V17.5 H11 Z";
    public const string Arrow = "M5.4,17.2 L15.6,7 H10 V5 H19 V14 H17 V8.4 L6.8,18.6 Z";
    public const string Pen = "M16.4,3.6 L20.4,7.6 L8,20 H4 V16 Z M6,16.8 V18 H7.2 L16.9,8.3 L15.7,7.1 Z";
    public const string Board = "M3,5 H21 V19 H3 Z M5,7 V17 H19 V7 Z M7,9 H11 V13 H7 Z M13,9 H17 V11 H13 Z";
    public const string Column = "M4,4 H10.5 V20 H4 Z M5.5,5.5 V18.5 H9 V5.5 Z M13.5,4 H20 V14 H13.5 Z M15,5.5 V12.5 H18.5 V5.5 Z";
    public const string Link = "M8,7.5 A4.5,4.5 0 1 0 8,16.5 H11 V14.5 H8 A2.5,2.5 0 1 1 8,9.5 H11 V7.5 Z M16,7.5 H13 V9.5 H16 A2.5,2.5 0 1 1 16,14.5 H13 V16.5 H16 A4.5,4.5 0 1 0 16,7.5 Z M8.5,11 H15.5 V13 H8.5 Z";
    public const string Image = "M3,5 H21 V19 H3 Z M5,7 V17 H19 V7 Z M6.5,15.5 L10,11 L13,14 L15,12 L17.5,15.5 Z M15,8.5 A1.5,1.5 0 1 0 15,11.5 A1.5,1.5 0 1 0 15,8.5 Z";
    public const string Audio = "M9,4.5 H20 V16 A3,3 0 1 1 18,13.2 V8.5 H11 V17.5 A3,3 0 1 1 9,14.7 Z";
    public const string Palette = "M12,3 A9,9 0 1 0 12,21 C13.4,21 14,20.2 14,19.2 C14,18.1 13,17.6 13,16.6 C13,15.6 13.8,15 14.8,15 H17 A4,4 0 0 0 21,11 C21,6.6 17,3 12,3 Z M7.5,9.5 A1.5,1.5 0 1 1 7.5,12.5 A1.5,1.5 0 1 1 7.5,9.5 Z M10.5,6 A1.5,1.5 0 1 1 10.5,9 A1.5,1.5 0 1 1 10.5,6 Z M15,6.5 A1.5,1.5 0 1 1 15,9.5 A1.5,1.5 0 1 1 15,6.5 Z";
    public const string Plus = "M11,5 H13 V11 H19 V13 H13 V19 H11 V13 H5 V11 H11 Z";
    public const string Minus = "M5,11 H19 V13 H5 Z";
    public const string Undo = "M9,4.5 L3.5,9.5 L9,14.5 V10.5 H14.5 A3.5,3.5 0 0 1 14.5,17.5 H11 V19.5 H14.5 A5.5,5.5 0 0 0 14.5,8.5 H9 Z";
    public const string Redo = "M15,4.5 L20.5,9.5 L15,14.5 V10.5 H9.5 A3.5,3.5 0 0 0 9.5,17.5 H13 V19.5 H9.5 A5.5,5.5 0 0 1 9.5,8.5 H15 Z";
    public const string Details = "M3,5 H21 V19 H3 Z M5,7 V17 H14 V7 Z M16,7 V17 H19 V7 Z";
    public const string More = "M5,10.5 A1.5,1.5 0 1 1 5,13.5 A1.5,1.5 0 1 1 5,10.5 Z M12,10.5 A1.5,1.5 0 1 1 12,13.5 A1.5,1.5 0 1 1 12,10.5 Z M19,10.5 A1.5,1.5 0 1 1 19,13.5 A1.5,1.5 0 1 1 19,10.5 Z";
    public const string Inbox = "M6,4 H18 L21,12 V20 H3 V12 Z M7.4,6 L5.3,11.5 H9.5 A2.5,2.5 0 0 0 14.5,11.5 H18.7 L16.6,6 Z M5,13.5 V18 H19 V13.5 H16 A4,4 0 0 1 8,13.5 Z";
    public const string Fit = "M4,4 H10 V6 H6 V10 H4 Z M14,4 H20 V10 H18 V6 H14 Z M4,14 H6 V18 H10 V20 H4 Z M18,14 H20 V20 H14 V18 H18 Z";
    public const string BoardTile = "M4,6.5 A2.5,2.5 0 0 1 6.5,4 H17.5 A2.5,2.5 0 0 1 20,6.5 V17.5 A2.5,2.5 0 0 1 17.5,20 H6.5 A2.5,2.5 0 0 1 4,17.5 Z M7,7 H11 V12.5 H7 Z M13,7 H17 V10 H13 Z";
    public const string Pin = "M9,3 H15 V5 H14 V10 L17,13 V15 H13 V21 H11 V15 H7 V13 L10,10 V5 H9 Z";
    public const string Search = "M10,3 A7,7 0 1 0 14.2,15.6 L19.3,20.7 L20.7,19.3 L15.6,14.2 A7,7 0 0 0 10,3 Z M10,5 A5,5 0 1 1 10,15 A5,5 0 1 1 10,5 Z";
    public const string Copy = "M8,3 H20 V16 H17 V14 H18 V5 H10 V6 H8 Z M4,8 H16 V21 H4 Z M6,10 V19 H14 V10 Z";
    public const string Trash = "M9,3 H15 V5 H20 V7 H4 V5 H9 Z M5.5,8.5 H18.5 L17.5,21 H6.5 Z M7.6,10.5 L8.3,19 H15.7 L16.4,10.5 Z";
    public const string Chevron = "M9,5.5 L15.5,12 L9,18.5 L7.6,17.1 L12.7,12 L7.6,6.9 Z";
    public const string Eraser = "M14.6,3.6 L20.4,9.4 L11.8,18 H20 V20 H8.2 L3.6,15.4 Z M6.4,15.4 L9,18 H9.6 L12.2,15.4 L8.6,11.8 Z";
    public const string Sticker = "M12,3 A9,9 0 1 0 12,21 A9,9 0 1 0 12,3 Z M12,5 A7,7 0 1 1 12,19 A7,7 0 1 1 12,5 Z M9,8.5 A1.25,1.25 0 1 0 9,11 A1.25,1.25 0 1 0 9,8.5 Z M15,8.5 A1.25,1.25 0 1 0 15,11 A1.25,1.25 0 1 0 15,8.5 Z M7.8,13.5 H16.2 A4.2,4.2 0 0 1 7.8,13.5 Z";
    public const string Shape = "M8,3 A5,5 0 1 1 8,13 A5,5 0 1 1 8,3 Z M8,5 A3,3 0 1 0 8,11 A3,3 0 1 0 8,5 Z M11,13 H21 V21 H11 Z M13,15 V19 H19 V15 Z";
    public const string Frame = "M3,3 H21 V21 H3 Z M5,9 V19 H19 V9 Z M6,5 V7 H12 V5 Z";
    public const string Table = "M3,4 H21 V20 H3 Z M5,6 V9 H11 V6 Z M13,6 V9 H19 V6 Z M5,11 V14 H11 V11 Z M13,11 V14 H19 V11 Z M5,16 V18 H11 V16 Z M13,16 V18 H19 V16 Z";
    public const string Timeline = "M2,11 H22 V13 H2 Z M6,8 A1,1 0 0 1 7,9 V15 A1,1 0 0 1 5,15 V9 A1,1 0 0 1 6,8 Z M12,6 A1,1 0 0 1 13,7 V17 A1,1 0 0 1 11,17 V7 A1,1 0 0 1 12,6 Z M18,8 A1,1 0 0 1 19,9 V15 A1,1 0 0 1 17,15 V9 A1,1 0 0 1 18,8 Z";
    public const string Kanban = "M3,4 H9 V20 H3 Z M4.5,6 V9 H7.5 V6 Z M4.5,10.5 V13.5 H7.5 V10.5 Z M10,4 H16 V14 H10 Z M11.5,6 V9 H14.5 V6 Z M17,4 H21 V11 H17 Z";
    public const string Mindmap = "M3,9 H9 V15 H3 Z M15,3 H21 V8 H15 Z M15,16 H21 V21 H15 Z M9,11.2 H11.5 V5 H15 V6.6 H13.1 V11.2 H13.1 V12.8 H13.1 V17.4 H15 V19 H11.5 V12.8 H9 Z";
    public const string Template = "M4,3 H14 L20,9 V21 H4 Z M6,5 V19 H18 V10 H13 V5 Z M8,12 H16 V13.5 H8 Z M8,15.5 H14 V17 H8 Z";
    public const string Play = "M8,5 L19,12 L8,19 Z";
    public const string Pause = "M7,5 H10.5 V19 H7 Z M13.5,5 H17 V19 H13.5 Z";
    public const string Check = "M9.5,15.6 L5.4,11.5 L4,12.9 L9.5,18.4 L20,7.9 L18.6,6.5 Z";
    public const string Warning = "M12,3 L22,20 H2 Z M11,9 V14.5 H13 V9 Z M11,16 V18 H13 V16 Z";
    public const string Arrange = "M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z";
    public const string Shortcut = "M5,5 H11 V7 H7 V17 H17 V13 H19 V19 H5 Z M13,4 H20 V11 H18 V7.4 L11.7,13.7 L10.3,12.3 L16.6,6 H13 Z";
    public const string Backup = "M12,3 A9,9 0 1 1 3.3,14.3 L5.2,13.7 A7,7 0 1 0 6.3,7.7 L8.5,9.9 H3 V4.4 L4.9,6.3 A9,9 0 0 1 12,3 Z M11,7 H13 V11.6 L16.2,13.5 L15.2,15.2 L11,12.7 Z";
    public const string Bolt = "M13.5,2 L5,13.5 H11 L10,22 L19,10 H13 Z";
    public const string Send = "M3,11 L21,3 L13,21 L11,13 Z M11.6,12.4 L12.9,16.9 L17.4,6.6 L7.1,11.1 Z";
    public const string Back = "M11,5 L4,12 L11,19 L12.4,17.6 L7.8,13 H20 V11 H7.8 L12.4,6.4 Z";
}

/// Die 16 Board-Symbole, eigene Zeichnungen auf dem 24er-Raster.
static class SymbolIcons
{
    public static readonly Dictionary<string, string> Paths = new()
    {
        ["star"] = "M12,2.5 L14.9,8.6 L21.5,9.3 L16.6,13.8 L18,20.4 L12,17 L6,20.4 L7.4,13.8 L2.5,9.3 L9.1,8.6 Z",
        ["heart"] = "M12,20.5 L4.3,12.8 A4.6,4.6 0 0 1 12,6.2 A4.6,4.6 0 0 1 19.7,12.8 Z",
        ["house"] = "M12,3 L21,11 H18.5 V20 H14 V14.5 H10 V20 H5.5 V11 H3 Z",
        ["book"] = "M3.5,4.5 C6.5,3.8 9.5,4.2 11,5.5 V20 C9.5,18.8 6.5,18.5 3.5,19.2 Z M20.5,4.5 C17.5,3.8 14.5,4.2 13,5.5 V20 C14.5,18.8 17.5,18.5 20.5,19.2 Z",
        ["plane"] = "M21,15.5 V13.5 L13.5,9 V4.5 A1.5,1.5 0 0 0 10.5,4.5 V9 L3,13.5 V15.5 L10.5,13.2 V18 L8.5,19.5 V21 L12,20 L15.5,21 V19.5 L13.5,18 V13.2 Z",
        ["leaf"] = "M20,4 C9,4 4,9 4,16 C4,17.5 4.4,19 5,20 L6.5,18.5 C9,13 13,10 17,8.5 C13,11 10,14 8.3,18.4 C9.4,18.8 10.6,19 12,19 C18,19 20,13 20,4 Z",
        ["camera"] = "M8.5,5 L7,7 H4 A1,1 0 0 0 3,8 V18 A1,1 0 0 0 4,19 H20 A1,1 0 0 0 21,18 V8 A1,1 0 0 0 20,7 H17 L15.5,5 Z M12,9 A4,4 0 1 1 12,17 A4,4 0 1 1 12,9 Z M12,11 A2,2 0 1 0 12,15 A2,2 0 1 0 12,11 Z",
        ["music"] = Icons.Audio,
        ["bulb"] = "M12,2.5 A6.5,6.5 0 0 0 8,14.2 V17 H16 V14.2 A6.5,6.5 0 0 0 12,2.5 Z M9,18.5 H15 V20 A1.5,1.5 0 0 1 13.5,21.5 H10.5 A1.5,1.5 0 0 1 9,20 Z",
        ["flag"] = "M5,3 H7 V4 H19 L16.5,8.5 L19,13 H7 V21 H5 Z",
        ["briefcase"] = "M9,4 H15 A1,1 0 0 1 16,5 V7 H20 A1,1 0 0 1 21,8 V19 A1,1 0 0 1 20,20 H4 A1,1 0 0 1 3,19 V8 A1,1 0 0 1 4,7 H8 V5 A1,1 0 0 1 9,4 Z M10,5.5 V7 H14 V5.5 Z",
        ["gift"] = "M3,8 H11 V12 H3 Z M13,8 H21 V12 H13 Z M4.5,13 H11 V21 H4.5 Z M13,13 H19.5 V21 H13 Z M12,7.5 C10,4 6.5,4 7,6.5 C7.3,7.5 9.5,7.5 12,7.5 Z M12,7.5 C14.5,7.5 16.7,7.5 17,6.5 C17.5,4 14,4 12,7.5 Z",
        ["cup"] = "M4,6 H17 V13 A5,5 0 0 1 12,18 H9 A5,5 0 0 1 4,13 Z M17,8 H18.5 A2.5,2.5 0 0 1 18.5,13 H17 V11.5 H18.5 A1,1 0 0 0 18.5,9.5 H17 Z M3,19.5 H18 V21 H3 Z",
        ["sun"] = "M12,7 A5,5 0 1 1 12,17 A5,5 0 1 1 12,7 Z M11,1.5 H13 V5 H11 Z M11,19 H13 V22.5 H11 Z M1.5,11 H5 V13 H1.5 Z M19,11 H22.5 V13 H19 Z M4.2,5.6 L5.6,4.2 L8,6.6 L6.6,8 Z M16,17.4 L17.4,16 L19.8,18.4 L18.4,19.8 Z M16,6.6 L18.4,4.2 L19.8,5.6 L17.4,8 Z M4.2,18.4 L6.6,16 L8,17.4 L5.6,19.8 Z",
        ["moon"] = "M15,3 A9,9 0 1 0 21,15.5 A7,7 0 0 1 15,3 Z",
        ["bolt"] = Icons.Bolt,
    };

    public static string Of(string symbol) => Paths.TryGetValue(symbol, out var p) ? p : Icons.BoardTile;
}

/// Schriftarten pro Karte (mit Ersatz, falls eine Schrift fehlt).
static class CardFontFaces
{
    public static FontFamily Family(string font) => font switch
    {
        "hand" => new FontFamily("Segoe Print, Ink Free, Bradley Hand, Comic Sans MS"),
        "serif" => new FontFamily("Georgia, Cambria, Times New Roman, serif"),
        "mono" => new FontFamily("Cascadia Mono, Consolas, Menlo, monospace"),
        _ => FontFamily.Default,
    };
}

/// Zeichnet ein Symbol in der Textfarbe seiner Umgebung (wird bei deaktivierten Knöpfen grau).
sealed class Glyph : Control
{
    public static readonly StyledProperty<IBrush?> TintProperty = AvaloniaProperty.Register<Glyph, IBrush?>(nameof(Tint));
    public IBrush? Tint { get => GetValue(TintProperty); set => SetValue(TintProperty, value); }
    readonly Geometry geometry;

    static Glyph() => AffectsRender<Glyph>(TextElement.ForegroundProperty, TintProperty);

    public Glyph(string data, double size = 16, IBrush? tint = null)
    {
        geometry = Geometry.Parse(data);
        Width = Height = size;
        Tint = tint;
        IsHitTestVisible = false;
    }

    public override void Render(DrawingContext ctx)
    {
        var s = Bounds.Width / 24;
        using (ctx.PushTransform(Matrix.CreateScale(s, s)))
            ctx.DrawGeometry(Tint ?? GetValue(TextElement.ForegroundProperty), null, geometry);
    }
}

/// Farben der Fläche, passend zum Entwurf (Windows 11, hell und dunkel).
static class Tokens
{
    public static bool IsDark(this StyledElement e) => e.ActualThemeVariant == ThemeVariant.Dark;

    public static Color Rgb(uint rgb, byte a = 255) => Color.FromArgb(a, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    public static SolidColorBrush Brush(uint rgb, byte a = 255) => new(Rgb(rgb, a));

    public static Color Canvas(bool dark) => dark ? Rgb(0x1E1F22) : Rgb(0xF5F4F0);
    public static Color Dot(bool dark) => dark ? Rgb(0x3A3B40) : Rgb(0xCFCCC3);
    public static Color Card(bool dark) => dark ? Rgb(0x2D2D2D) : Colors.White;
    public static Color CardLine(bool dark) => dark ? Rgb(0xFFFFFF, 18) : Rgb(0x000000, 20);
    public static Color Ink(bool dark) => dark ? Colors.White : Rgb(0x000000, 229);
    public static Color Ink2(bool dark) => dark ? Rgb(0xFFFFFF, 200) : Rgb(0x000000, 155);
    public static Color Ink3(bool dark) => dark ? Rgb(0xFFFFFF, 139) : Rgb(0x000000, 115);
    public static Color Accent(bool dark) => dark ? Rgb(0x60CDFF) : Rgb(0x005FB8);
    public static Color Flyout(bool dark) => dark ? Rgb(0x2C2C2C) : Rgb(0xF9F9F9);
    public static Color Stroke(bool dark) => dark ? Rgb(0xFFFFFF, 26) : Rgb(0x000000, 26);

    /// Akzentfarbe aus dem System (Windows) oder dem Entwurf.
    public static Color AccentOf(StyledElement e)
    {
        if (e is IResourceHost host && host.TryFindResource(e.IsDark() ? "SystemAccentColorLight2" : "SystemAccentColorDark1", e.ActualThemeVariant, out var v) && v is Color c)
            return c;
        return Accent(e.IsDark());
    }
}

/// Kleine Bausteine, damit der Fensteraufbau lesbar bleibt.
static class Build
{
    public static Button IconButton(string icon, string tip, Action click, string? label = null)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        content.Children.Add(new Glyph(icon, 16) { VerticalAlignment = VerticalAlignment.Center });
        if (label != null) content.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        var b = new Button
        {
            Content = content,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = label == null ? new Thickness(8) : new Thickness(10, 7, 12, 7),
            VerticalAlignment = VerticalAlignment.Center,
        };
        // Deaktivierte Knöpfe nur grau beschriften, ohne Kasten dahinter.
        b.Resources["ButtonBackgroundDisabled"] = Brushes.Transparent;
        b.Resources["ButtonBorderBrushDisabled"] = Brushes.Transparent;
        ToolTip.SetTip(b, tip);
        ToolTip.SetShowOnDisabled(b, true);
        b.Click += (_, _) => click();
        return b;
    }

    /// Menüeintrag mit deutschem Tastenkürzel rechts (Avalonia schreibt sonst „Ctrl“ statt „Strg“).
    public static MenuItem Item(string text, string? keys, Action click, bool enabled = true, string? icon = null)
    {
        var header = new DockPanel { LastChildFill = true, MinWidth = 200 };
        if (keys != null)
        {
            var k = new TextBlock { Text = keys, Opacity = 0.62, Margin = new Thickness(28, 0, 0, 0) };
            DockPanel.SetDock(k, Dock.Right);
            header.Children.Add(k);
        }
        header.Children.Add(new TextBlock { Text = text });
        var m = new MenuItem { Header = header, IsEnabled = enabled };
        if (icon != null) m.Icon = new Glyph(icon, 16);
        m.Click += (_, _) => click();
        return m;
    }

    public static TextBlock Caption(string text) => new()
    {
        Text = text,
        FontSize = 12,
        FontWeight = FontWeight.SemiBold,
        Opacity = 0.7,
        Margin = new Thickness(0, 16, 0, 8),
    };
}
