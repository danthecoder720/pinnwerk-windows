using System.Globalization;
using Avalonia;
using Avalonia.Platform.Storage;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Pinnwerk.Core;

namespace Pinnwerk.App;

public enum Tool { Select, Arrow, Pen, Eraser }

/// Die zoombare Fläche. Zeichnet Hintergrund und Karten selbst (schnell, auch bei vielen Karten)
/// und setzt Maus, Touchpad und Stift in Bearbeitungsschritte des <see cref="BoardEditor"/> um.
sealed partial class BoardCanvas : Control
{
    readonly BoardEditor ed;
    readonly ImageCache images;
    public AudioPlayer Audio { get; } = new();

    /// Ausschnitt geändert (Scrollen, Zoom): speichern ohne Rückgängig-Schritt.
    public event Action? ViewChanged;
    /// Text einer Karte bearbeiten (Doppelklick, F2, neue Karte).
    public event Action<Card, bool>? EditRequested;
    /// Doppelklick auf Board-Karte, Link, Bild, Audio, Sticker, Farbkarte.
    public event Action<Card>? ActivateRequested;
    /// Abspielen-Knopf einer Audiokarte.
    public event Action<Card>? PlayRequested;
    /// Rechtsklick: Karte (oder null für die leere Fläche) und Weltpunkt.
    public event Action<Card?, Point>? MenuRequested;
    /// Vor jedem Klick: eine laufende Textbearbeitung abschließen.
    public event Action? Pressed;
    /// Werkzeug wurde beendet (Esc, Klick ins Leere) oder ein Hinweis soll erscheinen.
    public event Action? ToolChanged;
    public event Action<string>? Notice;
    /// Dateien oder Text wurden auf die Fläche gezogen, oder eine Karte aus „Unsortiert“.
    public event Action<IReadOnlyList<string>, Point>? FilesDropped;
    public event Action<string, Point>? TextDropped;
    public event Action<Guid, Point>? InboxDropped;

    public Guid? EditingId { get; set; }
    public bool SpaceHeld { get; set; }
    /// Linkkarten, deren Vorschau gerade lädt.
    public HashSet<Guid> LoadingPreviews { get; } = new();

    Tool tool;
    public Tool Tool { get => tool; set { tool = value; mode = Mode.None; InvalidateVisual(); ToolChanged?.Invoke(); } }
    public string PenName { get; set; } = "fineliner";
    public string PenColor { get; set; } = "";

    enum Mode { None, PendingMove, Move, Resize, Band, Pan, ArrowDrag, Draw, Erase, PendingKanban, KanbanDrag }
    Mode mode;
    Point pressAt, lastWorld, pointerWorld;
    Card? pressCard, resizeCard, arrowFrom, arrowTarget, kanbanCard, dropColumn;
    (int Lane, int Index) kanbanFrom;
    int dropIndex;
    double resizeW0, resizeH0;
    bool resizeStarted, additive, altDrag, noSnap, erased;
    HashSet<Guid> bandBase = new(), followers = new();
    Rect band;
    R moveStart;
    double movedX, movedY, appliedX, appliedY;
    Snap.Result? guides;
    readonly List<(double X, double Y)> drawing = new();

    static readonly Typeface Face = new(FontFamily.Default);
    public const string InboxFormat = "pinnwerk-inbox-card";

