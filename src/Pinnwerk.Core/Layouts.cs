namespace Pinnwerk.Core;

/// Ein Rechteck in Weltpunkten (ohne Abhängigkeit von der Oberfläche).
public readonly record struct R(double X, double Y, double W, double H)
{
    public double Right => X + W;
    public double Bottom => Y + H;
    public double CX => X + W / 2;
    public double CY => Y + H / 2;
    public bool Contains(double x, double y) => x >= X && x <= Right && y >= Y && y <= Bottom;
    public static R Of(Card c) => new(c.X, c.Y, c.W, c.H);
    public R Union(R o) { var x = Math.Min(X, o.X); var y = Math.Min(Y, o.Y); return new(x, y, Math.Max(Right, o.Right) - x, Math.Max(Bottom, o.Bottom) - y); }
    public R Inflate(double d) => new(X - d, Y - d, W + 2 * d, H + 2 * d);
}

/// Standardgrößen neuer Karten.
public static class CardGeometry
{
    public const double MinW = 80, MinH = 40;
    public static readonly (double W, double H) TextCard = (220, 90), NoteCard = (180, 140), LinkCard = (240, 64),
        LinkPreview = (260, 208), BoardCard = (200, 132), ShortcutCard = (200, 72), AudioCard = (300, 84),
        SwatchCard = (180, 180), StickerCard = (96, 96), TimelineCard = (520, 180);
    public const double ImageWidth = 240;

    public static (double W, double H) Default(CardKind k, string shape = "") => k switch
    {
        CardKind.Note => NoteCard,
        CardKind.Link => LinkCard,
        CardKind.Board => BoardCard,
        CardKind.Shortcut => ShortcutCard,
        CardKind.Column => (ColumnLayout.Width, ColumnLayout.Header + ColumnLayout.EmptyBody),
        CardKind.Audio => AudioCard,
        CardKind.Tasks => (TaskLayout.Width, TaskLayout.Height(1)),
        CardKind.Swatch => SwatchCard,
        CardKind.Sticker => StickerCard,
        CardKind.Shape => ShapeKinds.DefaultSize(shape),
        CardKind.Frame => (FrameGeometry.MinW * 2, FrameGeometry.MinH * 1.5),
        CardKind.Table => (300, TableLayout.Height(3, true)),
        CardKind.Timeline => TimelineCard,
        CardKind.Image => (ImageWidth, 180),
        _ => TextCard,
    };

    /// Kleinste Größe beim Ziehen am Griff.
    public static (double W, double H) Min(Card c) => c.Kind switch
    {
        CardKind.Note => (100, 48),
        CardKind.Sticker => (40, 40),
        CardKind.Frame => (FrameGeometry.MinW, FrameGeometry.MinH),
        CardKind.Column => (160, c.H),
        CardKind.Tasks => (160, c.H),
        CardKind.Swatch => (100, 100),
        _ => (MinW, MinH),
    };
}

/// Spalten: Karten liegen in ihrer Reihenfolge untereinander, die Spalte wächst mit.
public static class ColumnLayout
{
    public const double Width = 260, Header = 40, Padding = 10, Gap = 8, EmptyBody = 64;
    public static double MemberWidth(Card column) => Math.Max(40, column.W - 2 * Padding);

    /// Setzt Lage und Breite der Mitglieder und die Höhe der Spalte.
    public static void Apply(Card column, IList<Card> members)
    {
        var y = column.Y + Header;
        for (int i = 0; i < members.Count; i++)
        {
            var m = members[i];
            m.X = column.X + Padding;
            m.Y = y;
            m.W = MemberWidth(column);
            m.Order = i;
            y += m.H + Gap;
        }
        column.H = members.Count == 0 ? Header + EmptyBody : y - Gap + Padding - column.Y;
    }

    /// Stelle, an der eine Karte beim Loslassen auf Höhe <paramref name="y"/> eingefügt wird.
    public static int InsertionIndex(IList<Card> members, double y)
    {
        for (int i = 0; i < members.Count; i++)
            if (y < members[i].Y + members[i].H / 2) return i;
        return members.Count;
    }

    /// Y der Einfügelinie für eine Stelle.
    public static double InsertionY(Card column, IList<Card> members, int index)
    {
        if (members.Count == 0) return column.Y + Header + EmptyBody / 2;
        if (index >= members.Count) return members[^1].Y + members[^1].H + Gap / 2;
        return members[index].Y - Gap / 2;
    }
}

/// Rahmen um Karten: man fasst ihn an der Titelzeile oder am Rand; Mitglieder liegen ganz darin.
public static class FrameGeometry
{
    public const double TitleHeight = 36, Edge = 8, PaddingAround = 32, MinW = 200, MinH = 140;

