using System.Globalization;
using Avalonia;
using Avalonia.Input;
using Avalonia.Controls;
using Avalonia.Media;
using Pinnwerk.Core;

namespace Pinnwerk.App;

/// Die zoombare Fläche. Zeichnet Punktraster und Karten selbst (schnell, auch bei vielen Karten)
/// und setzt Maus und Touchpad in Bearbeitungsschritte des <see cref="BoardEditor"/> um.
sealed class BoardCanvas : Control
{
    readonly BoardEditor ed;
    /// Ausschnitt geändert (Scrollen, Zoom): speichern ohne Rückgängig-Schritt.
    public event Action? ViewChanged;
    /// Text einer Karte bearbeiten (Doppelklick, F2, neue Textkarte).
    public event Action<Card, bool>? EditRequested;
    /// Rechtsklick: Karte (oder null für die leere Fläche) und Weltpunkt.
    public event Action<Card?, Point>? MenuRequested;
    /// Vor jedem Klick: eine laufende Textbearbeitung abschließen.
    public event Action? Pressed;

    public Guid? EditingId { get; set; }
    public bool SpaceHeld { get; set; }

    enum Mode { None, PendingMove, Move, Resize, Band, Pan }
    Mode mode;
    Point pressAt, lastWorld;
    Card? pressCard, resizeCard;
    double resizeW0, resizeH0;
    bool resizeStarted, additive;
    HashSet<Guid> bandBase = new();
    Rect band;

    static readonly Typeface Face = new(FontFamily.Default);
    static readonly Typeface FaceBold = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

