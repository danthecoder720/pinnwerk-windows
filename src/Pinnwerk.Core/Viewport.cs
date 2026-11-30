namespace Pinnwerk.Core;

/// Umrechnung zwischen Bildschirm und Fläche. Gespeichert wird der Weltpunkt oben links und der Zoom.
public static class Viewport
{
    public const double MinZoom = 0.1, MaxZoom = 4;
    public static readonly double[] Steps = { 0.1, 0.25, 0.5, 0.75, 1, 1.25, 1.5, 2, 3, 4 };

    public static (double X, double Y) ToWorld(Board b, double sx, double sy) => (b.ViewX + sx / b.Zoom, b.ViewY + sy / b.Zoom);
    public static (double X, double Y) ToScreen(Board b, double wx, double wy) => ((wx - b.ViewX) * b.Zoom, (wy - b.ViewY) * b.Zoom);

    /// Zoomt so, dass der Weltpunkt unter dem Bildschirmpunkt (sx, sy) liegen bleibt.
    public static void ZoomAt(Board b, double newZoom, double sx, double sy)
    {
        newZoom = Math.Clamp(newZoom, MinZoom, MaxZoom);
        var (wx, wy) = ToWorld(b, sx, sy);
        b.Zoom = newZoom;
        b.ViewX = wx - sx / newZoom;
        b.ViewY = wy - sy / newZoom;
    }

    public static double NextStep(double zoom, int dir)
    {
        if (dir > 0) return Steps.FirstOrDefault(s => s > zoom + 1e-6, MaxZoom);
        return Steps.LastOrDefault(s => s < zoom - 1e-6, MinZoom);
    }

    /// Ausschnitt so setzen, dass der Rahmen mit Rand in die Fläche passt (höchstens 100 %).
    public static void Fit(Board b, (double X, double Y, double W, double H) r, double viewW, double viewH, double margin = 60)
    {
        var z = Math.Min((viewW - 2 * margin) / Math.Max(r.W, 1), (viewH - 2 * margin) / Math.Max(r.H, 1));
        b.Zoom = Math.Clamp(Math.Min(z, 1), MinZoom, MaxZoom);
        b.ViewX = r.X + r.W / 2 - viewW / 2 / b.Zoom;
        b.ViewY = r.Y + r.H / 2 - viewH / 2 / b.Zoom;
    }
}
