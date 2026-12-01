namespace Pinnwerk.Core;

public sealed partial class BoardEditor
{
    int NextZ() => Board is null ? 0 : Store.NextZ(Board);

    void SelectOnly(IEnumerable<Card> cards)
    {
        Selection.Clear();
        foreach (var c in cards) Selection.Add(c.Id);
    }

    /// Neue Karte mit der Mitte bei (cx, cy). <paramref name="setup"/> füllt Inhalte vor dem Einfügen.
    public Card? AddCard(CardKind kind, double centerX, double centerY, string color = "", Action<Card>? setup = null, string? name = null)
    {
        if (Board is null) return null;
        name ??= kind == CardKind.Note ? "Neue Notiz" : "Neue " + Kinds.Title(kind);
        Checkpoint(name);
        var c = Make(kind, centerX, centerY, color, setup);
        Board.Cards.Add(c);
        Relayout(Board);
        SelectOnly(new[] { c });
        Fire(name);
        FireSelection();
        return c;
    }

    Card Make(CardKind kind, double cx, double cy, string color, Action<Card>? setup)
    {
        var c = new Card { Kind = kind, Color = kind == CardKind.Note && color.Length == 0 ? "sand" : color };
        switch (kind)
        {
            case CardKind.Tasks: c.Items = new(); break;
            case CardKind.Swatch: c.Swatch = SwatchColor.Default; break;
            case CardKind.Shape: c.Shape = "rectangle"; if (color.Length == 0) c.Color = "sky"; break;
            case CardKind.Table: c.Text = TableData.Standard; break;
            case CardKind.Timeline: c.Text = Timeline.Standard(Now()); break;
            case CardKind.Kanban: c.Text = KanbanBoard.Standard; break;
            case CardKind.Sticker: c.Text = "⭐"; break;
            case CardKind.Frame: if (color.Length == 0) c.Color = "sky"; c.Text = "Rahmen"; break;
        }
        setup?.Invoke(c);
        var (w, h) = CardGeometry.Default(kind, c.Shape);
        if (kind == CardKind.Kanban) (w, h) = KanbanLayout.Size(KanbanBoard.Parse(c.Text));
        if (kind == CardKind.Table) { var rows = TableData.Parse(c.Text); h = TableLayout.Height(rows.Count, TableData.HasSums(rows)); }
        if (kind == CardKind.Tasks) h = TaskLayout.Height(c.Items?.Count ?? 0);
        if (c.W == 200 && c.H == 120) { c.W = w; c.H = h; }
        c.X = Math.Round(cx - c.W / 2);
        c.Y = Math.Round(cy - c.H / 2);
        c.Z = kind == CardKind.Frame ? MinZ() - 1 : NextZ();
        // nicht genau auf eine andere Karte legen
        while (Board!.OnCanvas.Any(o => !o.IsArrow && Math.Abs(o.X - c.X) < 4 && Math.Abs(o.Y - c.Y) < 4)) { c.X += 24; c.Y += 24; }
        return c;
    }

    int MinZ() => Board is null || Board.Cards.Count == 0 ? 0 : Board.Cards.Min(c => c.Z);

    /// Neues Unterboard samt Board-Karte im aktuellen Board (das Unterboard wird nicht geöffnet).
    public Card? AddSubBoard(string name, double cx, double cy)
    {
        if (Board is null) return null;
        var parent = Board;
        var b = CreateBoard(name, parent.Id, (cx, cy), open: false);
        var card = parent.Cards.FirstOrDefault(c => c.Kind == CardKind.Board && c.TargetBoardId == b.Id);
        if (card != null) { SelectOnly(new[] { card }); FireSelection(); }
        return card;
    }

    public Card? AddShortcut(Guid target, double cx, double cy) =>
        AddCard(CardKind.Shortcut, cx, cy, setup: c => c.TargetBoardId = target, name: "Verknüpfung erstellen");

    public Card? AddImage(string file, double width, double height, double cx, double cy, string caption = "")
    {
        var w = CardGeometry.ImageWidth;
        var h = width > 0 ? Math.Max(40, Math.Round(w * height / width)) : 180;
        return AddCard(CardKind.Image, cx, cy, setup: c => { c.ImageFile = file; c.Text = caption; c.W = w; c.H = h; }, name: "Bild hinzufügen");
    }

    public Card? AddLink(string url, double cx, double cy, string title = "")
    {
        var spotify = SpotifyLink.Is(url);
        return AddCard(spotify ? CardKind.Audio : CardKind.Link, cx, cy, setup: c =>
        {
            c.LinkUrl = url; c.LinkTitle = title;
            if (spotify) { c.Text = title; (c.W, c.H) = CardGeometry.AudioCard; }
        }, name: "Link hinzufügen");
    }

