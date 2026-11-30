namespace Pinnwerk.Core;

/// Alle Änderungen an Boards und Karten laufen hier durch: so gibt es für alles Rückgängig
/// und die Oberfläche muss nur zeichnen. Rückgängig speichert vor jeder Änderung einen Schnappschuss.
public sealed class BoardEditor
{
    public PinnwerkData Data { get; private set; }
    public Board? Board { get; private set; }
    public HashSet<Guid> Selection { get; } = new();

    /// Wird nach jeder Änderung ausgelöst (speichern, neu zeichnen). Der Text ist der Name der Aktion.
    public event Action<string>? Changed;
    /// Auswahl oder aktuelles Board haben sich geändert (ohne Datenänderung).
    public event Action? SelectionChanged;

    readonly Stack<Snapshot> undo = new(), redo = new();
    const int UndoLimit = 200;
    record Snapshot(string Json, Guid? Board, Guid[] Selection, string Name);

    public string? UndoName => undo.Count > 0 ? undo.Peek().Name : null;
    public string? RedoName => redo.Count > 0 ? redo.Peek().Name : null;

    public BoardEditor(PinnwerkData data)
    {
        Data = data;
        Board = (data.LastBoardId is Guid id ? data.Find(id) : null) ?? data.Children(null).FirstOrDefault();
    }

