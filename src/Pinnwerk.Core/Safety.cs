using System.IO.Compression;
using System.Text.Json;

namespace Pinnwerk.Core;

/// Papierkorb: Gelöschte Karten und Boards bleiben 30 Tage lang erhalten.
public static class Trash
{
    public const int KeepDays = 30;

    public static void Purge(PinnwerkData data, DateTime now) =>
        data.Trash.RemoveAll(t => (now - t.DeletedAt).TotalDays > KeepDays);

    /// Kurzer Name für die Liste: die erste Textzeile, sonst die Kartenart.
    public static string Title(IEnumerable<Card> cards)
    {
        var ordered = cards.Where(c => !c.IsArrow).OrderBy(c => c.Y).ThenBy(c => c.X).ToList();
        foreach (var c in ordered)
        {
            var raw = c.Kind switch
            {
                CardKind.Link => LinkAddress.DisplayTitle(c),
                CardKind.Tasks => c.Items?.FirstOrDefault()?.Text ?? "",
                CardKind.Kanban => "",
                CardKind.Table => c.Text.Replace("\t", " · "),
                _ => c.Text,
            };
            var line = raw.Replace("\r", "").Split('\n').FirstOrDefault()?.Trim() ?? "";
            if (line.Length > 0) return line.Length > 60 ? line[..59] + "…" : line;
        }
        return ordered.Count > 0 ? Kinds.Title(ordered[0].Kind) : "Pfeil";
    }

    public static string Age(DateTime deletedUtc, DateTime nowUtc)
    {
        var days = (nowUtc.ToLocalTime().Date - deletedUtc.ToLocalTime().Date).Days;
        var left = KeepDays - (int)(nowUtc - deletedUtc).TotalDays;
        var when = days switch { 0 => "heute", 1 => "gestern", _ => $"vor {days} Tagen" };
        return $"gelöscht {when} · noch {Math.Max(0, left)} Tage";
    }
}

/// Sicherung als eine Datei (ZIP): pinnwerk.json und der Ordner „Medien“.
public static class Backup
{
    public const string Extension = "pinnwerk-backup";
    const string DataEntry = "pinnwerk.json";

    public static void Write(PinnwerkData data, MediaStore media, string target)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(target))!;
        Directory.CreateDirectory(dir);
        var tmp = target + ".tmp";
        if (File.Exists(tmp)) File.Delete(tmp);
        using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            var e = zip.CreateEntry(DataEntry, CompressionLevel.Optimal);
            using (var s = e.Open()) JsonSerializer.Serialize(s, data, Store.Json);
            foreach (var name in MediaStore.Referenced(data))
                if (media.Exists(name)) zip.CreateEntryFromFile(media.PathOf(name), "Medien/" + name, CompressionLevel.NoCompression);
        }
        if (File.Exists(target)) File.Replace(tmp, target, null, ignoreMetadataErrors: true);
        else File.Move(tmp, target);
    }

    /// Liest eine Sicherung. Mediendateien kommen in den Medienordner; vorhandene bleiben unverändert.
    public static PinnwerkData Read(string path, MediaStore media, DateTime now)
    {
        using var zip = ZipFile.OpenRead(path);
        var entry = zip.GetEntry(DataEntry) ?? throw new InvalidDataException("Diese Datei ist keine Pinnwerk-Sicherung.");
        PinnwerkData data;
        using (var s = entry.Open()) data = JsonSerializer.Deserialize<PinnwerkData>(s, Store.Json) ?? throw new InvalidDataException("Die Sicherung ist leer.");
        Directory.CreateDirectory(media.Folder);
        foreach (var e in zip.Entries.Where(e => e.FullName.StartsWith("Medien/") && e.Name.Length > 0))
        {
            var target = media.PathOf(e.Name);
            if (!File.Exists(target)) e.ExtractToFile(target);
        }
        Store.Migrate(data, now);
        return data;
    }
}

/// Automatische Sicherung: einmal am Tag in einen gewählten Ordner. Aufgeräumt werden nur Dateien
/// mit genau diesem Namensmuster; alles andere im Ordner bleibt unberührt.
public static class AutoBackup
{
    public const string Prefix = "Automatische Sicherung ";
    public const int Keep = 14;

    public static string FileName(DateTime localDate) => $"{Prefix}{localDate:yyyy-MM-dd}.{Backup.Extension}";

    public static DateTime? Day(string fileName)
    {
        var suffix = "." + Backup.Extension;
        if (!fileName.StartsWith(Prefix) || !fileName.EndsWith(suffix)) return null;
        var mid = fileName[Prefix.Length..^suffix.Length];
        return mid.Length == 10 && DateTime.TryParseExact(mid, "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var d) ? d : null;
    }

    public static bool IsDue(IEnumerable<string> existing, DateTime localNow) => !existing.Contains(FileName(localNow));

    public static List<string> Expired(IEnumerable<string> fileNames, int keep = Keep) =>
        fileNames.Select(n => (n, d: Day(n))).Where(x => x.d != null).OrderByDescending(x => x.d).Skip(Math.Max(1, keep)).Select(x => x.n).ToList();

    public enum Outcome { Written, NotDue, FolderMissing, Failed }

    /// Schreibt die heutige Sicherung, wenn sie fällig ist (oder <paramref name="force"/>).
    /// Den Ordner legt sie nur an, wenn sein übergeordneter Ordner da ist (externe Platte nicht angeschlossen: nichts passiert).
    public static (Outcome Result, string? Path) Run(PinnwerkData data, MediaStore media, string folder, DateTime localNow, bool force, Action<string> discard)
    {
        try
        {
            if (!Directory.Exists(folder))
            {
                var parent = Path.GetDirectoryName(Path.GetFullPath(folder));
                if (parent is null || !Directory.Exists(parent)) return (Outcome.FolderMissing, null);
                Directory.CreateDirectory(folder);
            }
            var names = Directory.GetFiles(folder).Select(Path.GetFileName).OfType<string>().ToList();
            if (!force && !IsDue(names, localNow)) return (Outcome.NotDue, null);
            var target = Path.Combine(folder, FileName(localNow));
            Backup.Write(data, media, target);
            names = Directory.GetFiles(folder).Select(Path.GetFileName).OfType<string>().ToList();
            foreach (var old in Expired(names)) discard(Path.Combine(folder, old));
            return (Outcome.Written, target);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (Outcome.Failed, null);
        }
    }

    /// Sicherungen im Ordner (auch selbst exportierte), die neuesten zuerst.
    public static List<(string Path, DateTime Date, long Size, bool Automatic)> Entries(string folder)
    {
        if (!Directory.Exists(folder)) return new();
        return Directory.GetFiles(folder, "*." + Backup.Extension)
            .Select(p => (p, File.GetLastWriteTime(p), new FileInfo(p).Length, Day(Path.GetFileName(p)) != null))
            .OrderByDescending(x => x.Item2).ToList();
    }
}
