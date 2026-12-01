using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Pinnwerk.Core;

// Inhalte der besonderen Karten: Aufgaben, Farben, Tabellen, Zeitstrahl, Kanban, Links, Einfügen.

public static class TaskList
{
    /// Beim Bearbeiten bleiben Häkchen und Fälligkeit an ihrer Aufgabe: erst gleicher Text, dann gleiche Stelle.
    public static List<TaskItem> Merge(IReadOnlyList<TaskItem> old, string text)
    {
        var lines = text.Replace("\r", "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var used = new HashSet<Guid>();
        var result = new List<TaskItem>();
        var pending = new List<(int Index, string Text)>();
        for (int i = 0; i < lines.Count; i++)
        {
            var same = old.FirstOrDefault(o => !used.Contains(o.Id) && o.Text == lines[i]);
            if (same != null) { used.Add(same.Id); result.Add(same.Clone()); }
            else { result.Add(null!); pending.Add((i, lines[i])); }
        }
        foreach (var (index, t) in pending)
        {
            // Geänderter Text: erst eine Aufgabe, deren Text der Anfang der neuen Zeile ist (oder umgekehrt), dann dieselbe Stelle.
            var atPlace = old.FirstOrDefault(o => !used.Contains(o.Id) && !lines.Contains(o.Text) && o.Text.Length > 0
                              && (t.StartsWith(o.Text, StringComparison.CurrentCultureIgnoreCase) || o.Text.StartsWith(t, StringComparison.CurrentCultureIgnoreCase)))
                          ?? (index < old.Count && !used.Contains(old[index].Id) && !lines.Contains(old[index].Text) ? old[index] : null);
            if (atPlace != null) { used.Add(atPlace.Id); var c = atPlace.Clone(); c.Text = t; result[index] = c; }
            else result[index] = new TaskItem { Text = t };
        }
        return result;
    }

    public static string Text(IEnumerable<TaskItem> items) => string.Join("\n", items.Select(i => i.Text));

    public static string Summary(IReadOnlyCollection<TaskItem> items) => $"{items.Count(i => i.Done)} von {items.Count} erledigt";

    public static DateTime DefaultDue(DateTime now) => now.Date.AddDays(1).AddHours(9);

    /// „Heute 09:00“, „Morgen 09:00“, „Gestern“, „Mo., 1. Dez.“.
    public static string DueText(DateTime due, DateTime now)
    {
        var de = CultureInfo.GetCultureInfo("de-DE");
        var days = (due.Date - now.Date).Days;
        return days switch
        {
            0 => $"Heute {due:HH:mm}",
            1 => $"Morgen {due:HH:mm}",
            -1 => "Gestern",
            _ => due.Year == now.Year ? due.ToString("ddd", de).TrimEnd('.') + "., " + due.ToString("d. MMM", de) : due.ToString("d. MMM yyyy", de),
        };
    }

    public static bool Overdue(TaskItem t, DateTime now) => !t.Done && t.Due is DateTime d && d < now;
}

/// Farbwert einer Farbkarte: liest #RRGGBB, rgb(…) und hsl(…).
public readonly record struct SwatchColor(byte R, byte G, byte B)
{
    public const string Default = "#4A90D9";

    public static SwatchColor? Parse(string? text)
    {
        var s = (text ?? "").Trim().ToLowerInvariant();
        if (s.Length == 0) return null;
        var hex = Regex.Match(s, "^#?([0-9a-f]{6}|[0-9a-f]{3})$");
        if (hex.Success)
        {
            var h = hex.Groups[1].Value;
            if (h.Length == 3) h = string.Concat(h.Select(c => $"{c}{c}"));
            return new SwatchColor(Convert.ToByte(h[..2], 16), Convert.ToByte(h[2..4], 16), Convert.ToByte(h[4..], 16));
        }
        var nums = Regex.Matches(s, @"-?\d+(\.\d+)?").Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();
        if (s.StartsWith("rgb") && nums.Count >= 3)
            return new SwatchColor(B8(nums[0]), B8(nums[1]), B8(nums[2]));
        if (s.StartsWith("hsl") && nums.Count >= 3)
            return FromHsl(nums[0], nums[1] / 100, nums[2] / 100);
        return null;
    }

    static byte B8(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);

    public static SwatchColor FromHsl(double h, double s, double l)
    {
        h = ((h % 360) + 360) % 360; s = Math.Clamp(s, 0, 1); l = Math.Clamp(l, 0, 1);
        var c = (1 - Math.Abs(2 * l - 1)) * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = l - c / 2;
        var (r, g, b) = h switch { < 60 => (c, x, 0.0), < 120 => (x, c, 0.0), < 180 => (0.0, c, x), < 240 => (0.0, x, c), < 300 => (x, 0.0, c), _ => (c, 0.0, x) };
        return new SwatchColor(B8((r + m) * 255), B8((g + m) * 255), B8((b + m) * 255));
    }

    public (double H, double S, double L) Hsl
    {
        get
        {
            double r = R / 255.0, g = G / 255.0, b = B / 255.0;
            var max = Math.Max(r, Math.Max(g, b)); var min = Math.Min(r, Math.Min(g, b));
            var l = (max + min) / 2; var d = max - min;
            if (d == 0) return (0, 0, l);
            var s = d / (1 - Math.Abs(2 * l - 1));
            double h = max == r ? 60 * (((g - b) / d) % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
            return ((h + 360) % 360, s, l);
        }
    }

    public string Hex => $"#{R:X2}{G:X2}{B:X2}";
    public uint Rgb => (uint)(R << 16 | G << 8 | B);

    public string Format(string format)
    {
        switch (format)
        {
            case "rgb": return $"rgb({R}, {G}, {B})";
            case "hsl":
                var (h, s, l) = Hsl;
                return $"hsl({Math.Round(h)}, {Math.Round(s * 100)}%, {Math.Round(l * 100)}%)";
            default: return Hex;
        }
    }

    /// Helle Farbe: dunkle Schrift darauf.
    public bool IsLight => 0.299 * R + 0.587 * G + 0.114 * B > 160;
}

/// Tabellen-Karte: Zellen getrennt durch Tab, | oder ;. Spalten mit Zahlen bekommen eine Summe.
public static class TableData
{
    public static List<List<string>> Parse(string text)
    {
        var lines = text.Replace("\r", "").Split('\n').Where(l => l.Trim().Length > 0).ToList();
        if (lines.Count == 0) return new();
        char sep = lines.Any(l => l.Contains('\t')) ? '\t' : lines.Any(l => l.Contains('|')) ? '|' : lines.Any(l => l.Contains(';')) ? ';' : '\t';
        var rows = lines.Select(l => l.Trim().Trim('|').Split(sep).Select(c => c.Trim()).ToList())
            .Where(r => !r.All(c => Regex.IsMatch(c, "^:?-{2,}:?$"))).ToList();
        var width = rows.Max(r => r.Count);
        foreach (var r in rows) while (r.Count < width) r.Add("");
        return rows;
    }

    /// Zahl aus „1.200,50 €“, „120 €“, „12.5“, „-3“. Sonst null.
    public static double? Number(string cell)
    {
        var s = Regex.Replace(cell.Trim(), @"[€$£%\s]|EUR|Euro", "", RegexOptions.IgnoreCase);
        if (s.Length == 0 || !Regex.IsMatch(s, @"^[+-]?[\d.,]+$")) return null;
        if (s.Contains(',')) s = s.Replace(".", "").Replace(',', '.');
        else if (Regex.IsMatch(s, @"^\d{1,3}(\.\d{3})+$")) s = s.Replace(".", "");
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    /// Summe je Spalte (ohne Kopfzeile); null, wenn die Spalte keine Zahlen hat.
    public static List<double?> Sums(List<List<string>> rows)
    {
        var result = new List<double?>();
        if (rows.Count < 2) return result;
        for (int c = 0; c < rows[0].Count; c++)
        {
            var cells = rows.Skip(1).Select(r => r[c]).Where(x => x.Length > 0).ToList();
            var nums = cells.Select(Number).ToList();
            result.Add(c > 0 && cells.Count > 0 && nums.All(n => n != null) ? nums.Sum() : null);
        }
        return result;
    }

    public static bool HasSums(List<List<string>> rows) => Sums(rows).Any(s => s != null);

    /// Summe im Stil der Spalte: deutsche Schreibweise, Einheit wie in den Zellen.
    public static string FormattedSum(double sum, IEnumerable<string> cells)
    {
        var list = cells.ToList();
        var unit = list.Any(c => c.Contains('€')) ? " €" : list.Any(c => c.Contains('%')) ? " %" : "";
        var decimals = list.Any(c => Regex.IsMatch(c, @"[.,]\d{1,2}\b(?!\d)") && !Regex.IsMatch(c, @"^\d{1,3}(\.\d{3})+\D*$")) ? 2 : 0;
        if (Math.Abs(sum - Math.Round(sum)) > 0.001) decimals = 2;
        return sum.ToString("N" + decimals, CultureInfo.GetCultureInfo("de-DE")) + unit;
    }

    public const string Standard = "Was\tBetrag\nZelt\t120\nKocher\t45";
}

/// Zeitstrahl-Karte: eine Zeile pro Eintrag, Datum am Anfang.
public static class Timeline
{
    public sealed record Entry(DateTime? Date, string Text);

    static readonly string[] Months = { "januar", "februar", "märz", "april", "mai", "juni", "juli", "august", "september", "oktober", "november", "dezember" };

    public static List<Entry> Parse(string text, DateTime now)
    {
        var list = new List<Entry>();
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            DateTime? date = null; var rest = line;
            Match m;
            if ((m = Regex.Match(line, @"^(\d{4})-(\d{1,2})-(\d{1,2})\b[:\s-]*")).Success)
                date = Make(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value));
            else if ((m = Regex.Match(line, @"^(\d{1,2})\.(\d{1,2})\.(\d{2,4})?(?=\s|$|:)[:\s-]*")).Success)
            {
                var y = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : now.Year;
                if (y < 100) y += 2000;
                date = Make(y, int.Parse(m.Groups[2].Value), int.Parse(m.Groups[1].Value));
            }
            else if ((m = Regex.Match(line, @"^(\d{1,2})\.\s*([A-Za-zÄÖÜäöü]+)\s*(\d{4})?[:\s-]*")).Success)
            {
                var mon = Array.FindIndex(Months, x => x.StartsWith(m.Groups[2].Value.ToLowerInvariant().TrimEnd('.')) && m.Groups[2].Value.Length >= 3);
                if (mon >= 0) date = Make(m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : now.Year, mon + 1, int.Parse(m.Groups[1].Value));
            }
            if (date != null) rest = line[m.Length..].Trim();
            list.Add(new Entry(date, rest.Length > 0 ? rest : line));
        }
        return list;
    }

    static DateTime? Make(int y, int mo, int d)
    {
        try { return new DateTime(y, mo, d); } catch (ArgumentOutOfRangeException) { return null; }
    }

    /// Lage jedes Eintrags auf der Linie (0 bis 1). Einträge ohne Datum liegen zwischen ihren Nachbarn.
    public static List<double> Positions(IReadOnlyList<Entry> entries)
    {
        var n = entries.Count;
        var pos = new double?[n];
        var dated = entries.Select((e, i) => (e, i)).Where(x => x.e.Date != null).ToList();
        if (dated.Count >= 2)
        {
            var min = dated.Min(x => x.e.Date!.Value); var max = dated.Max(x => x.e.Date!.Value);
            var span = Math.Max(1, (max - min).TotalDays);
            foreach (var (e, i) in dated) pos[i] = (e.Date!.Value - min).TotalDays / span;
        }
        else if (dated.Count == 1) pos[dated[0].i] = n == 1 ? 0.5 : (double)dated[0].i / (n - 1);
        if (dated.Count == 0) return Enumerable.Range(0, n).Select(i => n == 1 ? 0.5 : (double)i / (n - 1)).ToList();
        for (int i = 0; i < n; i++)
        {
            if (pos[i] != null) continue;
            int a = i - 1; while (a >= 0 && pos[a] == null) a--;
            int b = i + 1; while (b < n && pos[b] == null) b++;
            double pa = a >= 0 ? pos[a]!.Value : 0, pb = b < n ? pos[b]!.Value : 1;
            int ia = a >= 0 ? a : -1, ib = b < n ? b : n;
            pos[i] = pa + (pb - pa) * (i - ia) / (double)(ib - ia);
        }
        return pos.Select(p => Math.Clamp(p!.Value, 0, 1)).ToList();
    }

    public static string Label(DateTime d) => d.ToString("d. MMM", CultureInfo.GetCultureInfo("de-DE"));

    public static string Standard(DateTime now) =>
        $"{now.AddDays(7):d.M.yyyy} Start\n{now.AddDays(21):d.M.yyyy} Zwischenstand\n{now.AddDays(42):d.M.yyyy} Fertig";
}

/// Kanban-Karte: „# Spalte“ und darunter eine Aufgabe pro Zeile.
public sealed class KanbanBoard
{
    public sealed class Lane
    {
        public string Title { get; set; } = "";
        public List<string> Items { get; set; } = new();
    }

