using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pinnwerk.Core;

/// Alles, was gespeichert wird. Neue Felder bekommen immer einen Standardwert,
/// damit ältere Dateien weiter geladen werden (kein Datenverlust bei Modelländerungen).
public sealed class PinnwerkData
{
    /// 1: W1 (Text und Notizen). 2: alle Kartenarten, Papierkorb, Einstellungen, Board-Karten für Unterboards.
    public const int CurrentVersion = 2;
    public int Version { get; set; } = CurrentVersion;
    public List<Board> Boards { get; set; } = new();
    public Guid? LastBoardId { get; set; }
    public List<TrashItem> Trash { get; set; } = new();
    public AppSettings Settings { get; set; } = new();
    /// Felder aus einer neueren App-Fassung, die diese Fassung nicht kennt: bleiben beim Speichern erhalten.
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    public Board? Find(Guid id) => Boards.FirstOrDefault(b => b.Id == id);
    public Board? Find(Guid? id) => id is Guid g ? Find(g) : null;
    public IEnumerable<Board> Children(Guid? parent) =>
        Boards.Where(b => b.ParentId == parent).OrderBy(b => b.Order).ThenBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase);

    /// Ein Board und alle Unterboards darunter (das Board selbst zuerst).
    public List<Board> Subtree(Board root)
    {
        var list = new List<Board> { root };
        for (int i = 0; i < list.Count; i++) list.AddRange(Boards.Where(b => b.ParentId == list[i].Id && !list.Contains(b)));
        return list;
    }

    /// Board, auf dem eine Karte liegt.
    public Board? BoardOf(Guid cardId) => Boards.FirstOrDefault(b => b.Cards.Any(c => c.Id == cardId));
}

/// Einstellungen der App. Sie gehören nicht zum Rückgängig.
public sealed class AppSettings
{
    /// Ordner für die tägliche automatische Sicherung; leer = aus.
    public string BackupFolder { get; set; } = "";
    public DateTime? LastAutoBackup { get; set; }
    /// Globales Tastenkürzel Strg+Alt+N für die Schnell-Notiz.
    public bool QuickNote { get; set; } = true;
    public bool DetailsOpen { get; set; }
    /// Zuletzt gewählter Stift und die Farbe je Stift.
    public string Pen { get; set; } = "fineliner";
    public Dictionary<string, string> PenColors { get; set; } = new();
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

public sealed class Board
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Neues Board";
    public Guid? ParentId { get; set; }
    public int Order { get; set; }
    /// Farbe des Symbols in der Navigation (Name aus <see cref="Palette.BoardColors"/>).
    public string Color { get; set; } = "blue";
    /// Symbol des Boards (Name aus <see cref="BoardSymbols"/>), leer = Standard.
    public string Symbol { get; set; } = "";
    /// Hintergrund: Muster (dots, lines, grid, plain), Farbe (#RRGGBB oder leer) und Bild (Dateiname im Medienordner).
    public string Background { get; set; } = "";
    public string BackgroundColor { get; set; } = "";
    public string BackgroundImage { get; set; } = "";
    public List<Card> Cards { get; set; } = new();
    /// Ausschnitt der Fläche: Weltpunkt oben links und Zoom.
    public double ViewX { get; set; }
    public double ViewY { get; set; }
    public double Zoom { get; set; } = 1;
    public DateTime Created { get; set; } = DateTime.UtcNow;
    /// Felder aus einer neueren App-Fassung, die diese Fassung nicht kennt: bleiben beim Speichern erhalten.
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    /// Karten, die auf der Fläche liegen (nicht im Fach „Unsortiert“; Pfeile nur, wenn beide Enden da sind).
    [JsonIgnore] public IEnumerable<Card> OnCanvas => Cards.Where(c => !c.InInbox && (!c.IsArrow || (Card(c.FromCard) is { InInbox: false } && Card(c.ToCard) is { InInbox: false })));
    [JsonIgnore] public IEnumerable<Card> Inbox => Cards.Where(c => c.InInbox).OrderBy(c => c.Order);
    public Card? Card(Guid? id) => id is Guid g ? Cards.FirstOrDefault(c => c.Id == g) : null;
}

public enum CardKind { Text, Note, Image, Link, Board, Shortcut, Column, Arrow, Stroke, Audio, Tasks, Swatch, Sticker, Shape, Frame, Table, Timeline, Kanban }

