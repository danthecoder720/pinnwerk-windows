using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pinnwerk.Core;

/// Speichert alles in einer JSON-Datei. Schreiben ist atomar (erst Zwischendatei, dann Austausch),
/// die vorige Fassung bleibt als .bak erhalten. Eine kaputte Datei wird nie überschrieben,
/// sondern beiseitegelegt; geladen wird dann die Sicherung.
/// Bilder und Audio liegen im Ordner „Medien“ neben der Datei.
public sealed class Store
{
    public string Path { get; }
    public string BackupPath => Path + ".bak";
    public string Folder => System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!;
    public MediaStore Media { get; }
    /// Hinweis für die Oberfläche, wenn beim Laden etwas repariert werden musste.
    public string? LoadNotice { get; private set; }

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        WriteIndented = false,
    };

    public Store(string path)
    {
        Path = path;
        Media = new MediaStore(System.IO.Path.Combine(Folder, "Medien"));
    }

    /// Standardort: %APPDATA%\Pinnwerk\pinnwerk.json, überschreibbar mit PINNWERK_DATA (für Tests).
    public static string DefaultPath()
    {
        var env = Environment.GetEnvironmentVariable("PINNWERK_DATA");
        if (!string.IsNullOrWhiteSpace(env)) return env;
        return System.IO.Path.Combine(AppFolder(), "pinnwerk.json");
    }

    public static string AppFolder() =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Pinnwerk");

    public PinnwerkData Load(DateTime? now = null)
    {
        LoadNotice = null;
        var t = now ?? DateTime.UtcNow;
        if (!File.Exists(Path))
        {
            if (File.Exists(BackupPath) && TryRead(BackupPath, t, out var fromBackup))
            {
                LoadNotice = "Die Datei fehlte, Pinnwerk hat die Sicherung geladen.";
                return fromBackup!;
            }
            return new PinnwerkData();
        }
        if (TryRead(Path, t, out var data)) return data!;

        // Datei kaputt: beiseitelegen, nie überschreiben.
        var broken = $"{Path}.kaputt-{DateTime.Now:yyyyMMdd-HHmmss}";
        File.Copy(Path, broken, overwrite: false);
        if (File.Exists(BackupPath) && TryRead(BackupPath, t, out var backup))
        {
            LoadNotice = $"Die Datei war beschädigt. Pinnwerk hat die Sicherung geladen; die beschädigte Datei liegt unter {System.IO.Path.GetFileName(broken)}.";
            return backup!;
        }
        LoadNotice = $"Die Datei war beschädigt und es gab keine Sicherung. Sie liegt unter {System.IO.Path.GetFileName(broken)}.";
        return new PinnwerkData();
    }

    static bool TryRead(string path, DateTime now, out PinnwerkData? data)
    {
        try
        {
            data = JsonSerializer.Deserialize<PinnwerkData>(File.ReadAllText(path), Json);
            if (data is null) return false;
            Migrate(data, now);
            return true;
        }
        catch (Exception e) when (e is JsonException or IOException or NotSupportedException or InvalidOperationException)
        {
            data = null;
            return false;
        }
    }

    /// Ältere Fassungen auf den aktuellen Stand bringen und Unstimmigkeiten reparieren.
    /// Felder, die fehlen, haben schon Standardwerte. Es wird nichts gelöscht, was jemand noch braucht.
    public static void Migrate(PinnwerkData data, DateTime now)
    {
        data.Boards ??= new();
        data.Trash ??= new();
        data.Settings ??= new();
        data.Settings.PenColors ??= new();
        foreach (var b in data.Boards)
        {
            b.Cards ??= new();
            b.Name ??= "Board";
            b.Symbol ??= ""; b.Background ??= ""; b.BackgroundColor ??= ""; b.BackgroundImage ??= "";
            if (b.Zoom <= 0 || double.IsNaN(b.Zoom)) b.Zoom = 1;
            foreach (var c in b.Cards) FixCard(c);
        }
        foreach (var t in data.Trash) { t.Cards ??= new(); t.Boards ??= new(); }
        Repair(data);
        Trash.Purge(data, now);
        data.Version = PinnwerkData.CurrentVersion;
    }

    static void FixCard(Card c)
    {
        c.KindName ??= "text";
        c.Text ??= ""; c.Color ??= ""; c.Font ??= ""; c.ImageFile ??= ""; c.LinkUrl ??= ""; c.LinkTitle ??= "";
        c.AudioFile ??= ""; c.Artist ??= ""; c.Pen ??= ""; c.Swatch ??= ""; c.SwatchFormat ??= ""; c.Shape ??= "";
        if (c.Kind is CardKind.Arrow or CardKind.Stroke) return;
        if (c.W < 20 || double.IsNaN(c.W)) c.W = 40;
        if (c.H < 20 || double.IsNaN(c.H)) c.H = 30;
    }

    /// Jedes Unterboard hat genau eine Board-Karte im Eltern-Board; Pfeile ohne Karten und
    /// Spalten-Verweise ins Leere verschwinden.
    public static void Repair(PinnwerkData data)
    {
        var ids = data.Boards.Select(b => b.Id).ToHashSet();
        foreach (var b in data.Boards)
            if (b.ParentId is Guid p && (!ids.Contains(p) || p == b.Id)) b.ParentId = null;
        // Kreise in der Hierarchie auflösen.
        foreach (var b in data.Boards)
        {
            var seen = new HashSet<Guid> { b.Id };
            for (var p = data.Find(b.ParentId); p != null; p = data.Find(p.ParentId))
                if (!seen.Add(p.Id)) { b.ParentId = null; break; }
        }
        foreach (var b in data.Boards)
        {
            var cardIds = b.Cards.Select(c => c.Id).ToHashSet();
            b.Cards.RemoveAll(c => c.IsArrow && (c.FromCard is not Guid f || c.ToCard is not Guid t || !cardIds.Contains(f) || !cardIds.Contains(t) || f == t));
            var columns = b.Cards.Where(c => c.Kind == CardKind.Column).Select(c => c.Id).ToHashSet();
            foreach (var c in b.Cards)
                if (c.ColumnId is Guid col && (!columns.Contains(col) || c.Kind is CardKind.Column or CardKind.Arrow or CardKind.Frame or CardKind.Stroke)) c.ColumnId = null;
            // Doppelte Board-Karten für dasselbe Unterboard: nur die erste bleibt Board-Karte, die anderen werden Verknüpfungen.
            var seenTargets = new HashSet<Guid>();
            foreach (var c in b.Cards.Where(c => c.Kind == CardKind.Board))
            {
                if (c.TargetBoardId is not Guid t || data.Find(t)?.ParentId != b.Id || !seenTargets.Add(t)) c.Kind = CardKind.Shortcut;
            }
        }
        foreach (var child in data.Boards.Where(b => b.ParentId != null).ToList())
        {
            var parent = data.Find(child.ParentId)!;
            if (parent.Cards.Any(c => c.Kind == CardKind.Board && c.TargetBoardId == child.Id)) continue;
            var (w, h) = CardGeometry.BoardCard;
            var (x, y) = FreeSpot(parent, w, h);
            parent.Cards.Add(new Card { Kind = CardKind.Board, TargetBoardId = child.Id, X = x, Y = y, W = w, H = h, Z = NextZ(parent) });
        }
        foreach (var b in data.Boards)
            foreach (var col in b.Cards.Where(c => c.Kind == CardKind.Column).ToList())
                ColumnLayout.Apply(col, b.Cards.Where(c => c.ColumnId == col.Id && !c.InInbox).OrderBy(c => c.Order).ToList());
    }

    public static int NextZ(Board b) => b.Cards.Count == 0 ? 0 : b.Cards.Max(c => c.Z) + 1;

    /// Freier Platz rechts neben den vorhandenen Karten.
    public static (double X, double Y) FreeSpot(Board b, double w, double h)
    {
        var cards = b.OnCanvas.Where(c => !c.IsArrow).ToList();
        if (cards.Count == 0) return (40, 40);
        var right = cards.Max(c => c.X + c.W) + 40;
        var top = cards.Min(c => c.Y);
        var y = top;
        while (cards.Any(c => c.Intersects(right, y, w, h))) y += h + 24;
        return (Math.Round(right), Math.Round(y));
    }

    public void Save(PinnwerkData data)
    {
        Directory.CreateDirectory(Folder);
        var tmp = Path + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(fs, data, Json);
            fs.Flush(flushToDisk: true);
        }
        if (File.Exists(Path)) File.Replace(tmp, Path, BackupPath, ignoreMetadataErrors: true);
        else File.Move(tmp, Path);
    }

    public static string Serialize(PinnwerkData data) => JsonSerializer.Serialize(data, Json);
    public static PinnwerkData Deserialize(string json) => JsonSerializer.Deserialize<PinnwerkData>(json, Json)!;
}