    public List<Lane> Lanes { get; set; } = new();
    public const string Standard = "# Offen\n# Läuft\n# Fertig";

    public static KanbanBoard Parse(string text)
    {
        var b = new KanbanBoard();
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith('#')) { b.Lanes.Add(new Lane { Title = line.TrimStart('#').Trim() }); continue; }
            if (b.Lanes.Count == 0) b.Lanes.Add(new Lane { Title = "Offen" });
            b.Lanes[^1].Items.Add(Regex.Replace(line, @"^([-*•·]|\[[ xX]\])\s+", ""));
        }
        if (b.Lanes.Count == 0) b.Lanes.AddRange(Parse(Standard).Lanes);
        return b;
    }

    public string Text
    {
        get
        {
            var sb = new StringBuilder();
            foreach (var l in Lanes)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append("# ").Append(l.Title);
                foreach (var i in l.Items) sb.Append('\n').Append(i);
            }
            return sb.ToString();
        }
    }

    public bool Move(int fromLane, int fromIndex, int toLane, int toIndex)
    {
        if (fromLane < 0 || fromLane >= Lanes.Count || toLane < 0 || toLane >= Lanes.Count) return false;
        var src = Lanes[fromLane].Items;
        if (fromIndex < 0 || fromIndex >= src.Count) return false;
        var item = src[fromIndex];
        src.RemoveAt(fromIndex);
        if (fromLane == toLane && toIndex > fromIndex) toIndex--;
        var dst = Lanes[toLane].Items;
        toIndex = Math.Clamp(toIndex, 0, dst.Count);
        if (fromLane == toLane && toIndex == fromIndex) { dst.Insert(toIndex, item); return false; }
        dst.Insert(toIndex, item);
        return true;
    }
}