public static class Kinds
{
    public static string Name(CardKind k) => JsonNamingPolicy.CamelCase.ConvertName(k.ToString());
    public static CardKind Parse(string? name) =>
        Enum.TryParse<CardKind>(name, ignoreCase: true, out var k) && Enum.IsDefined(k) && !int.TryParse(name, out _) ? k : CardKind.Text;
    public static bool Known(string? name) => Enum.TryParse<CardKind>(name, true, out var k) && Enum.IsDefined(k) && !int.TryParse(name, out _);

    public static string Title(CardKind k) => k switch
    {
        CardKind.Text => "Textkarte",
        CardKind.Note => "Notiz",
        CardKind.Image => "Bild",
        CardKind.Link => "Link",
        CardKind.Board => "Unterboard",
        CardKind.Shortcut => "Verknüpfung",
        CardKind.Column => "Spalte",
        CardKind.Arrow => "Pfeil",
        CardKind.Stroke => "Zeichnung",
        CardKind.Audio => "Audio",
        CardKind.Tasks => "Aufgabenliste",
        CardKind.Swatch => "Farbkarte",
        CardKind.Sticker => "Sticker",
        CardKind.Shape => "Form",
        CardKind.Frame => "Rahmen",
        CardKind.Table => "Tabelle",
        CardKind.Timeline => "Zeitstrahl",
        CardKind.Kanban => "Kanban",
        _ => "Karte",
    };

    /// Karten, deren Text man im Textfeld bearbeitet.
    public static bool HasText(CardKind k) => k is CardKind.Text or CardKind.Note or CardKind.Shape or CardKind.Frame
        or CardKind.Column or CardKind.Table or CardKind.Timeline or CardKind.Kanban or CardKind.Tasks or CardKind.Link
        or CardKind.Swatch or CardKind.Image or CardKind.Audio;

    /// Karten, für die die Schriftart gilt.
    public static bool HasFont(CardKind k) => k is CardKind.Text or CardKind.Note or CardKind.Shape or CardKind.Tasks;
}

public sealed class Card
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// Als Text gespeichert: Eine Kartenart aus einer neueren Fassung bleibt erhalten und wird hier wie Text gezeigt.
    [JsonPropertyName("kind")] public string KindName { get; set; } = "text";
    [JsonIgnore] public CardKind Kind { get => Kinds.Parse(KindName); set => KindName = Kinds.Name(value); }
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; } = 200;
    public double H { get; set; } = 120;
    public string Text { get; set; } = "";
    /// Leer = keine Farbe, sonst Name aus <see cref="Palette.NoteColors"/>.
    public string Color { get; set; } = "";
    public bool Locked { get; set; }
    public int Z { get; set; }

    /// Schriftart (hand, serif, mono); leer = System.
    public string Font { get; set; } = "";
    /// Spalte, in der die Karte liegt, und ihre Stelle dort (oder im Fach „Unsortiert“).
    public Guid? ColumnId { get; set; }
    public int Order { get; set; }
    public bool InInbox { get; set; }
    /// Bild (Bildkarte) oder Vorschaubild (Linkkarte): Dateiname im Medienordner.
    public string ImageFile { get; set; } = "";
    public string LinkUrl { get; set; } = "";
    public string LinkTitle { get; set; } = "";
    public string AudioFile { get; set; } = "";
    public string Artist { get; set; } = "";
    /// Board-Karte (Unterboard) und Verknüpfung: das Ziel-Board.
    public Guid? TargetBoardId { get; set; }
    /// Pfeil: von Karte zu Karte.
    public Guid? FromCard { get; set; }
    public Guid? ToCard { get; set; }
    /// Zeichnung: Punkte als x0,y0,x1,y1 … relativ zu X/Y (in Weltpunkten), dazu Stift und Breite.
    public List<double>? Points { get; set; }
    public string Pen { get; set; } = "";
    public double StrokeWidth { get; set; }
    public List<TaskItem>? Items { get; set; }
    /// Farbkarte: Farbwert (#RRGGBB) und gezeigtes Format (hex, rgb, hsl).
    public string Swatch { get; set; } = "";
    public string SwatchFormat { get; set; } = "";
    /// Form: circle, rectangle, cloud, bubble.
    public string Shape { get; set; } = "";
    /// Felder aus einer neueren App-Fassung, die diese Fassung nicht kennt: bleiben beim Speichern erhalten.
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    public Card Clone()
    {
        var c = (Card)MemberwiseClone();
        c.Points = Points?.ToList();
        c.Items = Items?.Select(i => i.Clone()).ToList();
        c.Extra = Extra is null ? null : new Dictionary<string, JsonElement>(Extra);
        return c;
    }

    public bool Contains(double x, double y) => x >= X && x <= X + W && y >= Y && y <= Y + H;
    public bool Intersects(double x, double y, double w, double h) => X < x + w && X + W > x && Y < y + h && Y + H > y;
    public bool Inside(double x, double y, double w, double h) => X >= x && Y >= y && X + W <= x + w && Y + H <= y + h;
    [JsonIgnore] public bool IsArrow => Kind == CardKind.Arrow;
    [JsonIgnore] public double CX => X + W / 2;
    [JsonIgnore] public double CY => Y + H / 2;
}

