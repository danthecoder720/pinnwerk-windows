namespace Pinnwerk.Core;

/// Alle Änderungen an Boards und Karten laufen hier durch: so gibt es für alles Rückgängig
/// und die Oberfläche muss nur zeichnen. Rückgängig speichert vor jeder Änderung einen Schnappschuss.
public sealed partial class BoardEditor
{
    public PinnwerkData Data { get; private set; }
    public Board? Board { get; private set; }
    public HashSet<Guid> Selection { get; } = new();
    /// Uhr für Papierkorb und Fälligkeiten (Tests setzen sie fest).
    public Func<DateTime> Now { get; set; } = () => DateTime.Now;

    /// Wird nach jeder Änderung ausgelöst (speichern, neu zeichnen). Der Text ist der Name der Aktion.
    public event Action<string>? Changed;
    /// Auswahl oder aktuelles Board haben sich geändert (ohne Datenänderung).
    public event Action? SelectionChanged;

    readonly Stack<Snapshot> undo = new(), redo = new();
    const int UndoLimit = 200;
    record Snapshot(string Json, Guid? Board, Guid[] Selection, string Name);
    /// Endgültig gelöschte Papierkorb-Einträge kommen auch durch Rückgängig nicht wieder.
    readonly HashSet<Guid> purgedTrash = new();

    public string? UndoName => undo.Count > 0 ? undo.Peek().Name : null;
    public string? RedoName => redo.Count > 0 ? redo.Peek().Name : null;

    public BoardEditor(PinnwerkData data)
    {
        Data = data;
        Board = (data.LastBoardId is Guid id ? data.Find(id) : null) ?? data.Children(null).FirstOrDefault();
    }

    public IEnumerable<Card> SelectedCards => Board?.Cards.Where(c => Selection.Contains(c.Id)) ?? Enumerable.Empty<Card>();
    void Fire(string name) { Changed?.Invoke(name); }
    void FireSelection() => SelectionChanged?.Invoke();

    // MARK: Rückgängig

    /// Vor einer Änderung aufrufen. Bei Ziehen nur einmal zu Beginn.
    public void Checkpoint(string name)
    {
        undo.Push(new Snapshot(Store.Serialize(Data), Board?.Id, Selection.ToArray(), name));
        if (undo.Count > UndoLimit) Trim();
        redo.Clear();
    }

    void Trim()
    {
        var keep = undo.Take(UndoLimit).Reverse().ToList();
        undo.Clear();
        foreach (var s in keep) undo.Push(s);
    }

    public bool Undo() => Swap(undo, redo);
    public bool Redo() => Swap(redo, undo);
    /// Letzten Schritt verwerfen, ohne ihn zum Wiederholen anzubieten (z. B. leer gebliebene neue Karte).
    public bool Revert() => Swap(undo, null);

    bool Swap(Stack<Snapshot> from, Stack<Snapshot>? to)
    {
        if (from.Count == 0) return false;
        var s = from.Pop();
        to?.Push(new Snapshot(Store.Serialize(Data), Board?.Id, Selection.ToArray(), s.Name));
        // Ausschnitt (Scrollen, Zoom) und Einstellungen gehören nicht zum Rückgängig.
        var views = Data.Boards.ToDictionary(b => b.Id, b => (b.ViewX, b.ViewY, b.Zoom));
        var settings = Data.Settings;
        Data = Store.Deserialize(s.Json);
        Data.Settings = settings;
        Data.Trash.RemoveAll(t => purgedTrash.Contains(t.Id));
        foreach (var b in Data.Boards)
            if (views.TryGetValue(b.Id, out var v)) (b.ViewX, b.ViewY, b.Zoom) = v;
        Board = (s.Board is Guid id ? Data.Find(id) : null) ?? Data.Children(null).FirstOrDefault();
        Selection.Clear();
        foreach (var g in s.Selection) Selection.Add(g);
        Fire(s.Name);
        FireSelection();
        return true;
    }