/// Web-Adressen erkennen und anzeigen.
public static class LinkAddress
{
    /// Nur eine vollständige Adresse (http, https, mailto) ohne weiteren Text.
    public static Uri? Strict(string? text)
    {
        var s = (text ?? "").Trim();
        if (s.Length == 0 || s.Any(char.IsWhiteSpace)) return null;
        if (!Uri.TryCreate(s, UriKind.Absolute, out var u)) return null;
        if (u.Scheme is "http" or "https") return u.Host.Contains('.') || u.Host == "localhost" ? u : null;
        if (u.Scheme == "mailto") return s.Contains('@') ? u : null;
        if (u.Scheme == "spotify") return u;
        return null;
    }

    /// Großzügig: „www.beispiel.de“ und „beispiel.de/seite“ werden https-Adressen.
    public static Uri? Parse(string? text)
    {
        var s = (text ?? "").Trim();
        if (Strict(s) is Uri u) return u;
        if (s.Length == 0 || s.Any(char.IsWhiteSpace)) return null;
        if (s.Contains('@') && !s.Contains('/') && Regex.IsMatch(s, @"^[^@]+@[^@]+\.[a-z]{2,}$", RegexOptions.IgnoreCase))
            return new Uri("mailto:" + s);
        if (Regex.IsMatch(s, @"^([a-z0-9-]+\.)+[a-z]{2,}(/\S*)?$", RegexOptions.IgnoreCase)) return Strict("https://" + s);
        return null;
    }