/// Eine Aufgabe in einer Aufgabenliste.
public sealed class TaskItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Text { get; set; } = "";
    public bool Done { get; set; }
    /// Fällig (Ortszeit) und ob Pinnwerk daran erinnert.
    public DateTime? Due { get; set; }
    public bool Remind { get; set; }
    /// Erinnerung wurde schon gezeigt.
    public bool Reminded { get; set; }
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    public TaskItem Clone() => new() { Id = Id, Text = Text, Done = Done, Due = Due, Remind = Remind, Reminded = Reminded, Extra = Extra };
}

/// Ein Eintrag im Papierkorb: gelöschte Karten oder ein Board samt Unterboards.
public sealed class TrashItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime DeletedAt { get; set; } = DateTime.UtcNow;
    /// "cards" oder "board".
    public string Kind { get; set; } = "cards";
    public string Title { get; set; } = "";
    public Guid? OriginBoard { get; set; }
    public string OriginName { get; set; } = "";
    public int CardCount { get; set; }
    public List<Board> Boards { get; set; } = new();
    public List<Card> Cards { get; set; } = new();
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// Farben wie in der Mac-App. Hell und dunkel getrennt, damit Notizen im Dunkelmodus gedämpft sind.
public static class Palette
{
    public sealed record NoteColor(string Name, string Title, uint Fill, uint Line, uint Ink, uint DarkFill, uint DarkLine, uint DarkInk, uint Strong);

    public static readonly NoteColor[] NoteColors =
    {
        new("sand", "Sand", 0xFCEED8, 0xEED6B2, 0x6E481E, 0x4A3F2B, 0x6A5A3C, 0xF6E2C2, 0xE0A040),
        new("sage", "Salbei", 0xE3F4EA, 0xBFE2CC, 0x1F5A3A, 0x263F33, 0x3B5D4C, 0xD3EEDD, 0x3C9A64),
        new("sky", "Himmel", 0xE8F1FC, 0xBAD2F0, 0x1E4078, 0x24344D, 0x3B5478, 0xD7E6FB, 0x3A7BD5),
        new("coral", "Koralle", 0xFBE8E2, 0xEFC8BB, 0x7A3420, 0x4D2F28, 0x6E463C, 0xF8D9CF, 0xE0623C),
        new("lavender", "Lavendel", 0xEEEAFB, 0xCFC6F0, 0x3E2F84, 0x352F4D, 0x524A73, 0xE3DDFA, 0x7A62D8),
        new("rose", "Rosé", 0xFBE6EE, 0xEEC4D3, 0x7A2747, 0x4A2B37, 0x6B4152, 0xF9DBE6, 0xD24C7E),
    };

    public static NoteColor? Note(string name) => NoteColors.FirstOrDefault(c => c.Name == name);

    public static readonly (string Name, uint Rgb)[] BoardColors =
    {
        ("blue", 0x2E7CD6), ("indigo", 0x5B6CD8), ("pink", 0xD2477A), ("orange", 0xC07A2C),
        ("purple", 0x7C5BD8), ("green", 0x2F9E62), ("red", 0xE0503C),
    };

    public static readonly Dictionary<string, string> BoardColorTitles = new()
    {
        ["blue"] = "Blau", ["indigo"] = "Indigo", ["pink"] = "Pink", ["orange"] = "Orange",
        ["purple"] = "Lila", ["green"] = "Grün", ["red"] = "Rot",
    };

    public static uint Board(string name) => BoardColors.FirstOrDefault(c => c.Name == name).Rgb is var v && v != 0 ? v : 0x2E7CD6;
}