    /// Nach einer Änderung (ohne neuen Schnappschuss) melden, z. B. am Ende eines Ziehens.
    public void Commit(string name) { if (Board != null) Relayout(Board); Fire(name); }

    /// Alle Daten ersetzen (Sicherung wiederherstellen). Mit Rückgängig.
    public void ReplaceData(PinnwerkData data)
    {
        Checkpoint("Sicherung wiederherstellen");
        data.Settings = Data.Settings;
        Data = data;
        Board = Data.Find(Data.LastBoardId) ?? Data.Children(null).FirstOrDefault();
        Selection.Clear();
        Fire("Sicherung wiederherstellen");
        FireSelection();
    }

    // MARK: Boards

    public void Open(Board board)
    {
        if (Board == board) return;
        Board = board;
        Data.LastBoardId = board.Id;
        Selection.Clear();
        FireSelection();
    }

    /// Neues Board; ein Unterboard bekommt seine Board-Karte im Eltern-Board.
    public Board CreateBoard(string name, Guid? parent = null, (double X, double Y)? at = null, bool open = true)
    {
        Checkpoint(parent is null ? "Neues Board" : "Neues Unterboard");
        var b = NewBoard(name, parent);
        if (Data.Find(parent) is Board p)
        {
            var (w, h) = CardGeometry.BoardCard;
            var (x, y) = at is { } a ? (Math.Round(a.X - w / 2), Math.Round(a.Y - h / 2)) : Store.FreeSpot(p, w, h);
            p.Cards.Add(new Card { Kind = CardKind.Board, TargetBoardId = b.Id, X = x, Y = y, W = w, H = h, Z = Store.NextZ(p) });
        }
        if (open) { Board = b; Data.LastBoardId = b.Id; Selection.Clear(); }
        Fire("Neues Board");
        FireSelection();
        return b;
    }

    Board NewBoard(string name, Guid? parent)
    {
        var colors = Palette.BoardColors;
        var b = new Board
        {
            Name = name,
            ParentId = parent,
            Order = Data.Boards.Where(x => x.ParentId == parent).Select(x => x.Order + 1).DefaultIfEmpty(0).Max(),
            Color = colors[Data.Boards.Count % colors.Length].Name,
        };
        Data.Boards.Add(b);
        return b;
    }

    /// Fertige Boards (Vorlage) einfügen und das erste öffnen.
    public Board AddBoards(List<Board> boards, string name = "Neues Board aus Vorlage")
    {
        Checkpoint(name);
        var top = boards[0];
        top.ParentId = null;
        top.Order = Data.Boards.Where(x => x.ParentId == null).Select(x => x.Order + 1).DefaultIfEmpty(0).Max();
        Data.Boards.AddRange(boards);
        Store.Repair(Data);
        Board = top; Data.LastBoardId = top.Id; Selection.Clear();
        Fire(name);
        FireSelection();
        return top;
    }