    public Card? AddAudio(string file, string title, double cx, double cy) =>
        AddCard(CardKind.Audio, cx, cy, setup: c => { c.AudioFile = file; c.Text = title; }, name: "Audio hinzufügen");

    /// Strich aus Weltpunkten anlegen (ohne die Auswahl zu ändern).
    public Card? AddStroke(IReadOnlyList<(double X, double Y)> points, string pen, string color)
    {
        if (Board is null || points.Count == 0) return null;
        var kind = Pens.Of(pen);
        var pts = Pens.Simplify(points);
        var x0 = pts.Min(p => p.X); var y0 = pts.Min(p => p.Y);
        var x1 = pts.Max(p => p.X); var y1 = pts.Max(p => p.Y);
        var pad = kind.Width / 2;
        Checkpoint("Zeichnen");
        var c = new Card
        {
            Kind = CardKind.Stroke, Pen = kind.Name, Color = color, StrokeWidth = kind.Width,
            X = x0 - pad, Y = y0 - pad, W = x1 - x0 + 2 * pad, H = y1 - y0 + 2 * pad, Z = NextZ(),
            Points = pts.SelectMany(p => new[] { Math.Round(p.X - x0 + pad, 1), Math.Round(p.Y - y0 + pad, 1) }).ToList(),
        };
        Board.Cards.Add(c);
        Fire("Zeichnen");
        return c;
    }

    /// Radierer: ganze Striche unter dem Punkt löschen. Gibt zurück, ob etwas gelöscht wurde.
    public bool Erase(double x, double y, double tolerance, bool checkpoint)
    {
        if (Board is null) return false;
        var hits = Board.Cards.Where(c => c.Kind == CardKind.Stroke && !c.Locked && c.Intersects(x - tolerance - c.StrokeWidth, y - tolerance - c.StrokeWidth, 2 * (tolerance + c.StrokeWidth), 2 * (tolerance + c.StrokeWidth)) && Pens.Hits(c, x, y, tolerance)).ToList();
        if (hits.Count == 0) return false;
        if (checkpoint) Checkpoint("Radieren");
        foreach (var h in hits) Board.Cards.Remove(h);
        Selection.ExceptWith(hits.Select(h => h.Id));
        Fire("Radieren");
        return true;
    }

    /// Pfeil von Karte zu Karte; derselbe Pfeil entsteht nicht doppelt.
    public Card? AddArrow(Guid from, Guid to, string color = "", bool checkpoint = true)
    {
        if (Board is null || from == to) return null;
        if (Board.Card(from) is not Card f || Board.Card(to) is not Card t || f.IsArrow || t.IsArrow) return null;
        if (Board.Cards.Any(c => c.IsArrow && c.FromCard == from && c.ToCard == to)) return null;
        if (checkpoint) Checkpoint("Pfeil");
        var a = new Card { Kind = CardKind.Arrow, FromCard = from, ToCard = to, Color = color, W = 1, H = 1, Z = NextZ() };
        Board.Cards.Add(a);
        if (checkpoint) Fire("Pfeil");
        return a;
    }

    /// „Mit Pfeil verbinden“: ausgewählte Karten in Leserichtung.
    public int ConnectSelection()
    {
        var cards = SelectedCards.Where(c => !c.IsArrow && c.Kind != CardKind.Stroke).OrderBy(c => c.Y).ThenBy(c => c.X).ToList();
        if (cards.Count < 2) return 0;
        Checkpoint("Mit Pfeil verbinden");
        int n = 0;
        for (int i = 1; i < cards.Count; i++) if (AddArrow(cards[i - 1].Id, cards[i].Id, checkpoint: false) != null) n++;
        Fire("Mit Pfeil verbinden");
        return n;
    }

    public void ReverseArrows()
    {
        var arrows = SelectedCards.Where(c => c.IsArrow).ToList();
        if (arrows.Count == 0) return;
        Checkpoint("Richtung umkehren");
        foreach (var a in arrows) (a.FromCard, a.ToCard) = (a.ToCard, a.FromCard);
        Fire("Richtung umkehren");
    }

    // MARK: Löschen, Kopieren

