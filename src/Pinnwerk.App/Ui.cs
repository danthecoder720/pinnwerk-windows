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
    public const string Back = "M11,5 L4,12 L11,19 L12.4,17.6 L7.8,13 H20 V11 H7.8 L12.4,6.4 Z";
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
