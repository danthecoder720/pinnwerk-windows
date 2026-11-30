namespace Pinnwerk.Core;

/// Beispieldaten für Testläufe und Bildschirmfotos (nur mit PINNWERK_SEED=1 und leerer Datei).
public static class SeedData
{
    public static PinnwerkData Create()
    {
        var d = new PinnwerkData();
        Board B(string name, string color, Guid? parent = null, int order = 0)
        {
            var b = new Board { Name = name, Color = color, ParentId = parent, Order = order, ViewX = -40, ViewY = -20 };
            d.Boards.Add(b);
            return b;
        }
        var reise = B("Reiseideen", "blue", order: 0);
        var norwegen = B("Norwegen", "indigo", reise.Id);
        B("Bergen", "pink", norwegen.Id);
        B("Küche", "orange", order: 1);
        B("Lesestoff", "purple", order: 2);
        B("Ideen für das Gartenhaus", "green", order: 3);
        var see = B("Wochenende am See", "red", order: 4);
        B("Hütte streichen", "blue", order: 5);

        int z = 0;
        Card C(Board b, CardKind k, double x, double y, double w, double h, string text, string color = "")
        {
            var c = new Card { Kind = k, X = x, Y = y, W = w, H = h, Text = text, Color = color, Z = z++ };
            b.Cards.Add(c);
            return c;
        }
        C(see, CardKind.Note, 60, 40, 180, 120, "Idee\nWochenende am See, Zelt und Kanu mitnehmen", "sand");
        C(see, CardKind.Note, 300, 50, 170, 100, "Wetter prüfen: Samstag sonnig, Sonntag Regen", "sky");
        C(see, CardKind.Note, 520, 60, 160, 90, "Playlist für die Fahrt", "lavender");
        C(see, CardKind.Note, 300, 210, 170, 100, "Anna fragen, ob sie mitkommt", "coral");
        C(see, CardKind.Note, 520, 200, 160, 100, "Brot, Käse und Erdbeeren vom Markt", "rose");
        C(see, CardKind.Text, 60, 200, 200, 120, "Packliste\n· Schlafsack\n· Gaskocher\n· Taschenlampe");
        C(see, CardKind.Note, 60, 360, 220, 90, "Zeltplatz am Seeufer reservieren", "sage");
        C(see, CardKind.Text, 320, 360, 260, 90, "Abfahrt Samstag 8 Uhr, Treffpunkt am Bahnhof");

        C(reise, CardKind.Text, 40, 40, 240, 100, "Sommer in Norwegen: Fjorde, Bergen, Lofoten");
        C(reise, CardKind.Note, 320, 40, 180, 110, "Budget: 1.200 € pro Person", "sand");
        d.LastBoardId = see.Id;
        return d;
    }
}