    /// Karten, die mit der Auswahl gehen: Spalten nehmen ihre Karten mit, Pfeile zwischen den Karten kommen mit.
    List<Card> WithDependents(IEnumerable<Card> cards, bool arrowsTouching)
    {
        var set = cards.ToList();
        var ids = set.Select(c => c.Id).ToHashSet();
        foreach (var col in set.Where(c => c.Kind == CardKind.Column).ToList())
            foreach (var m in Board!.Cards.Where(c => c.ColumnId == col.Id && ids.Add(c.Id))) set.Add(m);
        foreach (var a in Board!.Cards.Where(c => c.IsArrow && !ids.Contains(c.Id)))
        {
            var f = ids.Contains(a.FromCard ?? Guid.Empty); var t = ids.Contains(a.ToCard ?? Guid.Empty);
            if (arrowsTouching ? f || t : f && t) { ids.Add(a.Id); set.Add(a); }
        }
        return set;
    }

    /// Löscht die Auswahl in den Papierkorb (fixierte Karten bleiben). Board-Karten nehmen ihr Unterboard mit.
    public int Delete()
    {
        if (Board is null) return 0;
        var chosen = SelectedCards.Where(c => !c.Locked).ToList();
        if (chosen.Count == 0) return 0;
        var all = WithDependents(chosen, arrowsTouching: true);
        var count = all.Count(c => !c.IsArrow);
        var name = count <= 1 ? (chosen.All(c => c.IsArrow) ? "Pfeil löschen" : "Karte löschen") : $"{count} Karten löschen";
        Checkpoint(name);
        var boards = new List<Board>();
        foreach (var bc in all.Where(c => c.Kind == CardKind.Board))
            if (Data.Find(bc.TargetBoardId) is Board sub && sub.ParentId == Board.Id)
                boards.AddRange(Data.Subtree(sub));
        var boardIds = boards.Select(b => b.Id).ToHashSet();
        Data.Boards.RemoveAll(b => boardIds.Contains(b.Id));
        var ids = all.Select(c => c.Id).ToHashSet();
        var snapshots = all.Select(c => c.Clone()).ToList();
        foreach (var s in snapshots) if (s.ColumnId is Guid col && !ids.Contains(col)) s.ColumnId = null;
        Data.Trash.Insert(0, new TrashItem
        {
            Kind = "cards", DeletedAt = DateTime.UtcNow, Title = Trash.Title(snapshots), OriginBoard = Board.Id,
            OriginName = Board.Name, CardCount = count, Cards = snapshots, Boards = boards,
        });
        RemoveCards(Board, ids);
        Selection.Clear();
        Relayout(Board);
        Fire(name);
        FireSelection();
        return count;
    }

    /// Kopien der Auswahl für die Zwischenablage (mit Spalten-Karten und Pfeilen dazwischen).
    public List<Card> CopySelection() => Board is null ? new() : WithDependents(SelectedCards, arrowsTouching: false).Select(c => c.Clone()).ToList();

    /// Fügt kopierte Karten ein, mit der Mitte bei (cx, cy). Board-Karten werden Verknüpfungen.
    public List<Card> Paste(IReadOnlyList<Card> cards, double cx, double cy, string name = "Einsetzen")
    {
        if (Board is null || cards.Count == 0) return new();
        Checkpoint(name);
        var copies = Copy.Cards(cards);
        var solid = copies.Where(c => !c.IsArrow).ToList();
        if (solid.Count > 0)
        {
            var x0 = solid.Min(c => c.X); var y0 = solid.Min(c => c.Y);
            var w = solid.Max(c => c.X + c.W) - x0; var h = solid.Max(c => c.Y + c.H) - y0;
            var dx = Math.Round(cx - w / 2 - x0); var dy = Math.Round(cy - h / 2 - y0);
            foreach (var c in solid) { c.X += dx; c.Y += dy; }
        }
        var z = NextZ();
        foreach (var c in copies.OrderBy(c => c.Z))
        {
            if (c.Kind == CardKind.Board) c.Kind = CardKind.Shortcut;
            c.Locked = false; c.InInbox = false;
            if (c.Kind != CardKind.Frame) c.Z = z++;
        }
        Board.Cards.AddRange(copies);
        Relayout(Board);
        SelectOnly(copies.Where(c => c.ColumnId is null || !copies.Any(o => o.Id == c.ColumnId)));
        Fire(name);
        FireSelection();
        return copies;
    }

    public void Duplicate()
    {
        if (Board is null || Selection.Count == 0) return;
        var src = CopySelection();
        var solid = src.Where(c => !c.IsArrow).ToList();
        if (solid.Count == 0) return;
        var cx = (solid.Min(c => c.X) + solid.Max(c => c.X + c.W)) / 2 + 24;
        var cy = (solid.Min(c => c.Y) + solid.Max(c => c.Y + c.H)) / 2 + 24;
        Paste(src, cx, cy, "Duplizieren");
    }