    public static string Domain(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return url;
        if (u.Scheme == "mailto") return u.UserInfo.Length > 0 ? $"{u.UserInfo}@{u.Host}" : url[7..];
        if (u.Scheme == "spotify") return "Spotify";
        var h = u.Host;
        return h.StartsWith("www.") ? h[4..] : h;
    }

    public static string DisplayTitle(Card c) => c.LinkTitle.Trim().Length > 0 ? c.LinkTitle.Trim() : Domain(c.LinkUrl);
}

/// Spotify-Links (open.spotify.com oder spotify:) werden Spotify-Karten.
public static class SpotifyLink
{
    public static bool Is(string url) => Uri(url) != null;

    /// spotify:track:… aus einer Web-Adresse; null, wenn es kein Spotify-Inhalt ist.
    public static string? Uri(string url)
    {
        var s = url.Trim();
        var m = Regex.Match(s, @"^spotify:(track|album|playlist|episode|show|artist):([A-Za-z0-9]+)$");
        if (m.Success) return s;
        m = Regex.Match(s, @"^https?://open\.spotify\.com/(?:intl-[a-z-]+/)?(track|album|playlist|episode|show|artist)/([A-Za-z0-9]+)");
        return m.Success ? $"spotify:{m.Groups[1].Value}:{m.Groups[2].Value}" : null;
    }

