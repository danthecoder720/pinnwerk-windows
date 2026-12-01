using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;
using Pinnwerk.Core;

namespace Pinnwerk.App;

/// Bilder aus dem Medienordner, verkleinert geladen und zwischengespeichert.
sealed class ImageCache
{
    readonly MediaStore media;
    readonly Dictionary<string, Bitmap?> cache = new();
    public ImageCache(MediaStore media) { this.media = media; }

    public string PathOf(string name) => media.PathOf(name);

    public Bitmap? Get(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (cache.TryGetValue(name, out var b)) return b;
        Bitmap? bmp = null;
        try
        {
            if (media.Exists(name))
            {
                using var s = File.OpenRead(media.PathOf(name));
                bmp = Bitmap.DecodeToWidth(s, 900, BitmapInterpolationMode.MediumQuality);
            }
        }
        catch (Exception) { bmp = null; }
        if (cache.Count > 300) cache.Clear();
        return cache[name] = bmp;
    }

    /// Bildgröße einer Datei (für das Seitenverhältnis neuer Bildkarten).
    public static (double W, double H) SizeOf(string path)
    {
        try { using var s = File.OpenRead(path); using var b = new Bitmap(s); return (b.PixelSize.Width, b.PixelSize.Height); }
        catch (Exception) { return (0, 0); }
    }

    public static bool IsReadableImage(string path) => SizeOf(path).W > 0;
}

/// Spielt Audiodateien ab. Unter Windows mit dem eingebauten MCI (winmm), sonst (nur Prüfläufe) mit afplay.
/// Es spielt immer nur eine Karte.
sealed class AudioPlayer : IDisposable
{
    public Guid? Card { get; private set; }
    public bool Playing { get; private set; }
    Process? fallback;
    const string Alias = "pinnwerk";

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int mciSendString(string command, System.Text.StringBuilder? buffer, int size, IntPtr callback);

    static string Mci(string cmd)
    {
        var sb = new System.Text.StringBuilder(128);
        var r = mciSendString(cmd, sb, sb.Capacity, IntPtr.Zero);
        return r == 0 ? sb.ToString() : "";
    }

    /// Startet oder hält an. Gibt false zurück, wenn die Datei nicht abgespielt werden kann.
    public bool Toggle(Guid card, string path)
    {
        if (Card == card)
        {
            if (Playing) Pause(); else Resume();
            return true;
        }
        Stop();
        if (!File.Exists(path)) return false;
        if (OperatingSystem.IsWindows())
        {
            if (mciSendString($"open \"{path}\" type mpegvideo alias {Alias}", null, 0, IntPtr.Zero) != 0) return false;
            Mci($"set {Alias} time format milliseconds");
            if (mciSendString($"play {Alias}", null, 0, IntPtr.Zero) != 0) { Mci($"close {Alias}"); return false; }
        }
        else
        {
            try { fallback = Process.Start(new ProcessStartInfo("afplay", $"\"{path}\"") { UseShellExecute = false }); }
            catch (Exception) { return false; }
        }
        Card = card; Playing = true;
        return true;
    }

    public void Pause()
    {
        if (!Playing) return;
        if (OperatingSystem.IsWindows()) Mci($"pause {Alias}");
        else { try { fallback?.Kill(); } catch { } fallback = null; Card = null; }
        Playing = false;
    }

    public void Resume()
    {
        if (Card is null || Playing) return;
        if (OperatingSystem.IsWindows()) Mci($"resume {Alias}");
        Playing = true;
    }

    public void Stop()
    {
        if (Card is null) return;
        if (OperatingSystem.IsWindows()) { Mci($"stop {Alias}"); Mci($"close {Alias}"); }
        else { try { fallback?.Kill(); } catch { } fallback = null; }
        Card = null; Playing = false;
    }

    /// Stelle und Länge in Sekunden (0, wenn unbekannt). Am Ende hält es von selbst an.
    public (double Position, double Length) Progress()
    {
        if (Card is null) return (0, 0);
        if (!OperatingSystem.IsWindows())
        {
            if (fallback is { HasExited: true }) { fallback = null; Card = null; Playing = false; }
            return (0, 0);
        }
        double.TryParse(Mci($"status {Alias} position"), out var pos);
        double.TryParse(Mci($"status {Alias} length"), out var len);
        if (Playing && Mci($"status {Alias} mode") == "stopped") { Stop(); return (0, 0); }
        return (pos / 1000, len / 1000);
    }

    public void Seek(double fraction)
    {
        if (Card is null || !OperatingSystem.IsWindows()) return;
        double.TryParse(Mci($"status {Alias} length"), out var len);
        if (len <= 0) return;
        Mci($"seek {Alias} to {(long)(len * Math.Clamp(fraction, 0, 1))}");
        Mci($"play {Alias}");
        Playing = true;
    }

    public static string Time(double seconds) => seconds <= 0 ? "0:00" : $"{(int)seconds / 60}:{(int)seconds % 60:D2}";

    public void Dispose() => Stop();
}
