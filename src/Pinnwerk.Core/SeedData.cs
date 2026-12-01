namespace Pinnwerk.Core;

/// Beispieldaten für Testläufe und Bildschirmfotos (nur mit PINNWERK_SEED=1 und leerer Datei).
public static class SeedData
{
    public static PinnwerkData Create(DateTime? today = null)
    {
        var now = today ?? DateTime.Now;
        var d = new PinnwerkData();
        Board B(string name, string color, Guid? parent = null, int order = 0, string symbol = "")
        {
            var b = new Board { Name = name, Color = color, ParentId = parent, Order = order, ViewX = -100, ViewY = -40, Symbol = symbol };
            d.Boards.Add(b);
            return b;
        }
        var reise = B("Reiseideen", "blue", order: 0, symbol: "plane");
        var norwegen = B("Norwegen", "indigo", reise.Id);
        B("Bergen", "pink", norwegen.Id);
        var kueche = B("Küche", "orange", order: 1, symbol: "cup");
        B("Lesestoff", "purple", order: 2, symbol: "book");
        var garten = B("Ideen für das Gartenhaus", "green", order: 3, symbol: "leaf");
        var see = B("Wochenende am See", "red", order: 4, symbol: "sun");
        B("Hütte streichen", "blue", order: 5, symbol: "house");

        int z = 0;
        Card C(Board b, CardKind k, double x, double y, double w, double h, string text = "", string color = "", Action<Card>? setup = null)
        {
            var c = new Card { Kind = k, X = x, Y = y, W = w, H = h, Text = text, Color = color, Z = k == CardKind.Frame ? -100 + z++ : z++ };
            setup?.Invoke(c);
            b.Cards.Add(c);
            return c;
        }
        var idee = C(see, CardKind.Note, 60, 40, 180, 120, "Idee\nWochenende am See, Zelt und Kanu mitnehmen", "sand");
        var wetter = C(see, CardKind.Note, 300, 50, 170, 100, "Wetter prüfen: Samstag sonnig, Sonntag Regen", "sky");
        C(see, CardKind.Audio, 520, 56, 300, 84, "Playlist für die Fahrt", setup: c => { c.LinkUrl = "https://open.spotify.com/playlist/37i9dQZF1DX0XUsuxWHRQd"; c.Artist = "Spotify"; });
        C(see, CardKind.Note, 300, 210, 170, 100, "Anna fragen, ob sie mitkommt", "coral");
        C(see, CardKind.Tasks, 60, 200, 220, TaskLayout.Height(4), setup: c => c.Items = new()
        {
            new() { Text = "Schlafsack", Done = true }, new() { Text = "Gaskocher" },
            new() { Text = "Taschenlampe", Due = now.Date.AddHours(18), Remind = true },
            new() { Text = "Zeltplatz reservieren", Due = now.Date.AddDays(-1).AddHours(9) },
        });
        C(see, CardKind.Note, 520, 200, 160, 100, "Brot, Käse und Erdbeeren vom Markt", "rose");
        C(see, CardKind.Link, 60, 380, 240, 64, setup: c => { c.LinkUrl = "https://www.wetter.de"; c.LinkTitle = "Wettervorhersage"; });
        C(see, CardKind.Text, 320, 360, 260, 90, "Abfahrt Samstag 8 Uhr, Treffpunkt am Bahnhof");
        C(see, CardKind.Arrow, 0, 0, 1, 1, color: "sky", setup: c => { c.FromCard = idee.Id; c.ToCard = wetter.Id; });
        C(see, CardKind.Sticker, 620, 330, 80, 80, "🏕️");
        C(see, CardKind.Stroke, 600, 430, 160, 40, color: "coral", setup: c =>
        {
            c.Pen = "marker"; c.StrokeWidth = 6;
            c.Points = new() { 4, 30, 30, 10, 60, 28, 90, 8, 120, 26, 156, 6 };
        });
        see.Cards.Add(new Card { Kind = CardKind.Note, Color = "lavender", Text = "Sonnencreme nicht vergessen", W = 180, H = 80, InInbox = true, Order = 0 });
        see.Cards.Add(new Card { Kind = CardKind.Link, LinkUrl = "https://de.wikipedia.org/wiki/Kanu", LinkTitle = "Kanu – Wikipedia", W = 240, H = 64, InInbox = true, Order = 1 });

        C(reise, CardKind.Text, 40, 40, 240, 100, "Sommer in Norwegen: Fjorde, Bergen, Lofoten");
        C(reise, CardKind.Note, 320, 40, 180, 110, "Budget: 1.200 € pro Person", "sand");
        var col = C(reise, CardKind.Column, 40, 200, 260, 100, "Packliste");
        C(reise, CardKind.Note, 0, 0, 240, 60, "Regenjacke", "sky", c => { c.ColumnId = col.Id; c.Order = 0; });
        C(reise, CardKind.Text, 0, 0, 240, 60, "Wanderschuhe", setup: c => { c.ColumnId = col.Id; c.Order = 1; });
        C(reise, CardKind.Table, 340, 200, 300, TableLayout.Height(4, true), "Was\tBetrag\nFähre\t240 €\nHütte\t610 €\nMietwagen\t350 €");
        C(reise, CardKind.Timeline, 340, 380, 520, 180, $"{now.AddDays(30):d.M.yyyy} Flug nach Bergen\n{now.AddDays(33):d.M.yyyy} Fjordtour\n{now.AddDays(37):d.M.yyyy} Lofoten\n{now.AddDays(44):d.M.yyyy} Rückflug");

        // Gestaltung: Rahmen, Formen, Farbkarten, Kanban.
        garten.Background = "grid"; garten.BackgroundColor = "#EAF2FB";
        C(garten, CardKind.Frame, 20, 20, 520, 260, "Farben für außen", "sage");
        C(garten, CardKind.Swatch, 52, 76, 140, 160, "Salbeigrün", setup: c => c.Swatch = "#8FAE8B");
        C(garten, CardKind.Swatch, 212, 76, 140, 160, "Holz", setup: c => { c.Swatch = "#B07D4F"; c.SwatchFormat = "rgb"; });
        C(garten, CardKind.Shape, 372, 90, 140, 140, "Dach rot?", "coral", c => c.Shape = "circle");
        C(garten, CardKind.Shape, 580, 40, 220, 140, "Terrasse aus Lärche", "sand", c => c.Shape = "cloud");
        C(garten, CardKind.Shape, 580, 210, 220, 130, "Wer hilft am Samstag?", "lavender", c => c.Shape = "bubble");
        var kb = KanbanBoard.Parse("# Offen\nFundament\nDach decken\n# Läuft\nWände streichen\n# Fertig\nMaterial bestellen");
        var (kw, kh) = KanbanLayout.Size(kb);
        C(garten, CardKind.Kanban, 20, 320, kw, kh, kb.Text);
        C(garten, CardKind.Note, 580, 380, 200, 90, "Handschrift: Gartenparty im Juni!", "rose", c => c.Font = "hand");

        C(kueche, CardKind.Note, 40, 40, 200, 120, "Rezept: Zimtschnecken\nTeig über Nacht gehen lassen", "sand");
        Store.Repair(d);
        d.LastBoardId = see.Id;
        d.Trash.Add(new TrashItem
        {
            Kind = "cards", Title = "Alte Einkaufsliste", OriginBoard = kueche.Id, OriginName = kueche.Name, CardCount = 1,
            DeletedAt = DateTime.UtcNow.AddDays(-3),
            Cards = { new Card { Kind = CardKind.Note, Color = "sage", Text = "Alte Einkaufsliste\nMehl, Zucker, Hefe", X = 300, Y = 40, W = 180, H = 100 } },
        });
        return d;
    }
}
