using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pinnwerk.Core;

/// Speichert alles in einer JSON-Datei. Schreiben ist atomar (erst Zwischendatei, dann Austausch),
/// die vorige Fassung bleibt als .bak erhalten. Eine kaputte Datei wird nie überschrieben,
/// sondern beiseitegelegt; geladen wird dann die Sicherung.
public sealed class Store
{
    public string Path { get; }
    public string BackupPath => Path + ".bak";
    /// Hinweis für die Oberfläche, wenn beim Laden etwas repariert werden musste.
    public string? LoadNotice { get; private set; }

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        WriteIndented = false,
    };

    public Store(string path) { Path = path; }

    /// Standardort: %APPDATA%\Pinnwerk\pinnwerk.json, überschreibbar mit PINNWERK_DATA (für Tests).
    public static string DefaultPath()
    {
        var env = Environment.GetEnvironmentVariable("PINNWERK_DATA");
        if (!string.IsNullOrWhiteSpace(env)) return env;
        var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Pinnwerk");
        return System.IO.Path.Combine(dir, "pinnwerk.json");
    }

    public PinnwerkData Load()
    {
        LoadNotice = null;
        if (!File.Exists(Path))
        {
            if (File.Exists(BackupPath) && TryRead(BackupPath, out var fromBackup))
            {
                LoadNotice = "Die Datei fehlte, Pinnwerk hat die Sicherung geladen.";
                return fromBackup!;
            }
            return new PinnwerkData();
        }
        if (TryRead(Path, out var data)) return data!;

        // Datei kaputt: beiseitelegen, nie überschreiben.
        var broken = $"{Path}.kaputt-{DateTime.Now:yyyyMMdd-HHmmss}";
        File.Copy(Path, broken, overwrite: false);
        if (File.Exists(BackupPath) && TryRead(BackupPath, out var backup))
        {
            LoadNotice = $"Die Datei war beschädigt. Pinnwerk hat die Sicherung geladen; die beschädigte Datei liegt unter {System.IO.Path.GetFileName(broken)}.";
            return backup!;
        }
        LoadNotice = $"Die Datei war beschädigt und es gab keine Sicherung. Sie liegt unter {System.IO.Path.GetFileName(broken)}.";
        return new PinnwerkData();
    }

    static bool TryRead(string path, out PinnwerkData? data)
    {
        try
        {
            data = JsonSerializer.Deserialize<PinnwerkData>(File.ReadAllText(path), Json);
            if (data is null) return false;
            Migrate(data);
            return true;
        }
        catch (Exception e) when (e is JsonException or IOException or NotSupportedException)
        {
            data = null;
            return false;
        }
    }

    /// Ältere Fassungen auf den aktuellen Stand bringen. Felder, die fehlen, haben schon Standardwerte.
    static void Migrate(PinnwerkData data)
    {
        foreach (var b in data.Boards)
        {
            b.Cards ??= new();
            if (b.Zoom <= 0 || double.IsNaN(b.Zoom)) b.Zoom = 1;
            foreach (var c in b.Cards)
            {
                c.Text ??= "";
                c.Color ??= "";
                if (c.W < 40) c.W = 40;
                if (c.H < 30) c.H = 30;
            }
        }
        data.Version = PinnwerkData.CurrentVersion;
    }

    public void Save(PinnwerkData data)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!);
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
