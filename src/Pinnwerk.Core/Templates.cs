using System.IO.Compression;
using System.Text.Json;

namespace Pinnwerk.Core;

/// Vorlagen: fünf mitgelieferte und eigene (Datei „.pinnwerk-vorlage“ im Ordner „Vorlagen“).
public static class Templates
{
    public sealed record BuiltIn(string Id, string Title, string Description, string Symbol);

    public static readonly BuiltIn[] All =
    {
        new("travel", "Reiseplanung", "Vorbereitung, Zeitstrahl und Budget für eine Reise", "plane"),
        new("week", "Wochenplan", "Sieben Tage als Kanban, dazu Aufgaben und Notizen", "sun"),
        new("moodboard", "Moodboard", "Farben, Formen und Sticker für eine Stimmung", "heart"),
        new("project", "Projekt", "Ziel, Kanban, Meilensteine und Aufgaben", "briefcase"),
        new("mindmap", "Mindmap", "Ein Thema mit drei Gedanken, verbunden durch Pfeile", "bulb"),
    };

    public const string Extension = "pinnwerk-vorlage";

    /// Legt ein neues Board aus einer mitgelieferten Vorlage an (noch nicht in den Daten).
    public static Board Create(string id, DateTime now)
    {
        var t = All.First(x => x.Id == id);
        var b = new Board { Name = t.Title, Symbol = t.Symbol };
        int z = 0;
        Card Add(CardKind kind, double x, double y, double w, double h, string text = "", string color = "", Action<Card>? setup = null)
        {
            var c = new Card { Kind = kind, X = x, Y = y, W = w, H = h, Text = text, Color = color, Z = kind == CardKind.Frame ? -100 + z : z };
            z++;
            setup?.Invoke(c);
            b.Cards.Add(c);
            return c;
        }
        List<TaskItem> Tasks(IEnumerable<string> texts, int done = 0) => texts.Select((s, i) => new TaskItem { Text = s, Done = i < done }).ToList();
        string Day(int offset) => now.Date.AddDays(offset).ToString("d.M.yyyy");

        switch (id)
        {
            case "travel":
            {
                b.Color = "blue";
                Add(CardKind.Frame, 0, 0, 312, 296, "Vorbereitung", "sky");
                Add(CardKind.Tasks, 36, 52, TaskLayout.Width, TaskLayout.Height(5), setup: c => c.Items = Tasks(new[] { "Reisepass prüfen", "Unterkunft buchen", "Ladekabel", "Sonnencreme", "Reiseapotheke" }, 1));
                Add(CardKind.Timeline, 360, 0, 520, 180, $"{Day(14)} Abfahrt\n{Day(16)} Stadtführung\n{Day(19)} Wanderung\n{Day(24)} Rückreise");
                Add(CardKind.Table, 360, 212, 300, TableLayout.Height(4, true), "Was\tBetrag\nUnterkunft\t480 €\nAnreise\t120 €\nEssen\t250 €");
                Add(CardKind.Note, 692, 212, 188, 112, "Ideen für Ausflüge:\nAltstadt, Markt, Badesee", "sand");
                Add(CardKind.Note, 692, 340, 188, 64, "Wichtige Adressen", "sage");
                break;
            }
            case "week":
            {
                b.Color = "green";
                var plan = new KanbanBoard { Lanes = new[] { "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag", "Sonntag" }.Select(l => new KanbanBoard.Lane { Title = l }).ToList() };
                plan.Lanes[0].Items.Add("Wochenplanung");
                plan.Lanes[2].Items.Add("Sport");
                plan.Lanes[4].Items.Add("Einkaufen");
                plan.Lanes[5].Items.Add("Freunde treffen");
                var (w, h) = KanbanLayout.Size(plan);
                Add(CardKind.Kanban, 0, 0, w, h, plan.Text);
                Add(CardKind.Tasks, 0, h + 32, TaskLayout.Width, TaskLayout.Height(3), setup: c => c.Items = Tasks(new[] { "Rechnungen bezahlen", "Arzttermin vereinbaren", "Geburtstagsgeschenk" }));
                Add(CardKind.Note, TaskLayout.Width + 32, h + 32, 220, 96, "Notizen zur Woche", "sand");
                break;
            }
            case "moodboard":
            {
                b.Color = "pink";
                b.Background = "plain";
                Add(CardKind.Text, 0, 0, 260, 64, "Stimmung: warm, ruhig, natürlich");
                var hexes = new[] { "#E9C46A", "#F4A261", "#E76F51", "#2A9D8F" };
                for (int i = 0; i < hexes.Length; i++) { var hx = hexes[i]; Add(CardKind.Swatch, i * 140, 96, 120, 120, setup: c => c.Swatch = hx); }
                Add(CardKind.Shape, 0, 248, 200, 120, "Holz und Leinen", "sand", c => c.Shape = "cloud");
                Add(CardKind.Shape, 232, 248, 160, 160, "Licht", "sky", c => c.Shape = "circle");
                Add(CardKind.Sticker, 424, 264, 96, 96, "🌿");
                Add(CardKind.Sticker, 440, 368, 96, 96, "☕");
                Add(CardKind.Note, 0, 400, 200, 96, "Bilder hierher ziehen", "lavender");
                break;
            }
            case "project":
            {
                b.Color = "purple";
                var plan = KanbanBoard.Parse(KanbanBoard.Standard);
                plan.Lanes[0].Items.AddRange(new[] { "Ideen sammeln", "Entwurf" });
                plan.Lanes[1].Items.Add("Umsetzung");
                plan.Lanes[2].Items.Add("Start festlegen");
                var (w, h) = KanbanLayout.Size(plan);
                Add(CardKind.Note, 0, 0, w, 64, "Ziel: Was soll am Ende fertig sein?", "sand");
                Add(CardKind.Kanban, 0, 96, w, h, plan.Text);
                Add(CardKind.Timeline, w + 32, 96, 480, 180, $"{Day(7)} Entwurf fertig\n{Day(21)} Erste Version\n{Day(42)} Abschluss");
                Add(CardKind.Tasks, w + 32, 308, TaskLayout.Width, TaskLayout.Height(3), setup: c => c.Items = Tasks(new[] { "Beteiligte einladen", "Termine festlegen", "Material besorgen" }));
                break;
            }
            case "mindmap":
            {
                b.Color = "red";
                var (nw, nh) = Mindmap.NodeSize;
                var root = Add(CardKind.Note, 0, 0, nw, nh, "Thema", "sky");
                var kids = new List<Guid>();
                var sizes = new Dictionary<Guid, (double, double)> { [root.Id] = (nw, nh) };
                foreach (var text in new[] { "Erster Gedanke", "Zweiter Gedanke", "Dritter Gedanke" })
                {
                    var n = Add(CardKind.Note, 0, 0, nw, nh, text, "sky");
                    kids.Add(n.Id);
                    sizes[n.Id] = (nw, nh);
                    Add(CardKind.Arrow, 0, 0, 1, 1, "", "sky", a => { a.FromCard = root.Id; a.ToCard = n.Id; });
                }
                var layout = Mindmap.Layout(root.Id, new R(0, 0, nw, nh), new Dictionary<Guid, List<Guid>> { [root.Id] = kids }, sizes);
                foreach (var (cid, r) in layout) { var c = b.Card(cid)!; c.X = r.X; c.Y = r.Y; }
                break;
            }
        }
        FitView(b);
        return b;
    }