    public static bool Grabs(Card frame, double x, double y, double zoom)
    {
        var e = Edge / Math.Max(zoom, 0.1);
        if (!new R(frame.X - e / 2, frame.Y - e / 2, frame.W + e, frame.H + e).Contains(x, y)) return false;
        if (y <= frame.Y + TitleHeight) return true;
        return x <= frame.X + e || x >= frame.X + frame.W - e || y >= frame.Y + frame.H - e;
    }

    public static IEnumerable<Card> Members(Card frame, IEnumerable<Card> cards) =>
        cards.Where(c => c.Id != frame.Id && !c.IsArrow && c.ColumnId is null && c.Inside(frame.X, frame.Y, frame.W, frame.H));

    /// Rahmen um eine Auswahl mit Rand und Titelzeile.
    public static R Enclosing(IEnumerable<R> rects)
    {
        var all = rects.ToList();
        if (all.Count == 0) return new R(0, 0, MinW * 2, MinH * 1.5);
        var u = all.Skip(1).Aggregate(all[0], (a, b) => a.Union(b));
        var r = new R(u.X - PaddingAround, u.Y - PaddingAround - TitleHeight, u.W + 2 * PaddingAround, u.H + 2 * PaddingAround + TitleHeight);
        return r with { W = Math.Max(r.W, MinW), H = Math.Max(r.H, MinH) };
    }
}

/// Pfeile beginnen und enden mit Abstand am Kartenrand.
public static class ArrowGeometry
{
    public const double Gap = 6, Head = 12, Line = 2, HitTolerance = 6;

    public static ((double X, double Y) A, (double X, double Y) B)? Endpoints(R from, R to)
    {
        var (ax, ay, bx, by) = (from.CX, from.CY, to.CX, to.CY);
        if (Math.Abs(ax - bx) < 0.01 && Math.Abs(ay - by) < 0.01) return null;
        var a = Clip(from.Inflate(Gap), ax, ay, bx, by);
        var b = Clip(to.Inflate(Gap), bx, by, ax, ay);
        if (Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) < 1) return null;
        return (a, b);
    }

    /// Punkt, an dem die Linie vom Mittelpunkt (cx, cy) zu (tx, ty) das Rechteck verlässt.
    static (double X, double Y) Clip(R r, double cx, double cy, double tx, double ty)
    {
        var dx = tx - cx; var dy = ty - cy;
        double t = double.MaxValue;
        if (dx != 0) t = Math.Min(t, (dx > 0 ? r.Right - cx : r.X - cx) / dx);
        if (dy != 0) t = Math.Min(t, (dy > 0 ? r.Bottom - cy : r.Y - cy) / dy);
        if (t == double.MaxValue || t > 1) t = Math.Min(t, 1);
        return (cx + dx * t, cy + dy * t);
    }

    public static double DistanceToSegment(double px, double py, double ax, double ay, double bx, double by)
    {
        var dx = bx - ax; var dy = by - ay;
        var len = dx * dx + dy * dy;
        var t = len == 0 ? 0 : Math.Clamp(((px - ax) * dx + (py - ay) * dy) / len, 0, 1);
        var x = ax + t * dx - px; var y = ay + t * dy - py;
        return Math.Sqrt(x * x + y * y);
    }
}

/// Einrasten beim Ziehen an Kanten und Mitten anderer Karten.
public static class Snap
{
    public const double Threshold = 6;
    public sealed record Result(double DX, double DY, List<double> VerticalGuides, List<double> HorizontalGuides);

    public static Result Find(R moving, IEnumerable<R> others, double threshold)
    {
        double bestX = threshold + 1, bestY = threshold + 1, dx = 0, dy = 0;
        var mx = new[] { moving.X, moving.CX, moving.Right };
        var my = new[] { moving.Y, moving.CY, moving.Bottom };
        var list = others.ToList();
        foreach (var o in list)
        {
            foreach (var t in new[] { o.X, o.CX, o.Right })
                foreach (var m in mx)
                    if (Math.Abs(t - m) < Math.Abs(bestX)) { bestX = t - m; }
            foreach (var t in new[] { o.Y, o.CY, o.Bottom })
                foreach (var m in my)
                    if (Math.Abs(t - m) < Math.Abs(bestY)) { bestY = t - m; }
        }
        if (Math.Abs(bestX) <= threshold) dx = bestX;
        if (Math.Abs(bestY) <= threshold) dy = bestY;
        var snapped = moving with { X = moving.X + dx, Y = moving.Y + dy };
        var vg = new List<double>(); var hg = new List<double>();
        if (Math.Abs(bestX) <= threshold)
            foreach (var o in list) foreach (var t in new[] { o.X, o.CX, o.Right })
                if (new[] { snapped.X, snapped.CX, snapped.Right }.Any(m => Math.Abs(m - t) < 0.5) && !vg.Contains(t)) vg.Add(t);
        if (Math.Abs(bestY) <= threshold)
            foreach (var o in list) foreach (var t in new[] { o.Y, o.CY, o.Bottom })
                if (new[] { snapped.Y, snapped.CY, snapped.Bottom }.Any(m => Math.Abs(m - t) < 0.5) && !hg.Contains(t)) hg.Add(t);
        return new Result(dx, dy, vg, hg);
    }
}