    public IEnumerable<Card> SelectedCards => Board?.Cards.Where(c => Selection.Contains(c.Id)) ?? Enumerable.Empty<Card>();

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
        // Der Ausschnitt (Scrollen, Zoom) gehört nicht zum Rückgängig: er bleibt, wie er gerade ist.
        var views = Data.Boards.ToDictionary(b => b.Id, b => (b.ViewX, b.ViewY, b.Zoom));
        Data = Store.Deserialize(s.Json);
        foreach (var b in Data.Boards)
            if (views.TryGetValue(b.Id, out var v)) (b.ViewX, b.ViewY, b.Zoom) = v;
        Board = (s.Board is Guid id ? Data.Find(id) : null) ?? Data.Children(null).FirstOrDefault();
        Selection.Clear();
        foreach (var g in s.Selection) Selection.Add(g);
        Changed?.Invoke(s.Name);
        SelectionChanged?.Invoke();
        return true;
    }

    /// Nach einer Änderung (ohne neuen Schnappschuss) melden, z. B. am Ende eines Ziehens.
    public void Commit(string name) => Changed?.Invoke(name);

    // MARK: Boards

    public void Open(Board board)
    {
        if (Board == board) return;
        Board = board;
        Data.LastBoardId = board.Id;
        Selection.Clear();
        SelectionChanged?.Invoke();
    }

    public Board CreateBoard(string name, Guid? parent = null)
    {
        Checkpoint("Neues Board");
        var colors = Palette.BoardColors;
        var b = new Board
        {
            Name = name,
            ParentId = parent,
            Order = Data.Boards.Count(x => x.ParentId == parent),
            Color = colors[Data.Boards.Count % colors.Length].Name,
        };
        Data.Boards.Add(b);
        Board = b;
        Data.LastBoardId = b.Id;
        Selection.Clear();
        Changed?.Invoke("Neues Board");
        SelectionChanged?.Invoke();
        return b;
    }

    public void RenameBoard(Board b, string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name == b.Name) return;
        Checkpoint("Board umbenennen");
        Data.Find(b.Id)!.Name = name;
        Changed?.Invoke("Board umbenennen");
    }

    /// Löscht ein Board samt Unterboards. Rückgängig holt alles zurück.
    public void DeleteBoard(Board b)
    {
        Checkpoint("Board löschen");
        var ids = new HashSet<Guid> { b.Id };
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (var x in Data.Boards)
                if (x.ParentId is Guid p && ids.Contains(p) && ids.Add(x.Id)) grew = true;
        }
        Data.Boards.RemoveAll(x => ids.Contains(x.Id));
        if (Board is not null && ids.Contains(Board.Id))
        {
            Board = (b.ParentId is Guid p ? Data.Find(p) : null) ?? Data.Children(null).FirstOrDefault();
            Data.LastBoardId = Board?.Id;
        }
        Selection.Clear();
        Changed?.Invoke("Board löschen");
        SelectionChanged?.Invoke();
    }

    // MARK: Karten

    int NextZ() => Board is null || Board.Cards.Count == 0 ? 0 : Board.Cards.Max(c => c.Z) + 1;

    public Card? AddCard(CardKind kind, double centerX, double centerY, string color = "")
    {
        if (Board is null) return null;
        var name = kind == CardKind.Note ? "Neue Notiz" : "Neue Textkarte";
        Checkpoint(name);
        var (w, h) = kind == CardKind.Note ? (180.0, 140.0) : (220.0, 90.0);
        var c = new Card
        {
            Kind = kind,
            X = Math.Round(centerX - w / 2),
            Y = Math.Round(centerY - h / 2),
            W = w,
            H = h,
            Color = kind == CardKind.Note ? (color.Length > 0 ? color : "sand") : "",
            Z = NextZ(),
        };
        // nicht genau auf eine andere Karte legen
        while (Board.Cards.Any(o => Math.Abs(o.X - c.X) < 4 && Math.Abs(o.Y - c.Y) < 4)) { c.X += 24; c.Y += 24; }
        Board.Cards.Add(c);
        Selection.Clear();
        Selection.Add(c.Id);
        Changed?.Invoke(name);
        SelectionChanged?.Invoke();
        return c;
    }

    public void Delete()
    {
        if (Board is null || Selection.Count == 0) return;
        var name = Selection.Count == 1 ? "Karte löschen" : $"{Selection.Count} Karten löschen";
        Checkpoint(name);
        Board.Cards.RemoveAll(c => Selection.Contains(c.Id));
        Selection.Clear();
        Changed?.Invoke(name);
        SelectionChanged?.Invoke();
    }

    public void Duplicate()
    {
        if (Board is null || Selection.Count == 0) return;
        Checkpoint("Duplizieren");
        var z = NextZ();
        var copies = SelectedCards.OrderBy(c => c.Z).Select(c =>
        {
            var d = c.Clone();
            d.Id = Guid.NewGuid();
            d.X += 24; d.Y += 24;
            d.Z = z++;
            d.Locked = false;
            return d;
        }).ToList();
        Board.Cards.AddRange(copies);
        Selection.Clear();
        foreach (var c in copies) Selection.Add(c.Id);
        Changed?.Invoke("Duplizieren");
        SelectionChanged?.Invoke();
    }

    /// Verschieben ohne Schnappschuss (vorher <see cref="Checkpoint"/>, danach <see cref="Commit"/>).
    public void MoveSelection(double dx, double dy)
    {
        foreach (var c in SelectedCards.Where(c => !c.Locked)) { c.X += dx; c.Y += dy; }
    }

    public void Resize(Card c, double w, double h)
    {
        if (c.Locked) return;
        c.W = Math.Max(c.Kind == CardKind.Note ? 100 : 80, Math.Round(w));
        c.H = Math.Max(48, Math.Round(h));
    }

    /// Text setzen; die Karte wächst bei Bedarf auf <paramref name="minHeight"/> (im selben Rückgängig-Schritt).
    public void SetText(Card c, string text, double minHeight = 0)
    {
        var live = Board?.Cards.FirstOrDefault(x => x.Id == c.Id);
        if (live is null) return;
        var grow = !live.Locked && minHeight > live.H;
        if (live.Text == text && !grow) return;
        Checkpoint("Text ändern");
        live.Text = text;
        if (grow) live.H = Math.Ceiling(minHeight);
        Changed?.Invoke("Text ändern");
    }

    /// Farbe setzen; "" macht aus einer Notiz eine Textkarte.
    public void SetColor(string color)
    {
        if (Board is null || Selection.Count == 0) return;
        Checkpoint("Farbe ändern");
        foreach (var c in SelectedCards)
        {
            c.Color = color;
            c.Kind = color.Length == 0 ? CardKind.Text : CardKind.Note;
        }
        Changed?.Invoke("Farbe ändern");
    }

    public void ToggleLock()
    {
        if (Board is null || Selection.Count == 0) return;
        var lockAll = !SelectedCards.All(c => c.Locked);
        Checkpoint(lockAll ? "Fixieren" : "Lösen");
        foreach (var c in SelectedCards) c.Locked = lockAll;
        Changed?.Invoke(lockAll ? "Fixieren" : "Lösen");
    }

    public void BringToFront()
    {
        if (Board is null || Selection.Count == 0) return;
        var z = NextZ();
        foreach (var c in SelectedCards.OrderBy(c => c.Z)) c.Z = z++;
    }

    // MARK: Auswahl

    public void Select(IEnumerable<Guid> ids, bool add = false)
    {
        if (!add) Selection.Clear();
        foreach (var i in ids) Selection.Add(i);
        SelectionChanged?.Invoke();
    }

    public void Toggle(Guid id)
    {
        if (!Selection.Remove(id)) Selection.Add(id);
        SelectionChanged?.Invoke();
    }

    public void SelectAll() => Select(Board?.Cards.Select(c => c.Id) ?? Enumerable.Empty<Guid>());
    public void ClearSelection() { if (Selection.Count == 0) return; Selection.Clear(); SelectionChanged?.Invoke(); }

    /// Oberste Karte an einem Weltpunkt.
    public Card? HitTest(double x, double y) =>
        Board?.Cards.Where(c => c.Contains(x, y)).OrderByDescending(c => c.Z).FirstOrDefault();

    /// Rahmen um alle Karten (für „Alles zeigen“).
    public (double X, double Y, double W, double H)? Bounds()
    {
        if (Board is null || Board.Cards.Count == 0) return null;
        var x0 = Board.Cards.Min(c => c.X); var y0 = Board.Cards.Min(c => c.Y);
        var x1 = Board.Cards.Max(c => c.X + c.W); var y1 = Board.Cards.Max(c => c.Y + c.H);
        return (x0, y0, x1 - x0, y1 - y0);
    }
}