    public void RenameBoard(Board b, string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name == b.Name) return;
        Checkpoint("Board umbenennen");
        Data.Find(b.Id)!.Name = name;
        Fire("Board umbenennen");
    }

    public void SetBoardColor(Board b, string color)
    {
        Checkpoint("Board-Farbe");
        Data.Find(b.Id)!.Color = color;
        Fire("Board-Farbe");
    }

    public void SetBoardSymbol(Board b, string symbol)
    {
        Checkpoint("Board-Symbol");
        Data.Find(b.Id)!.Symbol = symbol;
        Fire("Board-Symbol");
    }

    /// Board unter seinen Geschwistern nach oben (-1) oder unten (+1) schieben.
    public void MoveBoard(Board b, int dir)
    {
        var live = Data.Find(b.Id)!;
        var sibs = Data.Children(live.ParentId).ToList();
        var i = sibs.IndexOf(live);
        var j = i + dir;
        if (i < 0 || j < 0 || j >= sibs.Count) return;
        Checkpoint("Reihenfolge ändern");
        (sibs[i], sibs[j]) = (sibs[j], sibs[i]);
        for (int k = 0; k < sibs.Count; k++) sibs[k].Order = k;
        Fire("Reihenfolge ändern");
    }

    public void SetBackground(string? pattern = null, string? color = null, string? image = null)
    {
        if (Board is null) return;
        Checkpoint("Hintergrund");
        if (pattern != null) Board.Background = pattern;
        if (color != null) Board.BackgroundColor = color;
        if (image != null) Board.BackgroundImage = image;
        Fire("Hintergrund");
    }

    /// Löscht ein Board samt Unterboards in den Papierkorb. Rückgängig holt alles zurück.
    public void DeleteBoard(Board b)
    {
        Checkpoint("Board löschen");
        var live = Data.Find(b.Id)!;
        var subtree = Data.Subtree(live);
        var ids = subtree.Select(x => x.Id).ToHashSet();
        Data.Trash.Insert(0, new TrashItem
        {
            Kind = "board", DeletedAt = DateTime.UtcNow, Title = live.Name, OriginName = live.Name,
            OriginBoard = live.ParentId, Boards = subtree, CardCount = subtree.Sum(x => x.Cards.Count(c => !c.IsArrow)),
        });
        Data.Boards.RemoveAll(x => ids.Contains(x.Id));
        if (Data.Find(live.ParentId) is Board parent) RemoveCards(parent, parent.Cards.Where(c => c.Kind == CardKind.Board && c.TargetBoardId == live.Id).Select(c => c.Id).ToHashSet());
        if (Board is not null && ids.Contains(Board.Id))
        {
            Board = Data.Find(live.ParentId) ?? Data.Children(null).FirstOrDefault();
            Data.LastBoardId = Board?.Id;
        }
        Selection.Clear();
        Fire("Board löschen");
        FireSelection();
    }

    /// Entfernt Karten samt ihren Pfeilen; Spalten-Mitglieder werden frei.
    static void RemoveCards(Board b, HashSet<Guid> ids)
    {
        b.Cards.RemoveAll(c => ids.Contains(c.Id) || (c.IsArrow && (ids.Contains(c.FromCard ?? Guid.Empty) || ids.Contains(c.ToCard ?? Guid.Empty))));
        foreach (var c in b.Cards) if (c.ColumnId is Guid col && ids.Contains(col)) c.ColumnId = null;
    }

    // MARK: Papierkorb

    public void RestoreTrash(TrashItem item)
    {
        var live = Data.Trash.FirstOrDefault(t => t.Id == item.Id);
        if (live is null) return;
        Checkpoint("Zurücklegen");
        Data.Trash.Remove(live);
        var have = Data.Boards.Select(b => b.Id).ToHashSet();
        if (live.Kind == "board")
        {
            var boards = live.Boards.Where(b => !have.Contains(b.Id)).ToList();
            if (boards.Count > 0 && Data.Find(boards[0].ParentId) is null) boards[0].ParentId = null;
            Data.Boards.AddRange(boards);
            Store.Repair(Data);
            if (boards.Count > 0) { Board = boards[0]; Data.LastBoardId = Board.Id; }
            Selection.Clear();
        }
        else
        {
            var target = Data.Find(live.OriginBoard) ?? Board;
            if (target is null) { target = NewBoard("Zurückgelegt", null); }
            foreach (var sb in live.Boards.Where(b => !have.Contains(b.Id)))
            {
                if (Data.Find(sb.ParentId) is null) sb.ParentId = target.Id;
                Data.Boards.Add(sb);
            }
            var existing = target.Cards.Select(c => c.Id).ToHashSet();
            var cards = live.Cards.Where(c => !existing.Contains(c.Id)).ToList();
            var z = Store.NextZ(target);
            foreach (var c in cards.OrderBy(c => c.Z)) c.Z = c.Kind == CardKind.Frame ? c.Z : z++;
            target.Cards.AddRange(cards);
            Store.Repair(Data);
            Board = target; Data.LastBoardId = target.Id;
            Selection.Clear();
            foreach (var c in cards.Where(c => !c.InInbox)) Selection.Add(c.Id);
        }
        Fire("Zurücklegen");
        FireSelection();
    }

    /// Endgültig löschen (ohne Rückgängig).
    public void DeleteTrashForever(TrashItem item)
    {
        purgedTrash.Add(item.Id);
        Data.Trash.RemoveAll(t => t.Id == item.Id);
        Fire("Endgültig löschen");
    }

    public void EmptyTrash()
    {
        foreach (var t in Data.Trash) purgedTrash.Add(t.Id);
        Data.Trash.Clear();
        Fire("Papierkorb leeren");
    }

    // MARK: Auswahl

    public void Select(IEnumerable<Guid> ids, bool add = false)
    {
        if (!add) Selection.Clear();
        foreach (var i in ids) Selection.Add(i);
        FireSelection();
    }

    public void Toggle(Guid id)
    {
        if (!Selection.Remove(id)) Selection.Add(id);
        FireSelection();
    }

    public void SelectAll() => Select(Board?.OnCanvas.Select(c => c.Id) ?? Enumerable.Empty<Guid>());
    public void ClearSelection() { if (Selection.Count == 0) return; Selection.Clear(); FireSelection(); }

    /// Oberste Karte an einem Weltpunkt. Pfeile und Striche mit Spielraum, Rahmen nur an Titel und Rand.
    public Card? HitTest(double x, double y, double zoom = 1)
    {
        if (Board is null) return null;
        var tol = ArrowGeometry.HitTolerance / Math.Max(zoom, 0.1);
        foreach (var c in Board.OnCanvas.OrderByDescending(c => c.Z).ThenByDescending(c => c.IsArrow))
        {
            switch (c.Kind)
            {
                case CardKind.Arrow:
                    if (ArrowEnds(c) is { } e && ArrowGeometry.DistanceToSegment(x, y, e.A.X, e.A.Y, e.B.X, e.B.Y) <= tol) return c;
                    break;
                case CardKind.Stroke:
                    if (c.Intersects(x - tol, y - tol, 2 * tol, 2 * tol) && Pens.Hits(c, x, y, tol)) return c;
                    break;
                case CardKind.Frame:
                    if (FrameGeometry.Grabs(c, x, y, zoom)) return c;
                    break;
                default:
                    if (c.Contains(x, y)) return c;
                    break;
            }
        }
        return null;
    }

    public ((double X, double Y) A, (double X, double Y) B)? ArrowEnds(Card arrow)
    {
        var b = Board?.Cards.Contains(arrow) == true ? Board : Data.BoardOf(arrow.Id);
        if (b?.Card(arrow.FromCard) is not Card f || b.Card(arrow.ToCard) is not Card t) return null;
        return ArrowGeometry.Endpoints(R.Of(f), R.Of(t));
    }

    /// Rahmen um alle Karten der Fläche (für „Alles zeigen“).
    public (double X, double Y, double W, double H)? Bounds()
    {
        var cards = Board?.OnCanvas.Where(c => !c.IsArrow).ToList();
        if (cards is null || cards.Count == 0) return null;
        var x0 = cards.Min(c => c.X); var y0 = cards.Min(c => c.Y);
        var x1 = cards.Max(c => c.X + c.W); var y1 = cards.Max(c => c.Y + c.H);
        return (x0, y0, x1 - x0, y1 - y0);
    }

    // MARK: Erinnerungen

    public sealed record Reminder(Board Board, Card Card, TaskItem Item);

    public List<Reminder> DueReminders()
    {
        var now = Now();
        var list = new List<Reminder>();
        foreach (var b in Data.Boards)
            foreach (var c in b.Cards.Where(c => c.Kind == CardKind.Tasks && c.Items != null))
                foreach (var i in c.Items!)
                    if (i.Remind && !i.Done && !i.Reminded && i.Due is DateTime d && d <= now) list.Add(new(b, c, i));
        return list;
    }

    public void MarkReminded(IEnumerable<Reminder> reminders)
    {
        foreach (var r in reminders) r.Item.Reminded = true;
        Fire("Erinnerung");
    }
}
