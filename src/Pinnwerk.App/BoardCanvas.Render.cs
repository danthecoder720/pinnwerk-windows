using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Pinnwerk.Core;

namespace Pinnwerk.App;

sealed partial class BoardCanvas
{
    static readonly BoxShadows ShadowLight = new(new BoxShadow { OffsetY = 1, Blur = 2, Color = Color.FromArgb(16, 0, 0, 0) },
        new[] { new BoxShadow { OffsetY = 2, Blur = 6, Color = Color.FromArgb(13, 0, 0, 0) } });
    static readonly BoxShadows ShadowDark = new(new BoxShadow { OffsetY = 1, Blur = 2, Color = Color.FromArgb(77, 0, 0, 0) },
        new[] { new BoxShadow { OffsetY = 2, Blur = 6, Color = Color.FromArgb(64, 0, 0, 0) } });
    static readonly Dictionary<string, Geometry> GeometryCache = new();
    static Geometry Geo(string data) => GeometryCache.TryGetValue(data, out var g) ? g : GeometryCache[data] = Geometry.Parse(data);

    bool dark;
    Color accent;

    public static (Color Fill, Color Line, Color Ink) ColorsOf(Card c, bool dark)
    {
        var colored = c.Kind is CardKind.Note or CardKind.Shape or CardKind.Frame || (c.Kind is CardKind.Column && c.Color.Length > 0);
        var nc = colored ? Palette.Note(c.Color) ?? (c.Kind == CardKind.Note ? Palette.NoteColors[0] : null) : null;
        if (nc is null) return (Tokens.Card(dark), Tokens.CardLine(dark), Tokens.Ink(dark));
        return dark
            ? (Tokens.Rgb(nc.DarkFill), Tokens.Rgb(nc.DarkLine), Tokens.Rgb(nc.DarkInk))
            : (Tokens.Rgb(nc.Fill), Tokens.Rgb(nc.Line), Tokens.Rgb(nc.Ink));
    }

    /// Kräftige Farbe für Pfeile, Striche und Rahmenränder; ohne Farbe Schwarz bzw. Weiß.
    Color Strong(string color, double alpha = 1)
    {
        var nc = Palette.Note(color);
        var c = nc is null ? (dark ? Color.FromRgb(235, 235, 235) : Color.FromRgb(40, 40, 40)) : Tokens.Rgb(nc.Strong);
        return Color.FromArgb((byte)(alpha * 255), c.R, c.G, c.B);
    }