/// Automatisch anordnen.
public enum ArrangeMode { Grid, Row, Stack, AlignLeft, AlignTop, DistributeH, DistributeV }

public static class Arrange
{
    public const double Gap = 24;

    public static string Title(ArrangeMode m) => m switch
    {
        ArrangeMode.Grid => "Als Raster",
        ArrangeMode.Row => "In einer Reihe",
        ArrangeMode.Stack => "Untereinander",
        ArrangeMode.AlignLeft => "Links ausrichten",
        ArrangeMode.AlignTop => "Oben ausrichten",
        ArrangeMode.DistributeH => "Waagerecht verteilen",
        _ => "Senkrecht verteilen",
    };

    /// Neue Lagen (oben links) in derselben Reihenfolge wie <paramref name="rects"/>.
    public static List<(double X, double Y)> Layout(IList<R> rects, ArrangeMode mode)
    {
        var result = rects.Select(r => (r.X, r.Y)).ToList();
        if (rects.Count < 2) return result;
        var x0 = rects.Min(r => r.X); var y0 = rects.Min(r => r.Y);
        // Lesereihenfolge: oben nach unten, links nach rechts.
        var order = Enumerable.Range(0, rects.Count).OrderBy(i => rects[i].Y).ThenBy(i => rects[i].X).ToList();
        switch (mode)
        {
            case ArrangeMode.Row:
            {
                var x = x0;
                foreach (var i in order.OrderBy(i => rects[i].X)) { result[i] = (x, y0); x += rects[i].W + Gap; }
                break;
            }
            case ArrangeMode.Stack:
            {
                var y = y0;
                foreach (var i in order) { result[i] = (x0, y); y += rects[i].H + Gap; }
                break;
            }
            case ArrangeMode.Grid:
            {
                var cols = (int)Math.Ceiling(Math.Sqrt(rects.Count));
                var cw = rects.Max(r => r.W); var y = y0;
                for (int row = 0; row * cols < order.Count; row++)
                {
                    var items = order.Skip(row * cols).Take(cols).ToList();
                    for (int k = 0; k < items.Count; k++) result[items[k]] = (x0 + k * (cw + Gap), y);
                    y += items.Max(i => rects[i].H) + Gap;
                }
                break;
            }
            case ArrangeMode.AlignLeft:
                for (int i = 0; i < rects.Count; i++) result[i] = (x0, rects[i].Y);
                break;
            case ArrangeMode.AlignTop:
                for (int i = 0; i < rects.Count; i++) result[i] = (rects[i].X, y0);
                break;
            case ArrangeMode.DistributeH:
            {
                var byX = Enumerable.Range(0, rects.Count).OrderBy(i => rects[i].X).ToList();
                var span = rects.Max(r => r.Right) - x0;
                var gap = (span - rects.Sum(r => r.W)) / (rects.Count - 1);
                var x = x0;
                foreach (var i in byX) { result[i] = (x, rects[i].Y); x += rects[i].W + gap; }
                break;
            }
            case ArrangeMode.DistributeV:
            {
                var byY = Enumerable.Range(0, rects.Count).OrderBy(i => rects[i].Y).ToList();
                var span = rects.Max(r => r.Bottom) - y0;
                var gap = (span - rects.Sum(r => r.H)) / (rects.Count - 1);
                var y = y0;
                foreach (var i in byY) { result[i] = (rects[i].X, y); y += rects[i].H + gap; }
                break;
            }
        }
        return result.Select(p => (Math.Round(p.Item1), Math.Round(p.Item2))).ToList();
    }
}

/// Mindmap: Kinder rechts vom Elternteil untereinander, mittig zu ihm, ohne Überlappung.
public static class Mindmap
{
    public const double HGap = 72, VGap = 20;
    public static readonly (double W, double H) NodeSize = (180, 56);