    public BoardCanvas(BoardEditor editor)
    {
        ed = editor;
        Focusable = true;
        ClipToBounds = true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    Board? B => ed.Board;
    Point World(Point screen) { var (x, y) = Viewport.ToWorld(B!, screen.X, screen.Y); return new Point(x, y); }
    Rect ScreenRect(Card c) => new((c.X - B!.ViewX) * B.Zoom, (c.Y - B.ViewY) * B.Zoom, c.W * B.Zoom, c.H * B.Zoom);
    public Point ScreenCenter => World(new Point(Bounds.Width / 2, Bounds.Height / 2));

    // MARK: Zeichnen

    public override void Render(DrawingContext ctx)
    {
        var dark = this.IsDark();
        ctx.FillRectangle(new SolidColorBrush(Tokens.Canvas(dark)), new Rect(Bounds.Size));
        var b = B;
        if (b is null) return;

        DrawDots(ctx, b, dark);

        var view = new Rect(b.ViewX, b.ViewY, Bounds.Width / b.Zoom, Bounds.Height / b.Zoom);
        using (ctx.PushTransform(Matrix.CreateTranslation(-b.ViewX, -b.ViewY) * Matrix.CreateScale(b.Zoom, b.Zoom)))
        {
            foreach (var c in b.Cards.OrderBy(c => c.Z))
                if (c.Intersects(view.X - 20, view.Y - 20, view.Width + 40, view.Height + 40))
                    DrawCard(ctx, c, dark);
        }

        // Auswahl in Bildschirmpunkten, damit die Linie bei jedem Zoom gleich dick bleibt.
        var accent = Tokens.AccentOf(this);
        var pen = new Pen(new SolidColorBrush(accent), 2);
        var selected = ed.SelectedCards.ToList();
        foreach (var c in selected)
            ctx.DrawRectangle(null, pen, new RoundedRect(ScreenRect(c).Inflate(3), 9 * Math.Min(b.Zoom, 1) + 2));
        if (selected.Count == 1 && !selected[0].Locked && EditingId != selected[0].Id)
        {
            var r = ScreenRect(selected[0]);
            var handle = new Rect(r.Right - 3, r.Bottom - 3, 10, 10);
            ctx.DrawRectangle(new SolidColorBrush(Tokens.Card(dark)), pen, new RoundedRect(handle, 2));
        }

        if (mode == Mode.Band && band.Width + band.Height > 0)
            ctx.DrawRectangle(new SolidColorBrush(accent, 0.10), new Pen(new SolidColorBrush(accent, 0.8), 1), band);
    }

    void DrawDots(DrawingContext ctx, Board b, bool dark)
    {
        double step = 24;
        while (step * b.Zoom < 14) step *= 2;
        var s = step * b.Zoom;
        var r = Math.Clamp(1.6 * b.Zoom, 1.1, 2.2);
        var brush = new SolidColorBrush(Tokens.Dot(dark));
        var x0 = (Math.Ceiling(b.ViewX / step) * step - b.ViewX) * b.Zoom;
        var y0 = (Math.Ceiling(b.ViewY / step) * step - b.ViewY) * b.Zoom;
        for (var x = x0; x < Bounds.Width; x += s)
            for (var y = y0; y < Bounds.Height; y += s)
                ctx.DrawRectangle(brush, null, new RoundedRect(new Rect(x - r / 2, y - r / 2, r, r), r / 2));
    }

    static readonly BoxShadows ShadowLight = new(new BoxShadow { OffsetY = 1, Blur = 2, Color = Color.FromArgb(16, 0, 0, 0) },
        new[] { new BoxShadow { OffsetY = 2, Blur = 6, Color = Color.FromArgb(13, 0, 0, 0) } });
    static readonly BoxShadows ShadowDark = new(new BoxShadow { OffsetY = 1, Blur = 2, Color = Color.FromArgb(77, 0, 0, 0) },
        new[] { new BoxShadow { OffsetY = 2, Blur = 6, Color = Color.FromArgb(64, 0, 0, 0) } });
    static readonly Geometry PinGeometry = Geometry.Parse(Icons.Pin);

    public static (Color Fill, Color Line, Color Ink) ColorsOf(Card c, bool dark)
    {
        var nc = c.Kind == CardKind.Note ? Palette.Note(c.Color) ?? Palette.NoteColors[0] : null;
        if (nc is null) return (Tokens.Card(dark), Tokens.CardLine(dark), Tokens.Ink(dark));
        return dark
            ? (Tokens.Rgb(nc.DarkFill), Tokens.Rgb(nc.DarkLine), Tokens.Rgb(nc.DarkInk))
            : (Tokens.Rgb(nc.Fill), Tokens.Rgb(nc.Line), Tokens.Rgb(nc.Ink));
    }

    void DrawCard(DrawingContext ctx, Card c, bool dark)
    {
        var (fill, line, ink) = ColorsOf(c, dark);
        var rect = new Rect(c.X, c.Y, c.W, c.H);
        var radius = c.Kind == CardKind.Note ? 6 : 8;
        ctx.DrawRectangle(new SolidColorBrush(fill), new Pen(new SolidColorBrush(line), 1), new RoundedRect(rect, radius),
            dark ? ShadowDark : ShadowLight);

        if (c.Locked)
        {
            using (ctx.PushTransform(Matrix.CreateScale(0.55, 0.55) * Matrix.CreateTranslation(c.X + c.W - 17, c.Y + 5)))
                ctx.DrawGeometry(new SolidColorBrush(ink, 0.55), null, PinGeometry);
        }

        if (EditingId == c.Id) return;
        var empty = string.IsNullOrWhiteSpace(c.Text);
        var text = empty ? "Doppelklicken zum Schreiben" : c.Text;
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 13,
            new SolidColorBrush(ink, empty ? 0.4 : 1))
        {
            MaxTextWidth = Math.Max(1, c.W - 24 - (c.Locked ? 10 : 0)),
            MaxTextHeight = Math.Max(1, c.H - 20),
            Trimming = TextTrimming.CharacterEllipsis,
            LineHeight = 18,
        };
        // Erste Zeile fett, wenn die Karte mehrere Zeilen hat (Überschrift).
        var nl = text.IndexOf('\n');
        if (!empty && nl > 0) ft.SetFontWeight(FontWeight.SemiBold, 0, nl);
        ctx.DrawText(ft, new Point(c.X + 12, c.Y + 10));
    }

