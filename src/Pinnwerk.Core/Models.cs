using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pinnwerk.Core;

/// Alles, was gespeichert wird. Neue Felder bekommen immer einen Standardwert,
/// damit ältere Dateien weiter geladen werden (kein Datenverlust bei Modelländerungen).
public sealed class PinnwerkData
{
    public const int CurrentVersion = 1;
    public int Version { get; set; } = CurrentVersion;
    public List<Board> Boards { get; set; } = new();
    public Guid? LastBoardId { get; set; }
    /// Felder aus einer neueren App-Fassung, die diese Fassung nicht kennt: bleiben beim Speichern erhalten.
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    public Board? Find(Guid id) => Boards.FirstOrDefault(b => b.Id == id);
    public IEnumerable<Board> Children(Guid? parent) =>
        Boards.Where(b => b.ParentId == parent).OrderBy(b => b.Order).ThenBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase);
}

public sealed class Board
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Neues Board";
    public Guid? ParentId { get; set; }
    public int Order { get; set; }
    /// Farbe des Symbols in der Navigation (Name aus <see cref="Palette.BoardColors"/>).
    public string Color { get; set; } = "blue";
    public List<Card> Cards { get; set; } = new();
    /// Ausschnitt der Fläche: Weltpunkt oben links und Zoom.
    public double ViewX { get; set; }
    public double ViewY { get; set; }
    public double Zoom { get; set; } = 1;
    public DateTime Created { get; set; } = DateTime.UtcNow;
    /// Felder aus einer neueren App-Fassung, die diese Fassung nicht kennt: bleiben beim Speichern erhalten.
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

public enum CardKind { Text, Note }

public sealed class Card
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public CardKind Kind { get; set; } = CardKind.Text;
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; } = 200;
    public double H { get; set; } = 120;
    public string Text { get; set; } = "";
    /// Leer = keine Farbe (Textkarte), sonst Name aus <see cref="Palette.NoteColors"/>.
    public string Color { get; set; } = "";
    public bool Locked { get; set; }
    public int Z { get; set; }
    /// Felder aus einer neueren App-Fassung, die diese Fassung nicht kennt: bleiben beim Speichern erhalten.
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    public Card Clone() => (Card)MemberwiseClone();
    public bool Contains(double x, double y) => x >= X && x <= X + W && y >= Y && y <= Y + H;
    public bool Intersects(double x, double y, double w, double h) => X < x + w && X + W > x && Y < y + h && Y + H > y;
}

/// Farben wie in der Mac-App. Hell und dunkel getrennt, damit Notizen im Dunkelmodus gedämpft sind.
public static class Palette
{
    public sealed record NoteColor(string Name, string Title, uint Fill, uint Line, uint Ink, uint DarkFill, uint DarkLine, uint DarkInk);

    public static readonly NoteColor[] NoteColors =
    {
        new("sand", "Sand", 0xFCEED8, 0xEED6B2, 0x6E481E, 0x4A3F2B, 0x6A5A3C, 0xF6E2C2),
        new("sage", "Salbei", 0xE3F4EA, 0xBFE2CC, 0x1F5A3A, 0x263F33, 0x3B5D4C, 0xD3EEDD),
        new("sky", "Himmel", 0xE8F1FC, 0xBAD2F0, 0x1E4078, 0x24344D, 0x3B5478, 0xD7E6FB),
        new("coral", "Koralle", 0xFBE8E2, 0xEFC8BB, 0x7A3420, 0x4D2F28, 0x6E463C, 0xF8D9CF),
        new("lavender", "Lavendel", 0xEEEAFB, 0xCFC6F0, 0x3E2F84, 0x352F4D, 0x524A73, 0xE3DDFA),
        new("rose", "Rosé", 0xFBE6EE, 0xEEC4D3, 0x7A2747, 0x4A2B37, 0x6B4152, 0xF9DBE6),
    };

    public static NoteColor? Note(string name) => NoteColors.FirstOrDefault(c => c.Name == name);

    public static readonly (string Name, uint Rgb)[] BoardColors =
    {
        ("blue", 0x2E7CD6), ("indigo", 0x5B6CD8), ("pink", 0xD2477A), ("orange", 0xC07A2C),
        ("purple", 0x7C5BD8), ("green", 0x2F9E62), ("red", 0xE0503C),
    };

    public static uint Board(string name) => BoardColors.FirstOrDefault(c => c.Name == name).Rgb is var v && v != 0 ? v : 0x2E7CD6;
}