    /// Ausschnitt so, dass die Karten in ein kleines Fenster passen (etwa 1000 × 640 Punkte frei).
    public static void FitView(Board b)
    {
        var rects = b.Cards.Where(c => !c.IsArrow).Select(R.Of).ToList();
        if (rects.Count == 0) return;
        var all = rects.Skip(1).Aggregate(rects[0], (a, r) => a.Union(r));
        var fit = Math.Min(1, Math.Min(1000 / Math.Max(all.W, 1), 640 / Math.Max(all.H, 1)));
        b.Zoom = Math.Max(0.4, Math.Floor(fit * 20) / 20);
        b.ViewX = all.CX - 1000 / 2 / b.Zoom - 30;
        b.ViewY = all.CY - 680 / 2 / b.Zoom;
    }

    // MARK: Eigene Vorlagen

    public static string Folder(Store store) => Path.Combine(store.Folder, "Vorlagen");

    /// Sichert ein Board samt Unterboards als Vorlage. Gleicher Name bekommt eine Zahl.
    public static string Save(Board board, PinnwerkData data, Store store)
    {
        var folder = Folder(store);
        Directory.CreateDirectory(folder);
        var safe = string.Concat(board.Name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim();
        if (safe.Length == 0) safe = "Vorlage";
        var path = Path.Combine(folder, $"{safe}.{Extension}");
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{safe} {i}.{Extension}");

        var boards = data.Subtree(board).Select(b => JsonSerializer.Deserialize<Board>(JsonSerializer.Serialize(b, Store.Json), Store.Json)!).ToList();
        var ids = boards.Select(b => b.Id).ToHashSet();
        foreach (var b in boards)
        {
            b.Cards.RemoveAll(c => c.InInbox);
            b.Cards.RemoveAll(c => c.Kind == CardKind.Shortcut && c.TargetBoardId is Guid t && !ids.Contains(t));
            var cardIds = b.Cards.Select(c => c.Id).ToHashSet();
            b.Cards.RemoveAll(c => c.IsArrow && !(cardIds.Contains(c.FromCard ?? Guid.Empty) && cardIds.Contains(c.ToCard ?? Guid.Empty)));
        }
        boards[0].ParentId = null;
        var tmp = path + ".tmp";
        using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            var e = zip.CreateEntry("vorlage.json");
            using (var s = e.Open()) JsonSerializer.Serialize(s, boards, Store.Json);
            var media = new PinnwerkData { Boards = boards };
            foreach (var name in MediaStore.Referenced(media))
                if (store.Media.Exists(name)) zip.CreateEntryFromFile(store.Media.PathOf(name), "Medien/" + name);
        }
        File.Move(tmp, path);
        return path;
    }