    // MARK: Maus

    Card? ResizeHit(Point p)
    {
        if (ed.Selection.Count != 1) return null;
        var c = ed.SelectedCards.FirstOrDefault();
        if (c is null || c.Locked) return null;
        var r = ScreenRect(c);
        return Math.Abs(p.X - r.Right - 2) <= 8 && Math.Abs(p.Y - r.Bottom - 2) <= 8 ? c : null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Pressed?.Invoke();
        Focus();
        if (B is null) return;
        var p = e.GetPosition(this);
        var props = e.GetCurrentPoint(this).Properties;
        var w = World(p);
        e.Handled = true;

        if (props.IsMiddleButtonPressed || (props.IsLeftButtonPressed && SpaceHeld))
        {
            mode = Mode.Pan; pressAt = p; e.Pointer.Capture(this);
            Cursor = new Cursor(StandardCursorType.SizeAll);
            return;
        }
        if (props.IsRightButtonPressed)
        {
            var hit = ed.HitTest(w.X, w.Y);
            if (hit is null) ed.ClearSelection();
            else if (!ed.Selection.Contains(hit.Id)) ed.Select(new[] { hit.Id });
            InvalidateVisual();
            MenuRequested?.Invoke(hit, w);
            return;
        }
        if (!props.IsLeftButtonPressed) return;

        var mods = e.KeyModifiers;
        additive = mods.HasFlag(KeyModifiers.Control) || mods.HasFlag(KeyModifiers.Shift) || mods.HasFlag(KeyModifiers.Meta);

        if (ResizeHit(p) is Card rc)
        {
            mode = Mode.Resize; resizeCard = rc; pressAt = p; resizeStarted = false;
            e.Pointer.Capture(this);
            return;
        }

        var card = ed.HitTest(w.X, w.Y);
        if (e.ClickCount >= 2)
        {
            mode = Mode.None;
            if (card is not null) EditRequested?.Invoke(card, false);
            else if (ed.AddCard(CardKind.Text, w.X, w.Y) is Card created) EditRequested?.Invoke(created, true);
            InvalidateVisual();
            return;
        }

        if (card is not null)
        {
            if (additive) ed.Toggle(card.Id);
            else if (!ed.Selection.Contains(card.Id)) ed.Select(new[] { card.Id });
            mode = ed.Selection.Contains(card.Id) ? Mode.PendingMove : Mode.None;
            pressCard = card; pressAt = p; lastWorld = w;
        }
        else
        {
            mode = Mode.Band; pressAt = p; band = default;
            bandBase = additive ? new HashSet<Guid>(ed.Selection) : new HashSet<Guid>();
            if (!additive) ed.ClearSelection();
        }
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var b = B;
        if (b is null) return;
        var p = e.GetPosition(this);
        switch (mode)
        {
            case Mode.Pan:
                b.ViewX -= (p.X - pressAt.X) / b.Zoom;
                b.ViewY -= (p.Y - pressAt.Y) / b.Zoom;
                pressAt = p;
                ViewChanged?.Invoke();
                break;
            case Mode.PendingMove:
                if (Distance(p, pressAt) < 3) return;
                ed.Checkpoint("Verschieben");
                ed.BringToFront();
                mode = Mode.Move;
                Cursor = new Cursor(StandardCursorType.SizeAll);
                goto case Mode.Move;
            case Mode.Move:
                var w = World(p);
                ed.MoveSelection(w.X - lastWorld.X, w.Y - lastWorld.Y);
                lastWorld = w;
                break;
            case Mode.Resize when resizeCard is not null:
                if (!resizeStarted)
                {
                    if (Distance(p, pressAt) < 2) return;
                    ed.Checkpoint("Größe ändern");
                    resizeStarted = true; resizeW0 = resizeCard.W; resizeH0 = resizeCard.H;
                }
                ed.Resize(resizeCard, resizeW0 + (p.X - pressAt.X) / b.Zoom, resizeH0 + (p.Y - pressAt.Y) / b.Zoom);
                break;
            case Mode.Band:
                band = new Rect(Math.Min(p.X, pressAt.X), Math.Min(p.Y, pressAt.Y), Math.Abs(p.X - pressAt.X), Math.Abs(p.Y - pressAt.Y));
                var a = World(band.TopLeft);
                var ids = b.Cards.Where(c => c.Intersects(a.X, a.Y, band.Width / b.Zoom, band.Height / b.Zoom)).Select(c => c.Id);
                ed.Select(bandBase.Concat(ids));
                break;
            default:
                UpdateCursor(p);
                return;
        }
        InvalidateVisual();
    }