/// Bilder und Audio als Dateien im Ordner „Medien“. Dateinamen sind eindeutig; nichts wird überschrieben.
public sealed class MediaStore
{
    public string Folder { get; }
    public MediaStore(string folder) { Folder = folder; }

    public static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" };
    public static readonly string[] AudioExtensions = { ".mp3", ".m4a", ".wav", ".aac", ".wma", ".flac", ".ogg" };
    public static bool IsImage(string path) => ImageExtensions.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant());
    public static bool IsAudio(string path) => AudioExtensions.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant());

    public string PathOf(string name) => System.IO.Path.Combine(Folder, System.IO.Path.GetFileName(name));
    public bool Exists(string name) => name.Length > 0 && File.Exists(PathOf(name));

    /// Kopiert eine Datei hinein und gibt den neuen Namen zurück.
    public string Import(string source)
    {
        Directory.CreateDirectory(Folder);
        var name = Guid.NewGuid().ToString("N") + System.IO.Path.GetExtension(source).ToLowerInvariant();
        File.Copy(source, PathOf(name), overwrite: false);
        return name;
    }

    public string Import(byte[] bytes, string extension)
    {
        Directory.CreateDirectory(Folder);
        var name = Guid.NewGuid().ToString("N") + extension.ToLowerInvariant();
        File.WriteAllBytes(PathOf(name), bytes);
        return name;
    }

    /// Alle Mediendateien, die Daten oder Papierkorb noch brauchen.
    public static HashSet<string> Referenced(PinnwerkData data)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Board(Board b)
        {
            if (b.BackgroundImage.Length > 0) set.Add(b.BackgroundImage);
            foreach (var c in b.Cards) Card(c);
        }
        void Card(Card c)
        {
            if (c.ImageFile.Length > 0) set.Add(c.ImageFile);
            if (c.AudioFile.Length > 0) set.Add(c.AudioFile);
        }
        foreach (var b in data.Boards) Board(b);
        foreach (var t in data.Trash) { foreach (var b in t.Boards) Board(b); foreach (var c in t.Cards) Card(c); }
        return set;
    }
}