    public static List<(string Path, string Title)> Own(Store store)
    {
        var folder = Folder(store);
        if (!Directory.Exists(folder)) return new();
        return Directory.GetFiles(folder, "*." + Extension).OrderBy(p => p, StringComparer.CurrentCultureIgnoreCase)
            .Select(p => (p, Path.GetFileNameWithoutExtension(p))).ToList();
    }

    /// Liest eine eigene Vorlage: Boards mit neuen IDs, das erste ist das Haupt-Board (ohne Eltern).
    public static List<Board> Load(string path, MediaStore media)
    {
        using var zip = ZipFile.OpenRead(path);
        var entry = zip.GetEntry("vorlage.json") ?? throw new InvalidDataException("Diese Datei ist keine Pinnwerk-Vorlage.");
        List<Board> boards;
        using (var s = entry.Open()) boards = JsonSerializer.Deserialize<List<Board>>(s, Store.Json) ?? new();
        if (boards.Count == 0) throw new InvalidDataException("Die Vorlage ist leer.");
        Directory.CreateDirectory(media.Folder);
        foreach (var e in zip.Entries.Where(e => e.FullName.StartsWith("Medien/") && e.Name.Length > 0))
            if (!File.Exists(media.PathOf(e.Name))) e.ExtractToFile(media.PathOf(e.Name));
        return Copy.Boards(boards);
    }
}

/// Kopien mit neuen IDs; Verweise zwischen den kopierten Dingen werden mitgenommen.
public static class Copy
{
    public static List<Board> Boards(List<Board> boards)
    {
        var map = boards.ToDictionary(b => b.Id, _ => Guid.NewGuid());
        var result = new List<Board>();
        foreach (var b in boards)
        {
            var nb = JsonSerializer.Deserialize<Board>(JsonSerializer.Serialize(b, Store.Json), Store.Json)!;
            nb.Id = map[b.Id];
            nb.ParentId = b.ParentId is Guid p && map.TryGetValue(p, out var np) ? np : null;
            nb.Created = DateTime.UtcNow;
            nb.Cards = Cards(nb.Cards, map);
            result.Add(nb);
        }
        return result;
    }

    /// Kopiert Karten. Pfeile kommen nur mit, wenn beide Enden mitkopiert werden; Spalten nehmen ihre Karten mit.
    public static List<Card> Cards(IEnumerable<Card> cards, IReadOnlyDictionary<Guid, Guid>? boardMap = null)
    {
        var list = cards.ToList();
        var map = list.ToDictionary(c => c.Id, _ => Guid.NewGuid());
        var result = new List<Card>();
        foreach (var c in list)
        {
            if (c.IsArrow && !(map.ContainsKey(c.FromCard ?? Guid.Empty) && map.ContainsKey(c.ToCard ?? Guid.Empty))) continue;
            var n = c.Clone();
            n.Id = map[c.Id];
            if (c.FromCard is Guid f && map.TryGetValue(f, out var nf)) n.FromCard = nf;
            if (c.ToCard is Guid t && map.TryGetValue(t, out var nt)) n.ToCard = nt;
            n.ColumnId = c.ColumnId is Guid col && map.TryGetValue(col, out var ncol) ? ncol : null;
            if (c.TargetBoardId is Guid tb && boardMap != null && boardMap.TryGetValue(tb, out var ntb)) n.TargetBoardId = ntb;
            n.Items?.ForEach(i => i.Id = Guid.NewGuid());
            result.Add(n);
        }
        return result;
    }
}