    void UpdateCursor(Point p)
    {
        var want = SpaceHeld ? StandardCursorType.Hand
            : ResizeHit(p) is not null ? StandardCursorType.BottomRightCorner
            : StandardCursorType.Arrow;
        if (want != currentCursor) { currentCursor = want; Cursor = new Cursor(want); }
    }
    StandardCursorType currentCursor = StandardCursorType.Arrow;

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        Finish();
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Finish();
    }

    void Finish()
    {
        switch (mode)
        {
            case Mode.Move: ed.Commit("Verschieben"); break;
            case Mode.Resize when resizeStarted: ed.Commit("Größe ändern"); break;
            case Mode.PendingMove when !additive && ed.Selection.Count > 1 && pressCard is not null:
                ed.Select(new[] { pressCard.Id }); break;
            case Mode.Pan: ViewChanged?.Invoke(); break;
        }
        mode = Mode.None;
        band = default;
        resizeCard = pressCard = null;
        currentCursor = (StandardCursorType)(-1);
        Cursor = Cursor.Default;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var b = B;
        if (b is null) return;
        var p = e.GetPosition(this);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta))
            Viewport.ZoomAt(b, b.Zoom * Math.Pow(1.12, e.Delta.Y), p.X, p.Y);
        else
        {
            var (dx, dy) = (e.Delta.X, e.Delta.Y);
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && dx == 0) (dx, dy) = (dy, 0);
            b.ViewX -= dx * 60 / b.Zoom;
            b.ViewY -= dy * 60 / b.Zoom;
        }
        e.Handled = true;
        ViewChanged?.Invoke();
        InvalidateVisual();
    }

    static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    // MARK: Ausschnitt

    public void ZoomStep(int dir)
    {
        if (B is null) return;
        Viewport.ZoomAt(B, Viewport.NextStep(B.Zoom, dir), Bounds.Width / 2, Bounds.Height / 2);
        ViewChanged?.Invoke(); InvalidateVisual();
    }

    public void ZoomReset()
    {
        if (B is null) return;
        Viewport.ZoomAt(B, 1, Bounds.Width / 2, Bounds.Height / 2);
        ViewChanged?.Invoke(); InvalidateVisual();
    }

    public void ShowAll()
    {
        if (B is null || ed.Bounds() is not { } r || Bounds.Width < 10) return;
        // links Platz für die Werkzeugleiste lassen
        Viewport.Fit(B, (r.X - 40, r.Y, r.W + 40, r.H), Bounds.Width, Bounds.Height);
        ViewChanged?.Invoke(); InvalidateVisual();
    }

    /// Ausgewählte Karte(n) sichtbar machen, ohne zu zoomen.
    public void Reveal(Card c)
    {
        if (B is null) return;
        var r = ScreenRect(c);
        if (r.X >= 60 && r.Y >= 0 && r.Right <= Bounds.Width && r.Bottom <= Bounds.Height) return;
        B.ViewX = c.X + c.W / 2 - Bounds.Width / 2 / B.Zoom;
        B.ViewY = c.Y + c.H / 2 - Bounds.Height / 2 / B.Zoom;
        ViewChanged?.Invoke(); InvalidateVisual();
    }

    public Rect EditorRect(Card c) => ScreenRect(c);
}