    public static string Kind(string url) => Uri(url)?.Split(':')[1] switch
    {
        "track" => "Lied", "album" => "Album", "playlist" => "Playlist", "episode" => "Folge", "show" => "Podcast", "artist" => "Künstler", _ => "Spotify",
    };
}

/// Einfügen mit Verstand: aus eingefügtem Text wird die passende Karte.
public static class SmartPaste
{
    public enum Kind { Text, Links, Table, Tasks }
    public sealed record Result(Kind Kind, List<Uri> Links, List<TaskItem> Tasks, string Text);

    public static Result Classify(string text)
    {
        var t = text.Replace("\r", "").Trim('\n');
        var lines = t.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        if (lines.Count == 0) return new(Kind.Text, new(), new(), t);
        var links = lines.Select(LinkAddress.Strict).ToList();
        if (lines.Count <= 20 && links.All(l => l != null)) return new(Kind.Links, links!.ToList()!, new(), t);
        if (lines.Count >= 2 && lines.Count(l => l.Contains('\t')) >= 2 && t.Split('\n').Where(l => l.Trim().Length > 0).All(l => l.Contains('\t')))
            return new(Kind.Table, new(), new(), t);

        var bullet = new Regex(@"^(\[[ xX]\]|[-*•·–]|\d+[.)])\s+");
        if (lines.Count >= 2 && lines.Count <= 200)
        {
            var marked = lines.Count(l => bullet.IsMatch(l));
            var shortLines = lines.All(l => l.Length <= 60 && Regex.Matches(l, @"[.!?](\s|$)").Count <= 1);
            if (marked == lines.Count || (shortLines && marked == 0 && !lines.Any(l => l.EndsWith(':'))) || marked >= lines.Count - 1 && marked >= 2)
            {
                var items = lines.Select(l =>
                {
                    var done = Regex.IsMatch(l, @"^\[[xX]\]");
                    var m = bullet.Match(l);
                    var text = m.Success && (marked > 0) ? l[m.Length..].Trim() : l;
                    return new TaskItem { Text = text, Done = done };
                }).Where(i => i.Text.Length > 0).ToList();
                if (items.Count >= 2) return new(Kind.Tasks, new(), items, t);
            }
        }
        return new(Kind.Text, new(), new(), t);
    }
}

/// Stifte: Fineliner, Marker, Leuchtstift. Striche werden vereinfacht gespeichert.
public static class Pens
{
    public sealed record PenKind(string Name, string Title, double Width, double Opacity, string DefaultColor, string Help);
    public static readonly PenKind[] All =
    {
        new("fineliner", "Fineliner", 2, 1, "", "Fineliner: feine Linie zum Schreiben und Skizzieren (1)"),
        new("marker", "Marker", 6, 1, "coral", "Marker: kräftige Linie zum Hervorheben (2)"),
        new("highlighter", "Leuchtstift", 18, 0.4, "sand", "Leuchtstift: breite, durchscheinende Linie (3)"),
    };
    public static PenKind Of(string name) => All.FirstOrDefault(p => p.Name == name) ?? All[0];