    /// Kopien an Ort und Stelle für ⌥-Ziehen (Strg+Alt auf Windows: Alt): Originale bleiben liegen, die Kopien werden ausgewählt.
    /// Ohne eigenen Schnappschuss: Aufrufer hat schon <see cref="Checkpoint"/> gesetzt.
    public void DuplicateInPlace()
    {
        if (Board is null) return;
        var copies = Copy.Cards(CopySelection());
        var z = NextZ();
        foreach (var c in copies.OrderBy(c => c.Z)) { if (c.Kind == CardKind.Board) c.Kind = CardKind.Shortcut; c.Locked = false; if (c.Kind != CardKind.Frame) c.Z = z++; }
        Board.Cards.AddRange(copies);
        SelectOnly(copies.Where(c => c.ColumnId is null || !copies.Any(o => o.Id == c.ColumnId)));
        FireSelection();
    }

    // MARK: Bewegen und Größe

    /// Karten, die beim Ziehen mitkommen: Mitglieder ausgewählter Rahmen.
    public HashSet<Guid> Followers()
    {
        var set = new HashSet<Guid>();
        if (Board is null) return set;
        foreach (var f in SelectedCards.Where(c => c.Kind == CardKind.Frame))
            foreach (var m in FrameGeometry.Members(f, Board.OnCanvas))
                if (!Selection.Contains(m.Id)) set.Add(m.Id);
        return set;
    }

    /// Verschieben ohne Schnappschuss (vorher <see cref="Checkpoint"/>, danach <see cref="Commit"/>).
    public void MoveSelection(double dx, double dy, ICollection<Guid>? followers = null)
    {
        if (Board is null) return;
        var moving = SelectedCards.Where(c => !c.Locked && !c.IsArrow).ToList();
        if (followers != null) moving.AddRange(Board.Cards.Where(c => followers.Contains(c.Id) && !c.Locked && !Selection.Contains(c.Id)));
        var movingColumns = moving.Where(c => c.Kind == CardKind.Column).Select(c => c.Id).ToHashSet();
        foreach (var c in moving)
        {
            if (c.ColumnId is Guid col && movingColumns.Contains(col)) continue;
            if (c.ColumnId is not null) continue;
            c.X += dx; c.Y += dy;
        }
        Relayout(Board);
    }

    /// Ausgewählte Karten verlassen ihre Spalte (beim Herausziehen); sie bleiben, wo sie sind.
    public void DetachFromColumns()
    {
        if (Board is null) return;
        foreach (var c in SelectedCards.Where(c => c.ColumnId is Guid col && !Selection.Contains(col) && !c.Locked)) c.ColumnId = null;
        Relayout(Board);
    }

    /// Spalte unter einem Weltpunkt (ohne die gezogenen Karten).
    public Card? ColumnAt(double x, double y) =>
        Board?.OnCanvas.Where(c => c.Kind == CardKind.Column && !Selection.Contains(c.Id) && c.Contains(x, y)).OrderByDescending(c => c.Z).FirstOrDefault();

    public List<Card> Members(Card column) =>
        Board?.Cards.Where(c => c.ColumnId == column.Id && !c.InInbox).OrderBy(c => c.Order).ToList() ?? new();

    /// Gezogene Karten in eine Spalte einfügen (im selben Schritt wie das Ziehen).
    public void DropIntoColumn(Card column, int index)
    {
        if (Board is null) return;
        var members = Members(column);
        var incoming = SelectedCards.Where(c => !c.IsArrow && c.Kind is not (CardKind.Column or CardKind.Frame or CardKind.Stroke) && !c.Locked)
            .OrderBy(c => c.Y).ToList();
        foreach (var c in incoming) members.Remove(c);
        index = Math.Clamp(index, 0, members.Count);
        members.InsertRange(index, incoming);
        foreach (var c in incoming) c.ColumnId = column.Id;
        var z = NextZ();
        foreach (var c in incoming) c.Z = z++;
        ColumnLayout.Apply(column, members);
        Relayout(Board);
    }

    /// Spalten neu legen (Lage der Karten, Höhe der Spalte).
    public void Relayout(Board b)
    {
        foreach (var col in b.Cards.Where(c => c.Kind == CardKind.Column))
            ColumnLayout.Apply(col, b.Cards.Where(c => c.ColumnId == col.Id && !c.InInbox).OrderBy(c => c.Order).ToList());
    }