    public override void Render(DrawingContext ctx)
    {
        dark = this.IsDark();
        accent = Tokens.AccentOf(this);
        var b = B;
        DrawBackground(ctx, b);
        if (b is null) return;

        var view = new Rect(b.ViewX, b.ViewY, Bounds.Width / b.Zoom, Bounds.Height / b.Zoom);
        using (ctx.PushTransform(Matrix.CreateTranslation(-b.ViewX, -b.ViewY) * Matrix.CreateScale(b.Zoom, b.Zoom)))
        {
            foreach (var c in b.OnCanvas.OrderBy(c => c.Z).ThenBy(c => c.IsArrow ? 1 : 0))
            {
                if (c.IsArrow) { DrawArrow(ctx, c); continue; }
                if (c.Intersects(view.X - 40, view.Y - 40, view.Width + 80, view.Height + 80)) DrawCard(ctx, c);
            }
            if (mode == Mode.Draw && drawing.Count > 0)
            {
                var pen = Pens.Of(PenName);
                DrawPolyline(ctx, drawing, new Pen(new SolidColorBrush(Strong(PenColor, pen.Opacity)), pen.Width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round));
            }
            if (mode == Mode.ArrowDrag && arrowFrom != null)
            {
                var to = arrowTarget is null ? (pointerWorld.X, pointerWorld.Y) : (arrowTarget.CX, arrowTarget.CY);
                var ends = arrowTarget is null ? ArrowGeometry.Endpoints(R.Of(arrowFrom), new R(to.Item1, to.Item2, 0, 0)) : ArrowGeometry.Endpoints(R.Of(arrowFrom), R.Of(arrowTarget));
                if (ends is { } e) DrawArrowLine(ctx, e.A, e.B, new SolidColorBrush(accent), 2);
            }
        }

        // Auswahl und Hilfen in Bildschirmpunkten, damit die Linie bei jedem Zoom gleich dick bleibt.
        var accentPen = new Pen(new SolidColorBrush(accent), 2);
        var selected = ed.SelectedCards.Where(c => !c.InInbox).ToList();
        foreach (var c in selected)
        {
            if (c.IsArrow)
            {
                if (ed.ArrowEnds(c) is { } e)
                    ctx.DrawLine(new Pen(new SolidColorBrush(accent, 0.45), 7, lineCap: PenLineCap.Round), ScreenPoint(e.A.X, e.A.Y), ScreenPoint(e.B.X, e.B.Y));
                continue;
            }
            var pen = c.Kind == CardKind.Stroke ? new Pen(new SolidColorBrush(accent), 1.5, new DashStyle(new double[] { 3, 3 }, 0)) : accentPen;
            ctx.DrawRectangle(null, pen, new RoundedRect(ScreenRect(c).Inflate(3), 9 * Math.Min(b.Zoom, 1) + 2));
        }
        if (selected.Count == 1 && !selected[0].Locked && EditingId != selected[0].Id && !selected[0].IsArrow && selected[0].Kind != CardKind.Stroke && selected[0].ColumnId is null && tool == Tool.Select)
        {
            var r = ScreenRect(selected[0]);
            ctx.DrawRectangle(new SolidColorBrush(Tokens.Card(dark)), accentPen, new RoundedRect(new Rect(r.Right - 3, r.Bottom - 3, 10, 10), 2));
        }
        if (arrowTarget != null) ctx.DrawRectangle(null, new Pen(new SolidColorBrush(accent), 3), new RoundedRect(ScreenRect(arrowTarget).Inflate(4), 10));

        if (dropColumn != null)
        {
            var members = ed.Members(dropColumn).Where(m => !ed.Selection.Contains(m.Id)).ToList();
            var y = ColumnLayout.InsertionY(dropColumn, members, dropIndex);
            ctx.DrawRectangle(null, new Pen(new SolidColorBrush(accent), 2), new RoundedRect(ScreenRect(dropColumn).Inflate(2), 10));
            ctx.DrawLine(new Pen(new SolidColorBrush(accent), 3, lineCap: PenLineCap.Round), ScreenPoint(dropColumn.X + 8, y), ScreenPoint(dropColumn.X + dropColumn.W - 8, y));
        }
        if (guides != null)
        {
            var gp = new Pen(new SolidColorBrush(Color.FromRgb(230, 70, 120)), 1);
            foreach (var x in guides.VerticalGuides) { var sx = (x - b.ViewX) * b.Zoom; ctx.DrawLine(gp, new Point(sx, 0), new Point(sx, Bounds.Height)); }
            foreach (var y in guides.HorizontalGuides) { var sy = (y - b.ViewY) * b.Zoom; ctx.DrawLine(gp, new Point(0, sy), new Point(Bounds.Width, sy)); }
        }
        if (mode == Mode.KanbanDrag && kanbanCard != null)
        {
            var kb = KanbanBoard.Parse(kanbanCard.Text);
            if (KanbanLayout.DropAt(kanbanCard, kb, pointerWorld.X, pointerWorld.Y) is { } to)
            {
                var lane = KanbanLayout.Lane(kanbanCard, kb.Lanes.Count, to.Lane);
                var y = lane.Y + KanbanLayout.Header + to.Index * (KanbanLayout.Item + KanbanLayout.ItemGap) - KanbanLayout.ItemGap / 2 + 2;
                ctx.DrawLine(new Pen(new SolidColorBrush(accent), 3, lineCap: PenLineCap.Round), ScreenPoint(lane.X + 6, y), ScreenPoint(lane.Right - 6, y));
            }
            var label = kb.Lanes.ElementAtOrDefault(kanbanFrom.Lane)?.Items.ElementAtOrDefault(kanbanFrom.Index) ?? "";
            var sp = ScreenPoint(pointerWorld.X, pointerWorld.Y);
            var box = new Rect(sp.X - 70, sp.Y - 16, 140, 32);
            ctx.DrawRectangle(new SolidColorBrush(Tokens.Card(dark), 0.95), new Pen(new SolidColorBrush(accent), 1.5), new RoundedRect(box, 6), dark ? ShadowDark : ShadowLight);
            Text(ctx, label, new R(box.X + 10, box.Y + 7, box.Width - 20, 20), 12, new SolidColorBrush(Tokens.Ink(dark)), lines: 1);
        }
        if (mode == Mode.Band && band.Width + band.Height > 0)
            ctx.DrawRectangle(new SolidColorBrush(accent, 0.10), new Pen(new SolidColorBrush(accent, 0.8), 1), band);
    }

    // MARK: Hintergrund

    void DrawBackground(DrawingContext ctx, Board? b)
    {
        var bg = Tokens.Canvas(dark);
        if (b != null && SwatchColor.Parse(b.BackgroundColor) is SwatchColor sc)
        {
            var c = Tokens.Rgb(sc.Rgb);
            // Im Dunkelmodus gedämpft: zur dunklen Fläche hin gemischt.
            bg = dark ? Mix(c, bg, 0.22) : c;
        }
        ctx.FillRectangle(new SolidColorBrush(bg), new Rect(Bounds.Size));
        if (b is null) return;
        if (b.BackgroundImage.Length > 0 && images.Get(b.BackgroundImage) is Bitmap img)
        {
            var s = Math.Max(Bounds.Width / img.Size.Width, Bounds.Height / img.Size.Height);
            var size = new Size(img.Size.Width * s, img.Size.Height * s);
            using (ctx.PushOpacity(dark ? 0.55 : 1))
                ctx.DrawImage(img, new Rect((Bounds.Width - size.Width) / 2, (Bounds.Height - size.Height) / 2, size.Width, size.Height));
        }
        var pattern = BoardPatterns.Of(b);
        if (pattern == "plain") return;
        double step = 24;
        while (step * b.Zoom < 14) step *= 2;
        var sStep = step * b.Zoom;
        var dot = Tokens.Dot(dark);
        var x0 = (Math.Ceiling(b.ViewX / step) * step - b.ViewX) * b.Zoom;
        var y0 = (Math.Ceiling(b.ViewY / step) * step - b.ViewY) * b.Zoom;
        if (pattern == "dots")
        {
            var r = Math.Clamp(1.6 * b.Zoom, 1.1, 2.2);
            var brush = new SolidColorBrush(dot);
            for (var x = x0; x < Bounds.Width; x += sStep)
                for (var y = y0; y < Bounds.Height; y += sStep)
                    ctx.DrawRectangle(brush, null, new RoundedRect(new Rect(x - r / 2, y - r / 2, r, r), r / 2));
            return;
        }
        var pen = new Pen(new SolidColorBrush(dot, 0.7), 1);
        for (var y = y0; y < Bounds.Height; y += sStep) ctx.DrawLine(pen, new Point(0, Math.Round(y) + 0.5), new Point(Bounds.Width, Math.Round(y) + 0.5));
        if (pattern == "grid")
            for (var x = x0; x < Bounds.Width; x += sStep) ctx.DrawLine(pen, new Point(Math.Round(x) + 0.5, 0), new Point(Math.Round(x) + 0.5, Bounds.Height));
    }