    public BoardCanvas(BoardEditor editor, MediaStore media)
    {
        ed = editor;
        images = new ImageCache(media);
        Focusable = true;
        ClipToBounds = true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    Board? B => ed.Board;
    Point World(Point screen) { var (x, y) = Viewport.ToWorld(B!, screen.X, screen.Y); return new Point(x, y); }
    Rect ScreenRect(Card c) => new((c.X - B!.ViewX) * B.Zoom, (c.Y - B.ViewY) * B.Zoom, c.W * B.Zoom, c.H * B.Zoom);
    Point ScreenPoint(double x, double y) => new((x - B!.ViewX) * B.Zoom, (y - B.ViewY) * B.Zoom);
    public Point ScreenCenter => World(new Point(Bounds.Width / 2, Bounds.Height / 2));
    public Point WorldAt(Point screen) => World(screen);

    // MARK: Maus

    Card? ResizeHit(Point p)
    {
        if (ed.Selection.Count != 1 || tool != Tool.Select) return null;
        var c = ed.SelectedCards.FirstOrDefault();
        if (c is null || c.Locked || c.IsArrow || c.Kind == CardKind.Stroke || c.ColumnId != null) return null;
        var r = ScreenRect(c);
        return Math.Abs(p.X - r.Right - 2) <= 8 && Math.Abs(p.Y - r.Bottom - 2) <= 8 ? c : null;
    }

    /// Kreis einer Aufgabe, Abspiel-Knopf: reagieren auf einen Klick, ohne die Auswahl zu ändern.
    bool InlineAction(Card c, Point w)
    {
        if (c.Kind == CardKind.Tasks && c.Items is { Count: > 0 } && TaskLayout.RowAt(c, w.X, w.Y) is int row
            && w.X <= c.X + TaskLayout.Inset + TaskLayout.Check + 6)
        {
            ed.ToggleTask(c, row);
            return true;
        }
        if (c.Kind == CardKind.Audio && PlayButton(c).Inflate(4).Contains(w.X, w.Y))
        {
            PlayRequested?.Invoke(c);
            return true;
        }
        if (c.Kind == CardKind.Audio && Audio.Card == c.Id && ProgressBar(c).Inflate(6).Contains(w.X, w.Y))
        {
            var bar = ProgressBar(c);
            Audio.Seek((w.X - bar.X) / bar.W);
            InvalidateVisual();
            return true;
        }
        return false;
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
            var hit = ed.HitTest(w.X, w.Y, B.Zoom);
            if (hit is null) ed.ClearSelection();
            else if (!ed.Selection.Contains(hit.Id)) ed.Select(new[] { hit.Id });
            InvalidateVisual();
            MenuRequested?.Invoke(hit, w);
            return;
        }
        if (!props.IsLeftButtonPressed) return;
        var mods = e.KeyModifiers;
        additive = mods.HasFlag(KeyModifiers.Control) || mods.HasFlag(KeyModifiers.Shift) || mods.HasFlag(KeyModifiers.Meta);
        altDrag = mods.HasFlag(KeyModifiers.Alt);
        noSnap = mods.HasFlag(KeyModifiers.Control) || mods.HasFlag(KeyModifiers.Meta);

        // Werkzeuge
        switch (tool)
        {
            case Tool.Pen:
                mode = Mode.Draw; drawing.Clear(); drawing.Add((w.X, w.Y)); e.Pointer.Capture(this);
                return;
            case Tool.Eraser:
                mode = Mode.Erase; erased = ed.Erase(w.X, w.Y, 6 / B.Zoom, checkpoint: true); e.Pointer.Capture(this);
                return;
            case Tool.Arrow:
            {
                var from = ed.HitTest(w.X, w.Y, B.Zoom);
                if (from is null || from.IsArrow || from.Kind == CardKind.Stroke) { Tool = Tool.Select; return; }
                mode = Mode.ArrowDrag; arrowFrom = from; arrowTarget = null; pointerWorld = w; e.Pointer.Capture(this);
                InvalidateVisual();
                return;
            }
        }

        if (ResizeHit(p) is Card rc)
        {
            mode = Mode.Resize; resizeCard = rc; pressAt = p; resizeStarted = false;
            e.Pointer.Capture(this);
            return;
        }

        var card = ed.HitTest(w.X, w.Y, B.Zoom);
        if (e.ClickCount >= 2)
        {
            mode = Mode.None;
            if (card is null)
            {
                if (ed.AddCard(CardKind.Text, w.X, w.Y) is Card created) EditRequested?.Invoke(created, true);
            }
            else if (card.Kind is CardKind.Board or CardKind.Shortcut or CardKind.Link or CardKind.Image or CardKind.Sticker or CardKind.Swatch or CardKind.Audio)
                ActivateRequested?.Invoke(card);
            else if (card.Kind == CardKind.Kanban || Kinds.HasText(card.Kind) || !Kinds.Known(card.KindName))
                EditRequested?.Invoke(card, false);
            InvalidateVisual();
            return;
        }

        if (card is not null && !additive && InlineAction(card, w)) { InvalidateVisual(); return; }

        if (card is not null)
        {
            if (additive) ed.Toggle(card.Id);
            else if (!ed.Selection.Contains(card.Id)) ed.Select(new[] { card.Id });
            mode = ed.Selection.Contains(card.Id) ? Mode.PendingMove : Mode.None;
            if (card.Kind == CardKind.Kanban && !additive && KanbanBoard.Parse(card.Text) is var kb && KanbanLayout.ItemAt(card, kb, w.X, w.Y) is { } item)
            {
                mode = Mode.PendingKanban; kanbanCard = card; kanbanFrom = item;
            }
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

    void StartMove()
    {
        if (altDrag) { ed.Checkpoint("Duplizieren"); ed.DuplicateInPlace(); }
        else ed.Checkpoint("Verschieben");
        ed.BringToFront();
        ed.DetachFromColumns();
        followers = ed.Followers();
        var moving = ed.SelectedCards.Where(c => !c.IsArrow).Select(R.Of).ToList();
        moveStart = moving.Count == 0 ? new R(lastWorld.X, lastWorld.Y, 0, 0) : moving.Skip(1).Aggregate(moving[0], (a, b) => a.Union(b));
        movedX = movedY = appliedX = appliedY = 0;
        mode = Mode.Move;
        Cursor = new Cursor(StandardCursorType.SizeAll);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var b = B;
        if (b is null) return;
        var p = e.GetPosition(this);
        var w = World(p);
        switch (mode)
        {
            case Mode.Pan:
                b.ViewX -= (p.X - pressAt.X) / b.Zoom;
                b.ViewY -= (p.Y - pressAt.Y) / b.Zoom;
                pressAt = p;
                ViewChanged?.Invoke();
                break;
            case Mode.PendingKanban:
                if (Distance(p, pressAt) < 3) return;
                mode = Mode.KanbanDrag; pointerWorld = w;
                break;
            case Mode.KanbanDrag:
                pointerWorld = w;
                break;
            case Mode.PendingMove:
                if (Distance(p, pressAt) < 3) return;
                StartMove();
                goto case Mode.Move;
            case Mode.Move:
            {
                movedX += w.X - lastWorld.X; movedY += w.Y - lastWorld.Y;
                lastWorld = w;
                double tx = movedX, ty = movedY;
                guides = null;
                if (!noSnap && !e.KeyModifiers.HasFlag(KeyModifiers.Control) && !e.KeyModifiers.HasFlag(KeyModifiers.Meta))
                {
                    var view = new R(b.ViewX, b.ViewY, Bounds.Width / b.Zoom, Bounds.Height / b.Zoom);
                    var others = b.OnCanvas.Where(c => !c.IsArrow && c.Kind != CardKind.Stroke && !ed.Selection.Contains(c.Id) && !followers.Contains(c.Id) && c.ColumnId is null
                        && c.Intersects(view.X, view.Y, view.W, view.H)).Select(R.Of);
                    var s = Snap.Find(moveStart with { X = moveStart.X + tx, Y = moveStart.Y + ty }, others, Snap.Threshold / b.Zoom);
                    tx += s.DX; ty += s.DY;
                    if (s.VerticalGuides.Count + s.HorizontalGuides.Count > 0) guides = s;
                }
                ed.MoveSelection(tx - appliedX, ty - appliedY, followers);
                appliedX = tx; appliedY = ty;
                // Spalte unter dem Zeiger: Einfügelinie zeigen.
                dropColumn = ed.SelectedCards.Any(c => c.Kind is not (CardKind.Column or CardKind.Frame or CardKind.Stroke or CardKind.Arrow)) ? ed.ColumnAt(w.X, w.Y) : null;
                if (dropColumn != null) dropIndex = ColumnLayout.InsertionIndex(ed.Members(dropColumn).Where(m => !ed.Selection.Contains(m.Id)).ToList(), w.Y);
                break;
            }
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
                var (bw, bh) = (band.Width / b.Zoom, band.Height / b.Zoom);
                var ids = b.OnCanvas.Where(c => c.Kind == CardKind.Frame ? c.Inside(a.X, a.Y, bw, bh)
                    : c.IsArrow ? ed.ArrowEnds(c) is { } en && new R(a.X, a.Y, bw, bh).Contains((en.A.X + en.B.X) / 2, (en.A.Y + en.B.Y) / 2)
                    : c.Intersects(a.X, a.Y, bw, bh)).Select(c => c.Id);
                ed.Select(bandBase.Concat(ids));
                break;
            case Mode.ArrowDrag:
                pointerWorld = w;
                var t = ed.HitTest(w.X, w.Y, b.Zoom);
                arrowTarget = t is not null && t != arrowFrom && !t.IsArrow && t.Kind != CardKind.Stroke ? t : null;
                break;
            case Mode.Draw:
                var last = drawing[^1];
                if (Math.Abs(last.X - w.X) + Math.Abs(last.Y - w.Y) >= 1.2 / b.Zoom) drawing.Add((w.X, w.Y));
                break;
            case Mode.Erase:
                if (ed.Erase(w.X, w.Y, 6 / b.Zoom, checkpoint: !erased)) erased = true;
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
            : tool is Tool.Pen or Tool.Arrow ? StandardCursorType.Cross
            : tool == Tool.Eraser ? StandardCursorType.Cross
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
            case Mode.Move:
                if (dropColumn != null) ed.DropIntoColumn(dropColumn, dropIndex);
                ed.Commit(altDrag ? "Duplizieren" : "Verschieben");
                break;
            case Mode.Resize when resizeStarted: ed.Commit("Größe ändern"); break;
            case Mode.PendingMove when !additive && ed.Selection.Count > 1 && pressCard is not null:
                ed.Select(new[] { pressCard.Id }); break;
            case Mode.Pan: ViewChanged?.Invoke(); break;
            case Mode.ArrowDrag:
                if (arrowFrom != null && arrowTarget != null) ed.AddArrow(arrowFrom.Id, arrowTarget.Id);
                else if (arrowFrom != null) Notice?.Invoke("Lass den Pfeil auf einer anderen Karte los.");
                break;
            case Mode.Draw:
                if (drawing.Count > 0) ed.AddStroke(drawing.ToList(), PenName, PenColor);
                drawing.Clear();
                break;
            case Mode.KanbanDrag when kanbanCard != null:
                var kb = KanbanBoard.Parse(kanbanCard.Text);
                if (KanbanLayout.DropAt(kanbanCard, kb, pointerWorld.X, pointerWorld.Y) is { } to)
                    ed.MoveKanbanItem(kanbanCard, kanbanFrom.Lane, kanbanFrom.Index, to.Lane, to.Index);
                break;
        }
        mode = Mode.None;
        band = default;
        guides = null;
        resizeCard = pressCard = arrowFrom = arrowTarget = kanbanCard = dropColumn = null;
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

    // MARK: Ziehen und Ablegen von außen

#pragma warning disable CS0618 // Avalonia 11: IDataObject ist noch die Schnittstelle für Ziehen und Ablegen.
    void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.Data.Contains(DataFormats.Files) || e.Data.Contains(DataFormats.Text) || e.Data.Contains(InboxFormat)
            ? (e.Data.Contains(InboxFormat) ? DragDropEffects.Move : DragDropEffects.Copy) : DragDropEffects.None;
        e.Handled = true;
    }

    void OnDrop(object? sender, DragEventArgs e)
    {
        if (B is null) return;
        var w = World(e.GetPosition(this));
        if (e.Data.Contains(InboxFormat) && e.Data.Get(InboxFormat) is string id && Guid.TryParse(id, out var g)) InboxDropped?.Invoke(g, w);
        else if (e.Data.GetFiles() is { } files && files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList() is { Count: > 0 } paths) FilesDropped?.Invoke(paths, w);
        else if (e.Data.GetText() is { Length: > 0 } text) TextDropped?.Invoke(text, w);
        e.Handled = true;
    }
#pragma warning restore CS0618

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

    /// Karte sichtbar machen, ohne zu zoomen.
    public void Reveal(Card c)
    {
        if (B is null) return;
        var r = ScreenRect(c);
        if (r.X >= 60 && r.Y >= 0 && r.Right <= Bounds.Width && r.Bottom <= Bounds.Height) return;
        B.ViewX = c.X + c.W / 2 - Bounds.Width / 2 / B.Zoom;
        B.ViewY = c.Y + c.H / 2 - Bounds.Height / 2 / B.Zoom;
        ViewChanged?.Invoke(); InvalidateVisual();
    }

    /// Bildschirm-Rechteck für das Textfeld: Titelzeile bei Rahmen und Spalten, Textfläche bei Formen.
    public Rect EditorRect(Card c)
    {
        var r = ScreenRect(c);
        var z = B!.Zoom;
        return c.Kind switch
        {
            CardKind.Frame => new Rect(r.X, r.Y, Math.Min(r.Width, 320 * z), FrameGeometry.TitleHeight * z),
            CardKind.Column => new Rect(r.X, r.Y, r.Width, ColumnLayout.Header * z),
            _ => r,
        };
    }
}