    public void Resize(Card c, double w, double h)
    {
        if (c.Locked) return;
        var (minW, minH) = CardGeometry.Min(c);
        switch (c.Kind)
        {
            case CardKind.Tasks: case CardKind.Column:
                c.W = Math.Max(minW, Math.Round(w)); break;
            case CardKind.Sticker:
                var s = Math.Max(minW, Math.Round(Math.Max(w, h))); c.W = c.H = s; break;
            case CardKind.Image when c.W > 0:
                var ratio = c.H / c.W; c.W = Math.Max(minW, Math.Round(w)); c.H = Math.Max(minH, Math.Round(c.W * ratio)); break;
            case CardKind.Kanban:
                var (kw, kh) = KanbanLayout.Size(KanbanBoard.Parse(c.Text));
                c.W = Math.Max(Math.Min(kw, 200), Math.Round(w)); c.H = Math.Max(kh, Math.Round(h)); break;
            default:
                c.W = Math.Max(minW, Math.Round(w)); c.H = Math.Max(minH, Math.Round(h)); break;
        }
        if (Board != null) Relayout(Board);
    }

    // MARK: Inhalt

    Card? Live(Card c) => Board?.Cards.FirstOrDefault(x => x.Id == c.Id) ?? Data.Boards.SelectMany(b => b.Cards).FirstOrDefault(x => x.Id == c.Id);

    /// Text setzen; je nach Art wird daraus Aufgaben, Tabelle, Kanban … Die Karte wächst bei Bedarf auf <paramref name="minHeight"/>.
    /// Gibt false zurück, wenn eine Aufgabenliste dadurch leer wurde und gelöscht ist.
    public bool SetText(Card c, string text, double minHeight = 0)
    {
        var live = Live(c);
        if (live is null) return false;
        const string name = "Text ändern";
        switch (live.Kind)
        {
            case CardKind.Tasks:
            {
                var items = TaskList.Merge(live.Items ?? new(), text);
                if (items.Count == 0)
                {
                    Checkpoint("Aufgabenliste löschen");
                    Board?.Cards.Remove(live);
                    Selection.Remove(live.Id);
                    Fire("Aufgabenliste löschen"); FireSelection();
                    return false;
                }
                if (TaskList.Text(live.Items ?? new()) == TaskList.Text(items)) return true;
                Checkpoint(name);
                live.Items = items;
                live.H = TaskLayout.Height(items.Count);
                break;
            }
            case CardKind.Table:
            {
                if (live.Text == text) return true;
                Checkpoint(name);
                live.Text = text;
                var rows = TableData.Parse(text);
                live.H = TableLayout.Height(rows.Count, TableData.HasSums(rows));
                break;
            }
            case CardKind.Kanban:
            {
                var k = KanbanBoard.Parse(text);
                if (live.Text == k.Text) return true;
                Checkpoint(name);
                live.Text = k.Text;
                var (w, h) = KanbanLayout.Size(k);
                live.W = Math.Max(live.W, w); live.H = Math.Max(h, Math.Min(live.H, h));
                break;
            }
            case CardKind.Link:
                if (live.LinkTitle == text.Trim()) return true;
                Checkpoint("Titel ändern");
                live.LinkTitle = text.Trim();
                break;
            case CardKind.Column: case CardKind.Frame:
            {
                var t = text.Replace("\r", "").Split('\n')[0].Trim();
                if (live.Text == t) return true;
                Checkpoint("Titel ändern");
                live.Text = t;
                break;
            }
            default:
            {
                var grow = !live.Locked && minHeight > live.H;
                if (live.Text == text && !grow) return true;
                Checkpoint(name);
                live.Text = text;
                if (grow) live.H = Math.Ceiling(minHeight);
                break;
            }
        }
        if (Board != null) Relayout(Board);
        Fire(name);
        return true;
    }

    /// Farbe setzen. Bei Text und Notiz: "" macht eine Textkarte, eine Farbe eine Notiz.
    public void SetColor(string color)
    {
        if (Board is null || Selection.Count == 0) return;
        Checkpoint("Farbe ändern");
        foreach (var c in SelectedCards)
        {
            if (c.Kind == CardKind.Board || c.Kind == CardKind.Shortcut)
            {
                if (Data.Find(c.TargetBoardId) is Board tb && color.Length > 0)
                    tb.Color = color switch { "sand" => "orange", "sage" => "green", "sky" => "blue", "coral" => "red", "lavender" => "purple", "rose" => "pink", _ => tb.Color };
                continue;
            }
            c.Color = color;
            if (c.Kind is CardKind.Text or CardKind.Note) c.Kind = color.Length == 0 ? CardKind.Text : CardKind.Note;
        }
        Fire("Farbe ändern");
    }

    void Each(string name, Func<Card, bool> filter, Action<Card> change)
    {
        var cards = SelectedCards.Where(filter).ToList();
        if (cards.Count == 0) return;
        Checkpoint(name);
        foreach (var c in cards) change(c);
        if (Board != null) Relayout(Board);
        Fire(name);
    }