    static Color Mix(Color a, Color b, double t) =>
        Color.FromRgb((byte)(a.R * t + b.R * (1 - t)), (byte)(a.G * t + b.G * (1 - t)), (byte)(a.B * t + b.B * (1 - t)));

    // MARK: Text

    FormattedText Format(string text, double size, IBrush brush, double width, string font = "", FontWeight weight = FontWeight.Normal, double maxHeight = 0, TextAlignment align = TextAlignment.Left, bool strike = false)
    {
        var face = new Typeface(CardFontFaces.Family(font), FontStyle.Normal, weight);
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, brush)
        {
            MaxTextWidth = Math.Max(1, width),
            Trimming = TextTrimming.CharacterEllipsis,
            LineHeight = Math.Round(size * 1.38),
            TextAlignment = align,
        };
        if (maxHeight > 0) ft.MaxTextHeight = Math.Max(size * 1.4, maxHeight);
        if (strike) ft.SetTextDecorations(TextDecorations.Strikethrough);
        return ft;
    }

    void Text(DrawingContext ctx, string text, R r, double size, IBrush brush, int lines = 0, string font = "", FontWeight weight = FontWeight.Normal, TextAlignment align = TextAlignment.Left, bool strike = false, bool center = false)
    {
        if (string.IsNullOrEmpty(text) || r.W <= 2 || r.H <= 2) return;
        var maxH = lines > 0 ? Math.Min(r.H, lines * Math.Round(size * 1.38) + 1) : r.H;
        var ft = Format(text, size, brush, r.W, font, weight, maxH, align, strike);
        var y = center ? r.Y + Math.Max(0, (r.H - ft.Height) / 2) : r.Y;
        ctx.DrawText(ft, new Point(r.X, y));
    }

    void Icon(DrawingContext ctx, string path, double x, double y, double size, IBrush brush)
    {
        using (ctx.PushTransform(Matrix.CreateScale(size / 24, size / 24) * Matrix.CreateTranslation(x, y)))
            ctx.DrawGeometry(brush, null, Geo(path));
    }

    // MARK: Karten

    void Plate(DrawingContext ctx, Card c, Color fill, Color line, double radius = 8, bool shadow = true) =>
        ctx.DrawRectangle(new SolidColorBrush(fill), new Pen(new SolidColorBrush(line), 1), new RoundedRect(new Rect(c.X, c.Y, c.W, c.H), radius),
            shadow ? (dark ? ShadowDark : ShadowLight) : default);

    void DrawCard(DrawingContext ctx, Card c)
    {
        var (fill, line, ink) = ColorsOf(c, dark);
        var inkBrush = new SolidColorBrush(ink);
        var ink2 = new SolidColorBrush(ink, 0.62);
        var editing = EditingId == c.Id;
        switch (c.Kind)
        {
            case CardKind.Stroke: DrawStroke(ctx, c); return;
            case CardKind.Frame: DrawFrame(ctx, c, editing); return;
            case CardKind.Sticker:
                Text(ctx, c.Text, new R(c.X, c.Y, c.W, c.H), Math.Max(12, Math.Min(c.W, c.H) * 0.72), inkBrush, align: TextAlignment.Center, center: true, lines: 1);
                break;
            case CardKind.Shape: DrawShape(ctx, c, fill, ink, editing); break;
            case CardKind.Column: DrawColumn(ctx, c, editing); break;
            case CardKind.Image: DrawImage(ctx, c, fill, line); break;
            case CardKind.Link: DrawLink(ctx, c, fill, line, inkBrush, ink2, editing); break;
            case CardKind.Board: case CardKind.Shortcut: DrawBoardCard(ctx, c, fill, line, inkBrush, ink2); break;
            case CardKind.Audio: DrawAudio(ctx, c, fill, line, inkBrush, ink2); break;
            case CardKind.Tasks: Plate(ctx, c, fill, line); if (!editing) DrawTasks(ctx, c, inkBrush, ink2); break;
            case CardKind.Swatch: DrawSwatch(ctx, c, fill, line, inkBrush, ink2); break;
            case CardKind.Table: Plate(ctx, c, fill, line); if (!editing) DrawTable(ctx, c, inkBrush, ink2, line); break;
            case CardKind.Timeline: Plate(ctx, c, fill, line); if (!editing) DrawTimeline(ctx, c, inkBrush, ink2); break;
            case CardKind.Kanban: Plate(ctx, c, fill, line); if (!editing) DrawKanban(ctx, c, inkBrush, ink2); break;
            default:
            {
                Plate(ctx, c, fill, line, c.Kind == CardKind.Note ? 6 : 8);
                if (editing) break;
                var empty = string.IsNullOrWhiteSpace(c.Text);
                var text = empty ? "Doppelklicken zum Schreiben" : c.Text;
                var ft = Format(text, 13, new SolidColorBrush(ink, empty ? 0.4 : 1), c.W - 24 - (c.Locked ? 10 : 0), c.Font, maxHeight: c.H - 20);
                var nl = text.IndexOf('\n');
                if (!empty && nl > 0) ft.SetFontWeight(FontWeight.SemiBold, 0, nl);
                ctx.DrawText(ft, new Point(c.X + 12, c.Y + 10));
                break;
            }
        }
        if (c.Locked && c.Kind != CardKind.Sticker)
            Icon(ctx, Icons.Pin, c.X + c.W - 17, c.Y + 5, 13, new SolidColorBrush(ink, 0.55));
    }

    void DrawFrame(DrawingContext ctx, Card c, bool editing)
    {
        var nc = Palette.Note(c.Color) ?? Palette.NoteColors[2];
        var fill = dark ? Mix(Tokens.Rgb(nc.DarkFill), Tokens.Canvas(dark), 0.55) : Mix(Tokens.Rgb(nc.Fill), Colors.White, 0.7);
        var rect = new RoundedRect(new Rect(c.X, c.Y, c.W, c.H), 12);
        ctx.DrawRectangle(new SolidColorBrush(fill), new Pen(new SolidColorBrush(Strong(c.Color, 0.55)), 1.5), rect);
        if (!editing)
            Text(ctx, c.Text.Length > 0 ? c.Text : "Rahmen", new R(c.X + 14, c.Y + 9, c.W - 28, 22), 14, new SolidColorBrush(Tokens.Rgb(dark ? nc.DarkInk : nc.Ink)), lines: 1, weight: FontWeight.SemiBold);
        if (c.Locked) Icon(ctx, Icons.Pin, c.X + c.W - 20, c.Y + 9, 14, new SolidColorBrush(Strong(c.Color, 0.7)));
    }

    void DrawStroke(DrawingContext ctx, Card c)
    {
        var pen = Pens.Of(c.Pen);
        var w = c.StrokeWidth > 0 ? c.StrokeWidth : pen.Width;
        DrawPolyline(ctx, Pens.WorldPoints(c).ToList(), new Pen(new SolidColorBrush(Strong(c.Color, pen.Opacity)), w, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round));
    }

    /// Weiche Linie: Quadratische Kurven durch die Mitten der Punkte.
    static void DrawPolyline(DrawingContext ctx, IReadOnlyList<(double X, double Y)> pts, Pen pen)
    {
        if (pts.Count == 0) return;
        if (pts.Count == 1) { ctx.DrawEllipse(pen.Brush, null, new Point(pts[0].X, pts[0].Y), pen.Thickness / 2, pen.Thickness / 2); return; }
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(new Point(pts[0].X, pts[0].Y), false);
            for (int i = 1; i < pts.Count - 1; i++)
            {
                var mid = new Point((pts[i].X + pts[i + 1].X) / 2, (pts[i].Y + pts[i + 1].Y) / 2);
                s.QuadraticBezierTo(new Point(pts[i].X, pts[i].Y), mid);
            }
            s.LineTo(new Point(pts[^1].X, pts[^1].Y));
            s.EndFigure(false);
        }
        ctx.DrawGeometry(null, pen, g);
    }

    void DrawArrow(DrawingContext ctx, Card a)
    {
        if (ed.ArrowEnds(a) is not { } e) return;
        DrawArrowLine(ctx, e.A, e.B, new SolidColorBrush(a.Color.Length > 0 ? Strong(a.Color) : Tokens.Ink2(dark)), ArrowGeometry.Line);
    }

    static void DrawArrowLine(DrawingContext ctx, (double X, double Y) a, (double X, double Y) b, IBrush brush, double width)
    {
        var dx = b.X - a.X; var dy = b.Y - a.Y;
        var len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1) return;
        var (ux, uy) = (dx / len, dy / len);
        var head = Math.Min(ArrowGeometry.Head, len * 0.6);
        var bx = b.X - ux * head * 0.8; var by = b.Y - uy * head * 0.8;
        ctx.DrawLine(new Pen(brush, width, lineCap: PenLineCap.Round), new Point(a.X, a.Y), new Point(bx, by));
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(new Point(b.X, b.Y), true);
            s.LineTo(new Point(b.X - ux * head - uy * head * 0.5, b.Y - uy * head + ux * head * 0.5));
            s.LineTo(new Point(b.X - ux * head + uy * head * 0.5, b.Y - uy * head - ux * head * 0.5));
            s.EndFigure(true);
        }
        ctx.DrawGeometry(brush, null, g);
    }

    void DrawShape(DrawingContext ctx, Card c, Color fill, Color ink, bool editing)
    {
        var fb = new SolidColorBrush(fill);
        var lp = new Pen(new SolidColorBrush(Strong(c.Color, 0.6)), 1.5);
        var shadow = dark ? ShadowDark : ShadowLight;
        switch (ShapeKinds.Of(c))
        {
            case "circle":
                ctx.DrawEllipse(fb, lp, new Rect(c.X, c.Y, c.W, c.H));
                break;
            case "cloud":
                ctx.DrawGeometry(fb, lp, CloudGeometry(c));
                break;
            case "bubble":
            {
                var body = c.H * 0.78;
                var g = new StreamGeometry();
                using (var s = g.Open())
                {
                    var r = Math.Min(16, body / 3);
                    s.BeginFigure(new Point(c.X + r, c.Y), true);
                    s.LineTo(new Point(c.X + c.W - r, c.Y));
                    s.ArcTo(new Point(c.X + c.W, c.Y + r), new Size(r, r), 0, false, SweepDirection.Clockwise);
                    s.LineTo(new Point(c.X + c.W, c.Y + body - r));
                    s.ArcTo(new Point(c.X + c.W - r, c.Y + body), new Size(r, r), 0, false, SweepDirection.Clockwise);
                    s.LineTo(new Point(c.X + c.W * 0.36, c.Y + body));
                    s.LineTo(new Point(c.X + c.W * 0.2, c.Y + c.H));
                    s.LineTo(new Point(c.X + c.W * 0.22, c.Y + body));
                    s.LineTo(new Point(c.X + r, c.Y + body));
                    s.ArcTo(new Point(c.X, c.Y + body - r), new Size(r, r), 0, false, SweepDirection.Clockwise);
                    s.LineTo(new Point(c.X, c.Y + r));
                    s.ArcTo(new Point(c.X + r, c.Y), new Size(r, r), 0, false, SweepDirection.Clockwise);
                    s.EndFigure(true);
                }
                ctx.DrawGeometry(fb, lp, g);
                break;
            }
            default:
                ctx.DrawRectangle(fb, lp, new RoundedRect(new Rect(c.X, c.Y, c.W, c.H), 4), shadow);
                break;
        }
        if (!editing) Text(ctx, c.Text, ShapeKinds.TextRect(c), 14, new SolidColorBrush(ink), font: c.Font, align: TextAlignment.Center, center: true);
    }

    static Geometry CloudGeometry(Card c)
    {
        // Wolke aus überlappenden Kreisen, als eine Fläche zusammengefügt.
        var parts = new (double X, double Y, double R)[] { (0.28, 0.58, 0.24), (0.5, 0.42, 0.3), (0.72, 0.56, 0.24), (0.5, 0.66, 0.26), (0.18, 0.68, 0.16), (0.84, 0.68, 0.15) };
        Geometry? g = null;
        foreach (var (x, y, r) in parts)
        {
            var e = new EllipseGeometry(new Rect(c.X + (x - r) * c.W, c.Y + (y - r * 1.1) * c.H, 2 * r * c.W, 2 * r * 1.1 * c.H));
            g = g is null ? e : new CombinedGeometry(GeometryCombineMode.Union, g, e);
        }
        return g!;
    }

    void DrawColumn(DrawingContext ctx, Card c, bool editing)
    {
        var nc = Palette.Note(c.Color);
        var fill = nc is null ? (dark ? Color.FromRgb(42, 43, 46) : Color.FromRgb(234, 233, 228)) : Tokens.Rgb(dark ? nc.DarkFill : nc.Fill);
        ctx.DrawRectangle(new SolidColorBrush(fill), new Pen(new SolidColorBrush(Tokens.CardLine(dark)), 1), new RoundedRect(new Rect(c.X, c.Y, c.W, c.H), 10));
        var ink = new SolidColorBrush(Tokens.Ink(dark));
        var count = B!.Cards.Count(x => x.ColumnId == c.Id && !x.InInbox);
        if (!editing)
            Text(ctx, c.Text.Length > 0 ? c.Text : "Titel", new R(c.X + 12, c.Y + 11, c.W - 60, 20), 14, c.Text.Length > 0 ? ink : new SolidColorBrush(Tokens.Ink3(dark)), lines: 1, weight: FontWeight.SemiBold);
        Text(ctx, count.ToString(), new R(c.X + c.W - 44, c.Y + 12, 32, 20), 12, new SolidColorBrush(Tokens.Ink3(dark)), align: TextAlignment.Right, lines: 1);
        if (count == 0)
            Text(ctx, "Karten hierher ziehen", new R(c.X + 12, c.Y + ColumnLayout.Header, c.W - 24, ColumnLayout.EmptyBody - 10), 12, new SolidColorBrush(Tokens.Ink3(dark)), align: TextAlignment.Center, center: true);
    }

    void DrawImage(DrawingContext ctx, Card c, Color fill, Color line)
    {
        var rect = new Rect(c.X, c.Y, c.W, c.H);
        var img = images.Get(c.ImageFile);
        if (img is null)
        {
            Plate(ctx, c, fill, line);
            Icon(ctx, Icons.Image, c.CX - 14, c.CY - 24, 28, new SolidColorBrush(Tokens.Ink3(dark)));
            Text(ctx, "Bild fehlt", new R(c.X, c.CY + 8, c.W, 20), 12, new SolidColorBrush(Tokens.Ink3(dark)), align: TextAlignment.Center, lines: 1);
            return;
        }
        ctx.DrawRectangle(new SolidColorBrush(fill), null, new RoundedRect(rect, 8), dark ? ShadowDark : ShadowLight);
        using (ctx.PushClip(new RoundedRect(rect, 8)))
        {
            var s = Math.Max(c.W / img.Size.Width, c.H / img.Size.Height);
            var w = img.Size.Width * s; var h = img.Size.Height * s;
            ctx.DrawImage(img, new Rect(c.X + (c.W - w) / 2, c.Y + (c.H - h) / 2, w, h));
            if (c.Text.Trim().Length > 0 && EditingId != c.Id)
            {
                ctx.FillRectangle(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), new Rect(c.X, c.Y + c.H - 30, c.W, 30));
                Text(ctx, c.Text.Trim(), new R(c.X + 10, c.Y + c.H - 24, c.W - 20, 18), 12, Brushes.White, lines: 1);
            }
        }
    }

    void DrawLink(DrawingContext ctx, Card c, Color fill, Color line, IBrush ink, IBrush ink2, bool editing)
    {
        Plate(ctx, c, fill, line);
        var title = LinkAddress.DisplayTitle(c);
        var domain = LinkAddress.Domain(c.LinkUrl);
        var img = c.ImageFile.Length > 0 ? images.Get(c.ImageFile) : null;
        var loading = LoadingPreviews.Contains(c.Id);
        if (img != null && c.H >= 130)
        {
            var ih = c.H - 72;
            using (ctx.PushClip(new RoundedRect(new Rect(c.X, c.Y, c.W, c.H), 8)))
            {
                var s = Math.Max(c.W / img.Size.Width, ih / img.Size.Height);
                var w = img.Size.Width * s; var h = img.Size.Height * s;
                using (ctx.PushClip(new Rect(c.X, c.Y, c.W, ih)))
                    ctx.DrawImage(img, new Rect(c.X + (c.W - w) / 2, c.Y + (ih - h) / 2, w, h));
            }
            if (!editing) Text(ctx, title, new R(c.X + 12, c.Y + ih + 10, c.W - 24, 38), 13, ink, lines: 2, weight: FontWeight.SemiBold);
            Text(ctx, domain, new R(c.X + 12, c.Y + c.H - 22, c.W - 24, 16), 11, ink2, lines: 1);
            return;
        }
        var tile = new Rect(c.X + 12, c.Y + (Math.Min(c.H, 64) - 40) / 2, 40, 40);
        ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(40, accent.R, accent.G, accent.B)), null, new RoundedRect(tile, 8));
        Icon(ctx, Icons.Link, tile.X + 9, tile.Y + 9, 22, new SolidColorBrush(accent));
        var tx = c.X + 64; var tw = c.W - 76;
        if (!editing) Text(ctx, title, new R(tx, c.Y + 12, tw, 20), 13, ink, lines: 1, weight: FontWeight.SemiBold);
        Text(ctx, loading ? "Vorschau wird geladen …" : domain, new R(tx, c.Y + 33, tw, 18), 11, ink2, lines: 1);
    }

    void DrawBoardCard(DrawingContext ctx, Card c, Color fill, Color line, IBrush ink, IBrush ink2)
    {
        var target = ed.Data.Find(c.TargetBoardId);
        Plate(ctx, c, fill, line);
        var col = target is null ? Tokens.Ink3(dark) : Tokens.Rgb(Palette.Board(target.Color));
        if (c.Kind == CardKind.Board)
        {
            var band = new Rect(c.X, c.Y, c.W, Math.Min(64, c.H * 0.5));
            using (ctx.PushClip(new RoundedRect(new Rect(c.X, c.Y, c.W, c.H), 8)))
                ctx.FillRectangle(new SolidColorBrush(col, dark ? 0.35 : 0.16), band);
            Icon(ctx, target is null ? Icons.Warning : SymbolIcons.Of(target.Symbol), c.X + 14, c.Y + band.Height / 2 - 14, 28, new SolidColorBrush(col));
            Text(ctx, target?.Name ?? "Board gelöscht", new R(c.X + 14, c.Y + band.Height + 10, c.W - 28, 20), 14, ink, lines: 1, weight: FontWeight.SemiBold);
            if (target != null)
            {
                var n = target.Cards.Count(x => !x.IsArrow && !x.InInbox);
                var subs = ed.Data.Boards.Count(x => x.ParentId == target.Id);
                Text(ctx, $"{n} {(n == 1 ? "Karte" : "Karten")}" + (subs > 0 ? $" · {subs} {(subs == 1 ? "Unterboard" : "Unterboards")}" : ""), new R(c.X + 14, c.Y + band.Height + 32, c.W - 28, 18), 11, ink2, lines: 1);
            }
        }
        else
        {
            Icon(ctx, target is null ? Icons.Warning : SymbolIcons.Of(target.Symbol), c.X + 14, c.CY - 12, 24, new SolidColorBrush(col));
            Text(ctx, target?.Name ?? "Board gelöscht", new R(c.X + 48, c.CY - 18, c.W - 84, 20), 13, ink, lines: 1, weight: FontWeight.SemiBold);
            Text(ctx, "Verknüpfung", new R(c.X + 48, c.CY + 2, c.W - 84, 16), 11, ink2, lines: 1);
            Icon(ctx, Icons.Shortcut, c.X + c.W - 30, c.CY - 8, 16, ink2);
        }
    }

    R PlayButton(Card c) => new(c.X + 14, c.Y + Math.Min(c.H, 84) / 2 - 20, 40, 40);
    R ProgressBar(Card c) => new(c.X + 66, c.Y + c.H - 18, c.W - 80, 4);

    void DrawAudio(DrawingContext ctx, Card c, Color fill, Color line, IBrush ink, IBrush ink2)
    {
        Plate(ctx, c, fill, line);
        var spotify = c.LinkUrl.Length > 0 && SpotifyLink.Is(c.LinkUrl);
        var missing = !spotify && !File.Exists(MediaPath(c.AudioFile));
        var playing = Audio.Card == c.Id && Audio.Playing;
        var pb = PlayButton(c);
        var cover = c.ImageFile.Length > 0 ? images.Get(c.ImageFile) : null;
        if (cover != null)
            using (ctx.PushClip(new RoundedRect(new Rect(pb.X, pb.Y, pb.W, pb.H), 6)))
                ctx.DrawImage(cover, new Rect(pb.X, pb.Y, pb.W, pb.H));
        var btnColor = spotify ? Color.FromRgb(30, 185, 84) : accent;
        ctx.DrawEllipse(new SolidColorBrush(missing ? Tokens.Ink3(dark) : btnColor, cover != null ? 0.85 : 1), null, new Rect(pb.X + 4, pb.Y + 4, pb.W - 8, pb.H - 8));
        Icon(ctx, playing ? Icons.Pause : Icons.Play, pb.X + 11, pb.Y + 11, 18, Brushes.White);
        var title = c.Text.Trim().Length > 0 ? c.Text.Trim() : spotify ? LinkAddress.DisplayTitle(c) : Path.GetFileNameWithoutExtension(c.AudioFile);
        Text(ctx, title, new R(c.X + 66, c.Y + 14, c.W - 80, 20), 13, ink, lines: 1, weight: FontWeight.SemiBold);
        var sub = missing ? "Datei fehlt" : spotify ? (c.Artist.Length > 0 && c.Artist != "Spotify" ? $"{c.Artist} · Spotify" : $"Spotify · {SpotifyLink.Kind(c.LinkUrl)}") : c.Artist;
        if (playing && !spotify)
        {
            var (pos, len) = Audio.Progress();
            sub = len > 0 ? $"{AudioPlayer.Time(pos)} / {AudioPlayer.Time(len)}" : "Spielt";
            var bar = ProgressBar(c);
            ctx.DrawRectangle(new SolidColorBrush(Tokens.Ink3(dark), 0.4), null, new RoundedRect(new Rect(bar.X, bar.Y, bar.W, bar.H), 2));
            if (len > 0) ctx.DrawRectangle(new SolidColorBrush(accent), null, new RoundedRect(new Rect(bar.X, bar.Y, bar.W * Math.Clamp(pos / len, 0, 1), bar.H), 2));
        }
        if (missing) Icon(ctx, Icons.Warning, c.X + 66, c.Y + 37, 14, new SolidColorBrush(Color.FromRgb(196, 43, 28)));
        Text(ctx, sub, new R(c.X + (missing ? 84 : 66), c.Y + 36, c.W - 96, 18), 11, ink2, lines: 1);
    }

    string MediaPath(string name) => name.Length == 0 ? "" : images.PathOf(name);

    void DrawTasks(DrawingContext ctx, Card c, IBrush ink, IBrush ink2)
    {
        var items = c.Items ?? new();
        if (items.Count == 0) { Text(ctx, "Doppelklicken für Aufgaben", new R(c.X + 12, c.Y + 16, c.W - 24, 20), 13, ink2, lines: 1); return; }
        var now = DateTime.Now;
        for (int i = 0; i < items.Count; i++)
        {
            var it = items[i];
            var y = c.Y + TaskLayout.Inset + i * TaskLayout.Row;
            if (y + TaskLayout.Row > c.Y + c.H + 1) break;
            var box = TaskLayout.CheckRect(c, i);
            if (it.Done)
            {
                ctx.DrawEllipse(new SolidColorBrush(accent), null, new Rect(box.X, box.Y, box.W, box.H));
                Icon(ctx, Icons.Check, box.X + 2, box.Y + 2, 12, Brushes.White);
            }
            else ctx.DrawEllipse(null, new Pen(new SolidColorBrush(Tokens.Ink3(dark)), 1.5), new Rect(box.X + 0.75, box.Y + 0.75, box.W - 1.5, box.H - 1.5));
            var dueText = !it.Done && it.Due is DateTime d ? TaskList.DueText(d, now) : "";
            var overdue = TaskList.Overdue(it, now);
            var dueW = dueText.Length > 0 ? Format(dueText, 11, ink2, 200).Width + (overdue ? 18 : 4) : 0;
            Text(ctx, it.Text, new R(box.Right + 10, y + 5, c.W - TaskLayout.Inset * 2 - TaskLayout.Check - 14 - dueW, 20), 13, it.Done ? ink2 : ink, lines: 1, font: c.Font, strike: it.Done);
            if (dueText.Length > 0)
            {
                var red = new SolidColorBrush(Color.FromRgb(dark ? (byte)255 : (byte)196, dark ? (byte)99 : (byte)43, dark ? (byte)71 : (byte)28));
                var dx = c.X + c.W - TaskLayout.Inset - dueW;
                if (overdue) Icon(ctx, Icons.Warning, dx, y + 7, 13, red);
                Text(ctx, dueText, new R(dx + (overdue ? 16 : 0), y + 7, dueW, 16), 11, overdue ? red : ink2, lines: 1);
            }
        }
    }

    void DrawSwatch(DrawingContext ctx, Card c, Color fill, Color line, IBrush ink, IBrush ink2)
    {
        Plate(ctx, c, fill, line);
        var col = SwatchColor.Parse(c.Swatch) ?? SwatchColor.Parse(SwatchColor.Default)!.Value;
        var top = Math.Max(20, c.H - 52);
        using (ctx.PushClip(new RoundedRect(new Rect(c.X, c.Y, c.W, c.H), 8)))
            ctx.FillRectangle(new SolidColorBrush(Tokens.Rgb(col.Rgb)), new Rect(c.X, c.Y, c.W, top));
        if (EditingId != c.Id) Text(ctx, c.Text.Trim().Length > 0 ? c.Text.Trim() : "Farbe", new R(c.X + 12, c.Y + top + 8, c.W - 24, 18), 13, ink, lines: 1, weight: FontWeight.SemiBold);
        Text(ctx, col.Format(c.SwatchFormat), new R(c.X + 12, c.Y + top + 28, c.W - 24, 16), 11, ink2, lines: 1);
    }

    void DrawTable(DrawingContext ctx, Card c, IBrush ink, IBrush ink2, Color line)
    {
        var rows = TableData.Parse(c.Text);
        if (rows.Count == 0) { Text(ctx, "Doppelklicken für eine Tabelle", new R(c.X + 12, c.Y + 16, c.W - 24, 20), 13, ink2, lines: 1); return; }
        var sums = TableData.Sums(rows);
        var cols = rows[0].Count;
        var x0 = c.X + TableLayout.Inset; var w = c.W - 2 * TableLayout.Inset;
        var colW = w / Math.Max(1, cols);
        var linePen = new Pen(new SolidColorBrush(Tokens.Ink3(dark), 0.35), 1);
        var y = c.Y + TableLayout.Inset;
        var allRows = rows.Select(r => (Cells: r, Bold: false, Sum: false)).ToList();
        if (allRows.Count > 0) allRows[0] = (rows[0], true, false);
        if (sums.Any(s => s != null))
            allRows.Add((Enumerable.Range(0, cols).Select(i => i == 0 ? "Summe" : sums[i] is double v ? TableData.FormattedSum(v, rows.Skip(1).Select(r => r[i])) : "").ToList(), true, true));
        for (int r = 0; r < allRows.Count; r++)
        {
            if (y + TableLayout.RowHeight > c.Y + c.H + 1) break;
            if (r > 0) ctx.DrawLine(allRows[r].Sum ? new Pen(new SolidColorBrush(Tokens.Ink3(dark), 0.8), 1.2) : linePen, new Point(x0, y), new Point(x0 + w, y));
            for (int i = 0; i < cols; i++)
            {
                var cell = allRows[r].Cells[i];
                var numeric = i > 0 && (TableData.Number(cell) != null || allRows[r].Sum);
                Text(ctx, cell, new R(x0 + i * colW + 4, y + 6, colW - 8, 18), 12, r == 0 ? ink : ink, lines: 1,
                    weight: allRows[r].Bold ? FontWeight.SemiBold : FontWeight.Normal, align: numeric ? TextAlignment.Right : TextAlignment.Left);
            }
            y += TableLayout.RowHeight;
        }
    }

    void DrawTimeline(DrawingContext ctx, Card c, IBrush ink, IBrush ink2)
    {
        var entries = Timeline.Parse(c.Text, DateTime.Now);
        if (entries.Count == 0) { Text(ctx, "Doppelklicken: eine Zeile pro Termin", new R(c.X + 12, c.Y + 16, c.W - 24, 20), 13, ink2, lines: 1); return; }
        var pos = Timeline.Positions(entries);
        var x0 = c.X + 28; var x1 = c.X + c.W - 28; var mid = c.Y + c.H / 2;
        ctx.DrawLine(new Pen(new SolidColorBrush(Tokens.Ink3(dark)), 2, lineCap: PenLineCap.Round), new Point(x0, mid), new Point(x1, mid));
        var labelW = Math.Max(60, Math.Min(150, (x1 - x0) / Math.Max(1, entries.Count) * 1.6));
        for (int i = 0; i < entries.Count; i++)
        {
            var x = x0 + (x1 - x0) * pos[i];
            ctx.DrawEllipse(new SolidColorBrush(accent), new Pen(new SolidColorBrush(Tokens.Card(dark)), 2), new Point(x, mid), 6, 6);
            var above = i % 2 == 0;
            var lx = Math.Clamp(x - labelW / 2, c.X + 6, c.X + c.W - 6 - labelW);
            var date = entries[i].Date is DateTime d ? Timeline.Label(d) : "";
            if (above)
            {
                Text(ctx, date, new R(lx, mid - 62, labelW, 16), 11, new SolidColorBrush(accent), lines: 1, weight: FontWeight.SemiBold, align: TextAlignment.Center);
                Text(ctx, entries[i].Text, new R(lx, mid - 44, labelW, 34), 12, ink, lines: 2, align: TextAlignment.Center);
            }
            else
            {
                Text(ctx, date, new R(lx, mid + 14, labelW, 16), 11, new SolidColorBrush(accent), lines: 1, weight: FontWeight.SemiBold, align: TextAlignment.Center);
                Text(ctx, entries[i].Text, new R(lx, mid + 31, labelW, 34), 12, ink, lines: 2, align: TextAlignment.Center);
            }
        }
    }

    void DrawKanban(DrawingContext ctx, Card c, IBrush ink, IBrush ink2)
    {
        var kb = KanbanBoard.Parse(c.Text);
        var laneFill = new SolidColorBrush(dark ? Color.FromRgb(38, 39, 42) : Color.FromRgb(242, 241, 237));
        var itemFill = new SolidColorBrush(dark ? Color.FromRgb(56, 57, 61) : Colors.White);
        var itemLine = new Pen(new SolidColorBrush(Tokens.CardLine(dark)), 1);
        for (int l = 0; l < kb.Lanes.Count; l++)
        {
            var lane = KanbanLayout.Lane(c, kb.Lanes.Count, l);
            ctx.DrawRectangle(laneFill, null, new RoundedRect(new Rect(lane.X, lane.Y, lane.W, lane.H), 8));
            Text(ctx, kb.Lanes[l].Title, new R(lane.X + 8, lane.Y + 7, lane.W - 40, 18), 12, ink, lines: 1, weight: FontWeight.SemiBold);
            Text(ctx, kb.Lanes[l].Items.Count.ToString(), new R(lane.Right - 32, lane.Y + 7, 24, 18), 11, ink2, lines: 1, align: TextAlignment.Right);
            for (int i = 0; i < kb.Lanes[l].Items.Count; i++)
            {
                var r = KanbanLayout.ItemRect(c, kb.Lanes.Count, l, i);
                if (r.Bottom > c.Y + c.H) break;
                var dragged = mode == Mode.KanbanDrag && kanbanCard == c && kanbanFrom == (l, i);
                using (ctx.PushOpacity(dragged ? 0.35 : 1))
                {
                    ctx.DrawRectangle(itemFill, itemLine, new RoundedRect(new Rect(r.X, r.Y, r.W, r.H), 6));
                    Text(ctx, kb.Lanes[l].Items[i], new R(r.X + 8, r.Y + 8, r.W - 16, 18), 12, ink, lines: 1);
                }
            }
        }
    }
}