    public static Dictionary<Guid, R> Layout(Guid root, R rootRect, IReadOnlyDictionary<Guid, List<Guid>> children, IReadOnlyDictionary<Guid, (double W, double H)> sizes)
    {
        var result = new Dictionary<Guid, R> { [root] = rootRect };
        var heights = new Dictionary<Guid, double>();
        var seen = new HashSet<Guid>();
        double Height(Guid id)
        {
            if (heights.TryGetValue(id, out var h)) return h;
            if (!seen.Add(id)) return 0;
            var own = sizes.TryGetValue(id, out var s) ? s.H : NodeSize.H;
            var kids = children.TryGetValue(id, out var k) ? k : new List<Guid>();
            var sum = kids.Count == 0 ? 0 : kids.Sum(Height) + VGap * (kids.Count - 1);
            return heights[id] = Math.Max(own, sum);
        }
        void Place(Guid id, R rect, HashSet<Guid> path)
        {
            if (!children.TryGetValue(id, out var kids) || kids.Count == 0) return;
            var total = kids.Sum(Height) + VGap * (kids.Count - 1);
            var y = rect.CY - total / 2;
            foreach (var k in kids)
            {
                if (!path.Add(k)) continue;
                var s = sizes.TryGetValue(k, out var v) ? v : NodeSize;
                var h = Height(k);
                var r = new R(rect.Right + HGap, Math.Round(y + h / 2 - s.H / 2), s.W, s.H);
                result[k] = r;
                Place(k, r, path);
                y += h + VGap;
            }
        }
        Height(root);
        Place(root, rootRect, new HashSet<Guid> { root });
        return result;
    }
}

/// Aufgabenliste: Zeilenhöhe fest, Höhe folgt der Zahl der Aufgaben.
public static class TaskLayout
{
    public const double Inset = 12, Row = 28, Check = 16, Width = 240;
    public static double Height(int count) => 2 * Inset + Math.Max(1, count) * Row;
    public static R CheckRect(Card c, int index) => new(c.X + Inset, c.Y + Inset + index * Row + (Row - Check) / 2, Check, Check);
    public static int? RowAt(Card c, double x, double y)
    {
        var i = (int)Math.Floor((y - c.Y - Inset) / Row);
        return i >= 0 && i < (c.Items?.Count ?? 0) ? i : null;
    }
}

public static class TableLayout
{
    public const double RowHeight = 28, Inset = 12;
    public static double Height(int rows, bool sums) => 2 * Inset + Math.Max(1, rows) * RowHeight + (sums ? RowHeight : 0);
}

public static class KanbanLayout
{
    public const double Inset = 12, LaneGap = 10, Header = 30, Item = 34, ItemGap = 6, LaneWidth = 168;

    public static (double W, double H) Size(KanbanBoard b)
    {
        var lanes = Math.Max(1, b.Lanes.Count);
        var most = b.Lanes.Count == 0 ? 0 : b.Lanes.Max(l => l.Items.Count);
        var w = 2 * Inset + lanes * LaneWidth + (lanes - 1) * LaneGap;
        var h = 2 * Inset + Header + Math.Max(1, most) * (Item + ItemGap) + ItemGap;
        return (w, h);
    }

    public static double LaneW(Card c, int lanes) => lanes <= 0 ? 0 : (c.W - 2 * Inset - (lanes - 1) * LaneGap) / lanes;
    public static R Lane(Card c, int lanes, int i) => new(c.X + Inset + i * (LaneW(c, lanes) + LaneGap), c.Y + Inset, LaneW(c, lanes), c.H - 2 * Inset);
    public static R ItemRect(Card c, int lanes, int lane, int index)
    {
        var l = Lane(c, lanes, lane);
        return new R(l.X + ItemGap, l.Y + Header + index * (Item + ItemGap), l.W - 2 * ItemGap, Item);
    }

    public static (int Lane, int Index)? ItemAt(Card c, KanbanBoard b, double x, double y)
    {
        for (int l = 0; l < b.Lanes.Count; l++)
            for (int i = 0; i < b.Lanes[l].Items.Count; i++)
                if (ItemRect(c, b.Lanes.Count, l, i).Contains(x, y)) return (l, i);
        return null;
    }

    public static (int Lane, int Index)? DropAt(Card c, KanbanBoard b, double x, double y)
    {
        for (int l = 0; l < b.Lanes.Count; l++)
        {
            var lr = Lane(c, b.Lanes.Count, l);
            if (x < lr.X - LaneGap / 2 || x > lr.Right + LaneGap / 2 || y < c.Y || y > c.Y + c.H) continue;
            var idx = (int)Math.Floor((y - lr.Y - Header + (Item + ItemGap) / 2) / (Item + ItemGap));
            return (l, Math.Clamp(idx, 0, b.Lanes[l].Items.Count));
        }
        return null;
    }
}