    public void SetFont(string font) => Each("Schriftart", c => Kinds.HasFont(c.Kind), c => c.Font = font);
    public void SetShape(string shape) => Each("Form ändern", c => c.Kind == CardKind.Shape, c => c.Shape = shape);
    public void SetSticker(string emoji) => Each("Sticker ändern", c => c.Kind == CardKind.Sticker, c => c.Text = emoji);
    public void SetSwatchFormat(string format) => Each("Farbformat", c => c.Kind == CardKind.Swatch, c => c.SwatchFormat = format);

    /// Farbwert setzen. <paramref name="merge"/>: schnelle Änderungen hintereinander (Farbwähler) sind ein Schritt.
    public bool SetSwatch(Card c, string value, bool merge = false)
    {
        var live = Live(c);
        if (live is null || SwatchColor.Parse(value) is not SwatchColor col) return false;
        if (live.Swatch == col.Hex) return true;
        if (!merge || UndoName != "Farbwert ändern") Checkpoint("Farbwert ändern");
        live.Swatch = col.Hex;
        Fire("Farbwert ändern");
        return true;
    }

    public void ToggleTask(Card c, int index)
    {
        var live = Live(c);
        if (live?.Items is not { } items || index < 0 || index >= items.Count) return;
        var name = items[index].Done ? "Aufgabe offen" : "Aufgabe erledigt";
        Checkpoint(name);
        items[index].Done = !items[index].Done;
        Fire(name);
    }

    public void SetTaskDue(Card c, int index, DateTime? due, bool remind)
    {
        var live = Live(c);
        if (live?.Items is not { } items || index < 0 || index >= items.Count) return;
        var i = items[index];
        if (i.Due == due && i.Remind == remind) return;
        Checkpoint("Fälligkeit");
        i.Due = due;
        i.Remind = due != null && remind;
        i.Reminded = false;
        Fire("Fälligkeit");
    }

    public bool MoveKanbanItem(Card c, int fromLane, int fromIndex, int toLane, int toIndex)
    {
        var live = Live(c);
        if (live is null) return false;
        var k = KanbanBoard.Parse(live.Text);
        var copy = KanbanBoard.Parse(live.Text);
        if (!copy.Move(fromLane, fromIndex, toLane, toIndex)) return false;
        Checkpoint("Aufgabe verschieben");
        live.Text = copy.Text;
        var (_, h) = KanbanLayout.Size(copy);
        live.H = Math.Max(live.H, h);
        Fire("Aufgabe verschieben");
        return k.Text != copy.Text;
    }

    /// Linkvorschau eintragen (ohne eigenen Schritt: gehört zum Hinzufügen des Links).
    public void SetLinkPreview(Guid cardId, string title, string imageFile)
    {
        var c = Data.Boards.SelectMany(b => b.Cards).FirstOrDefault(x => x.Id == cardId);
        if (c is null) return;
        if (c.LinkTitle.Length == 0 && title.Length > 0) c.LinkTitle = title;
        if (c.Kind == CardKind.Audio && c.Text.Length == 0 && title.Length > 0) c.Text = title;
        if (imageFile.Length > 0)
        {
            c.ImageFile = imageFile;
            if (c.Kind == CardKind.Link && c.ColumnId is null && c.W <= CardGeometry.LinkCard.W + 1 && c.H <= CardGeometry.LinkCard.H + 1)
                (c.W, c.H) = CardGeometry.LinkPreview;
        }
        if (Data.BoardOf(cardId) is Board b) Relayout(b);
        Fire("Linkvorschau");
    }

    public void ToggleLock()
    {
        if (Board is null || Selection.Count == 0) return;
        var lockAll = !SelectedCards.All(c => c.Locked);
        Checkpoint(lockAll ? "Fixieren" : "Lösen");
        foreach (var c in SelectedCards) c.Locked = lockAll;
        Fire(lockAll ? "Fixieren" : "Lösen");
    }

    /// Beim Ziehen nach vorne holen (ohne eigenen Schritt).
    public void BringToFront()
    {
        if (Board is null || Selection.Count == 0) return;
        var z = NextZ();
        foreach (var c in SelectedCards.Where(c => c.Kind != CardKind.Frame).OrderBy(c => c.Z)) c.Z = z++;
    }