    /// Ramer-Douglas-Peucker: entfernt Punkte, die kaum von der Linie abweichen.
    public static List<(double X, double Y)> Simplify(IReadOnlyList<(double X, double Y)> pts, double epsilon = 0.8)
    {
        if (pts.Count < 3) return pts.ToList();
        var keep = new bool[pts.Count];
        keep[0] = keep[^1] = true;
        var stack = new Stack<(int, int)>();
        stack.Push((0, pts.Count - 1));
        while (stack.Count > 0)
        {
            var (a, b) = stack.Pop();
            double max = 0; int idx = -1;
            for (int i = a + 1; i < b; i++)
            {
                var d = ArrowGeometry.DistanceToSegment(pts[i].X, pts[i].Y, pts[a].X, pts[a].Y, pts[b].X, pts[b].Y);
                if (d > max) { max = d; idx = i; }
            }
            if (idx >= 0 && max > epsilon) { keep[idx] = true; stack.Push((a, idx)); stack.Push((idx, b)); }
        }
        return pts.Where((_, i) => keep[i]).ToList();
    }

    public static IEnumerable<(double X, double Y)> WorldPoints(Card stroke)
    {
        var p = stroke.Points ?? new();
        for (int i = 0; i + 1 < p.Count; i += 2) yield return (stroke.X + p[i], stroke.Y + p[i + 1]);
    }

    public static bool Hits(Card stroke, double x, double y, double tolerance)
    {
        var pts = WorldPoints(stroke).ToList();
        var tol = tolerance + stroke.StrokeWidth / 2;
        if (pts.Count == 1) return Math.Abs(pts[0].X - x) <= tol && Math.Abs(pts[0].Y - y) <= tol;
        for (int i = 1; i < pts.Count; i++)
            if (ArrowGeometry.DistanceToSegment(x, y, pts[i - 1].X, pts[i - 1].Y, pts[i].X, pts[i].Y) <= tol) return true;
        return false;
    }
}

public static class BoardPatterns
{
    public static readonly (string Name, string Title)[] All = { ("dots", "Punkte"), ("lines", "Linien"), ("grid", "Karo"), ("plain", "Leer") };
    public static string Of(Board b) => All.Any(p => p.Name == b.Background) ? b.Background : "dots";
}

public static class CardFonts
{
    public static readonly (string Name, string Title)[] All = { ("", "System"), ("hand", "Handschrift"), ("serif", "Serif"), ("mono", "Mono") };
}

public static class ShapeKinds
{
    public static readonly (string Name, string Title)[] All = { ("circle", "Kreis"), ("rectangle", "Rechteck"), ("cloud", "Wolke"), ("bubble", "Sprechblase") };
    public static string Of(Card c) => All.Any(s => s.Name == c.Shape) ? c.Shape : "rectangle";
    public static (double W, double H) DefaultSize(string shape) => shape switch
    {
        "circle" => (160, 160), "cloud" => (220, 140), "bubble" => (220, 130), _ => (200, 120),
    };
    /// Fläche für den Text innerhalb der Form.
    public static R TextRect(Card c) => ShapeKinds.Of(c) switch
    {
        "circle" => new R(c.X + c.W * 0.15, c.Y + c.H * 0.15, c.W * 0.7, c.H * 0.7),
        "cloud" => new R(c.X + c.W * 0.16, c.Y + c.H * 0.22, c.W * 0.68, c.H * 0.56),
        "bubble" => new R(c.X + 14, c.Y + 10, c.W - 28, c.H * 0.78 - 16),
        _ => new R(c.X + 12, c.Y + 10, c.W - 24, c.H - 20),
    };
}

public static class StickerSet
{
    public static readonly string[] All =
    {
        "⭐", "❤️", "👍", "🎉", "✅", "❗", "❓", "💡", "🔥", "📌", "📎", "✏️", "📅", "⏰", "🏠", "✈️",
        "🚗", "🚲", "🏖️", "⛰️", "🌿", "🌸", "☀️", "🌙", "☕", "🍕", "🎵", "📷", "🎁", "💬", "😊", "🙌",
    };
}

/// Die 16 Board-Symbole (eigene Zeichnungen in der App).
public static class BoardSymbols
{
    public static readonly (string Name, string Title)[] All =
    {
        ("star", "Stern"), ("heart", "Herz"), ("house", "Haus"), ("book", "Buch"), ("plane", "Flugzeug"), ("leaf", "Blatt"),
        ("camera", "Kamera"), ("music", "Musik"), ("bulb", "Idee"), ("flag", "Fahne"), ("briefcase", "Arbeit"), ("gift", "Geschenk"),
        ("cup", "Tasse"), ("sun", "Sonne"), ("moon", "Mond"), ("bolt", "Blitz"),
    };
}