    /// Anordnen: +1 nach vorne, -1 nach hinten, +2 ganz nach vorne, -2 ganz nach hinten.
    public void Reorder(int how)
    {
        if (Board is null || Selection.Count == 0) return;
        var name = how switch { 1 => "Nach vorne holen", -1 => "Nach hinten legen", 2 => "Ganz nach vorne", _ => "Ganz nach hinten" };
        Checkpoint(name);
        var order = Board.Cards.OrderBy(c => c.Z).ToList();
        var sel = order.Where(c => Selection.Contains(c.Id)).ToList();
        if (how == 2) { order.RemoveAll(sel.Contains); order.AddRange(sel); }
        else if (how == -2) { order.RemoveAll(sel.Contains); order.InsertRange(0, sel); }
        else
        {
            var idx = Enumerable.Range(0, order.Count).Where(i => Selection.Contains(order[i].Id)).ToList();
            if (how > 0) idx.Reverse();
            foreach (var i in idx)
            {
                var j = i + how;
                if (j < 0 || j >= order.Count || Selection.Contains(order[j].Id)) continue;
                (order[i], order[j]) = (order[j], order[i]);
            }
        }
        for (int i = 0; i < order.Count; i++) order[i].Z = i;
        Fire(name);
    }

    public void Arrange(ArrangeMode mode)
    {
        if (Board is null) return;
        var cards = SelectedCards.Where(c => !c.IsArrow && c.Kind != CardKind.Stroke && c.ColumnId is null && !c.Locked).ToList();
        if (cards.Count < 2) return;
        var name = global::Pinnwerk.Core.Arrange.Title(mode);
        Checkpoint(name);
        var followers = Followers();
        var spots = global::Pinnwerk.Core.Arrange.Layout(cards.Select(R.Of).ToList(), mode);
        for (int i = 0; i < cards.Count; i++)
        {
            var (dx, dy) = (spots[i].X - cards[i].X, spots[i].Y - cards[i].Y);
            if (cards[i].Kind == CardKind.Frame)
                foreach (var m in FrameGeometry.Members(cards[i], Board.OnCanvas).Where(m => followers.Contains(m.Id))) { m.X += dx; m.Y += dy; }
            cards[i].X = spots[i].X; cards[i].Y = spots[i].Y;
        }
        Relayout(Board);
        Fire(name);
    }

    /// Rahmen um die Auswahl, ganz hinten.
    public Card? AddFrame()
    {
        if (Board is null) return null;
        var cards = SelectedCards.Where(c => !c.IsArrow).ToList();
        var r = FrameGeometry.Enclosing(cards.Select(R.Of));
        if (cards.Count == 0) return AddCard(CardKind.Frame, r.CX, r.CY, name: "Neuer Rahmen");
        Checkpoint("Neuer Rahmen");
        var f = new Card { Kind = CardKind.Frame, Text = "Rahmen", Color = "sky", X = Math.Round(r.X), Y = Math.Round(r.Y), W = Math.Round(r.W), H = Math.Round(r.H), Z = MinZ() - 1 };
        Board.Cards.Add(f);
        SelectOnly(new[] { f });
        Fire("Neuer Rahmen");
        FireSelection();
        return f;
    }

    // MARK: Ablegen

    /// Auswahl in ein anderes Board legen. Gibt die Zahl der Karten zurück (0, wenn es nicht geht).
    public int MoveToBoard(Board target)
    {
        if (Board is null || target.Id == Board.Id) return 0;
        var chosen = SelectedCards.Where(c => !c.IsArrow).ToList();
        // Ein Board kann nicht in sich selbst oder in eines seiner Unterboards.
        foreach (var bc in chosen.Where(c => c.Kind == CardKind.Board))
            if (Data.Find(bc.TargetBoardId) is Board sub && Data.Subtree(sub).Any(b => b.Id == target.Id)) return 0;
        if (chosen.Count == 0) return 0;
        var all = WithDependents(chosen, arrowsTouching: false);
        var count = all.Count(c => !c.IsArrow);
        var name = "In Board legen";
        Checkpoint(name);
        var ids = all.Select(c => c.Id).ToHashSet();
        RemoveCards(Board, ids);
        var solid = all.Where(c => !c.IsArrow && c.ColumnId is null).ToList();
        if (solid.Count > 0)
        {
            var x0 = solid.Min(c => c.X); var y0 = solid.Min(c => c.Y);
            var (fx, fy) = Store.FreeSpot(target, solid.Max(c => c.X + c.W) - x0, solid.Max(c => c.Y + c.H) - y0);
            foreach (var c in all.Where(c => !c.IsArrow)) { c.X += fx - x0; c.Y += fy - y0; }
        }
        var z = Store.NextZ(target);
        foreach (var c in all.OrderBy(c => c.Z)) { c.InInbox = false; if (c.Kind != CardKind.Frame) c.Z = z++; }
        target.Cards.AddRange(all);
        foreach (var bc in all.Where(c => c.Kind == CardKind.Board))
            if (Data.Find(bc.TargetBoardId) is Board sub) sub.ParentId = target.Id;
        Relayout(target);
        Relayout(Board);
        Selection.Clear();
        Fire(name);
        FireSelection();
        return count;
    }

    public int MoveToInbox()
    {
        if (Board is null) return 0;
        var cards = SelectedCards.Where(c => !c.IsArrow && c.Kind is not (CardKind.Column or CardKind.Frame or CardKind.Stroke) && !c.Locked).ToList();
        if (cards.Count == 0) return 0;
        Checkpoint("In „Unsortiert“ legen");
        var order = Board.Inbox.Select(c => c.Order + 1).DefaultIfEmpty(0).Max();
        foreach (var c in cards.OrderBy(c => c.Y).ThenBy(c => c.X)) { c.InInbox = true; c.ColumnId = null; c.Order = order++; }
        Selection.Clear();
        Relayout(Board);
        Fire("In „Unsortiert“ legen");
        FireSelection();
        return cards.Count;
    }

    public void PlaceFromInbox(Card c, double cx, double cy)
    {
        if (Board?.Card(c.Id) is not Card live || !live.InInbox) return;
        Checkpoint("Auf die Fläche legen");
        live.InInbox = false;
        live.X = Math.Round(cx - live.W / 2); live.Y = Math.Round(cy - live.H / 2);
        live.Z = NextZ();
        SelectOnly(new[] { live });
        Fire("Auf die Fläche legen");
        FireSelection();
    }

    /// Karte ins Fach „Unsortiert“ eines Boards legen (Schnell-Notiz, Senden an).
    public Card AddToInbox(Board target, Card c)
    {
        Checkpoint("In „Unsortiert“ legen");
        c.InInbox = true;
        c.Order = target.Inbox.Select(x => x.Order + 1).DefaultIfEmpty(0).Max();
        c.Z = Store.NextZ(target);
        target.Cards.Add(c);
        Fire("In „Unsortiert“ legen");
        return c;
    }

    // MARK: Mindmap

    public Dictionary<Guid, List<Guid>> MindmapChildren()
    {
        var map = new Dictionary<Guid, List<Guid>>();
        if (Board is null) return map;
        foreach (var a in Board.OnCanvas.Where(c => c.IsArrow).OrderBy(c => Board.Card(c.ToCard)?.Y ?? 0))
        {
            if (a.FromCard is not Guid f || a.ToCard is not Guid t) continue;
            if (!map.TryGetValue(f, out var list)) map[f] = list = new();
            list.Add(t);
        }
        return map;
    }

    public Guid? MindmapParent(Guid id) => Board?.OnCanvas.FirstOrDefault(c => c.IsArrow && c.ToCard == id)?.FromCard;

    public Guid MindmapRoot(Guid id)
    {
        var seen = new HashSet<Guid> { id };
        while (MindmapParent(id) is Guid p && seen.Add(p)) id = p;
        return id;
    }

    /// Neue Kind-Karte (Tab) oder Geschwister-Karte (Return) mit Pfeil, gleich angeordnet.
    public Card? AddMindmapNode(Guid from, bool sibling)
    {
        if (Board?.Card(from) is not Card node) return null;
        var parentId = sibling ? MindmapParent(from) ?? from : from;
        var parent = Board.Card(parentId)!;
        var name = sibling ? "Geschwister-Karte" : "Kind-Karte";
        Checkpoint(name);
        var (w, h) = Mindmap.NodeSize;
        var color = parent.Kind == CardKind.Note ? parent.Color : "sky";
        var c = new Card { Kind = CardKind.Note, Color = color, W = w, H = h, X = parent.X + parent.W + Mindmap.HGap, Y = parent.Y, Z = NextZ() };
        Board.Cards.Add(c);
        var arrowColor = Board.OnCanvas.FirstOrDefault(a => a.IsArrow && a.FromCard == parentId)?.Color ?? color;
        Board.Cards.Add(new Card { Kind = CardKind.Arrow, FromCard = parentId, ToCard = c.Id, Color = arrowColor, W = 1, H = 1, Z = NextZ() });
        LayoutMindmap(MindmapRoot(parentId));
        SelectOnly(new[] { c });
        Fire(name);
        FireSelection();
        return c;
    }

    public void LayoutMindmap(Guid root)
    {
        if (Board?.Card(root) is not Card r) return;
        var kids = MindmapChildren();
        var sizes = Board.OnCanvas.Where(c => !c.IsArrow).ToDictionary(c => c.Id, c => (c.W, c.H));
        foreach (var (id, rect) in Mindmap.Layout(root, R.Of(r), kids, sizes))
            if (Board.Card(id) is Card c && !c.Locked && id != root) { c.X = rect.X; c.Y = rect.Y; }
    }
}
