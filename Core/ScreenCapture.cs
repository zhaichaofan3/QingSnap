using System.Drawing.Imaging;

namespace QingSnap.Core;

internal sealed record WindowCandidate(Rectangle Bounds, List<Rectangle> Children);

internal static class ScreenCapture
{
    internal static Bitmap Grab(Rectangle bounds)
    {
        var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb);
        try { using var graphics = Graphics.FromImage(bitmap); graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy); return bitmap; }
        catch { bitmap.Dispose(); throw; }
    }

    internal static List<WindowCandidate> Windows(Rectangle desktop)
    {
        var results = new List<WindowCandidate>();
        Native.EnumWindows((hwnd, _) =>
        {
            if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd)) return true;
            Native.GetWindowThreadProcessId(hwnd, out var processId);
            if (processId == Environment.ProcessId) return true;
            if (Native.DwmGetWindowAttributeInt(hwnd, 14, out var cloaked, 4) == 0 && cloaked != 0) return true;
            if (!Native.GetWindowRect(hwnd, out var raw)) return true;
            var rect = Native.DwmGetWindowAttribute(hwnd, 9, out var frame, 16) == 0 ? frame.Rectangle : raw.Rectangle;
            rect = Rectangle.Intersect(rect, desktop);
            if (rect.Width < 16 || rect.Height < 16) return true;
            var children = new List<Rectangle>();
            Native.EnumChildWindows(hwnd, (child, _) =>
            {
                if (children.Count >= 512) return false;
                if (Native.IsWindowVisible(child) && Native.GetWindowRect(child, out var childRect))
                {
                    var r = Rectangle.Intersect(childRect.Rectangle, rect);
                    if (r.Width >= 20 && r.Height >= 20 && r != rect) children.Add(r);
                }
                return true;
            }, IntPtr.Zero);
            results.Add(new(rect, children));
            return results.Count < 128;
        }, IntPtr.Zero);
        return results;
    }

    internal static Rectangle HitTest(Point point, IReadOnlyList<WindowCandidate> windows, Rectangle fallback, bool windowOnly = false)
    {
        foreach (var window in windows)
        {
            if (!window.Bounds.Contains(point)) continue;
            if (windowOnly) return window.Bounds;
            var best = window.Bounds;
            var smallestArea = (long)best.Width * best.Height;
            foreach (var child in window.Children)
            {
                var area = (long)child.Width * child.Height;
                if (area < smallestArea && child.Contains(point)) { best = child; smallestArea = area; }
            }
            return best;
        }
        return fallback;
    }

    internal static Rectangle Normalize(Point first, Point second, Rectangle bounds)
    {
        var rectangle = Rectangle.FromLTRB(Math.Min(first.X, second.X), Math.Min(first.Y, second.Y), Math.Max(first.X, second.X), Math.Max(first.Y, second.Y));
        return Rectangle.Intersect(rectangle, bounds);
    }

    internal static string Save(Bitmap image, string directory)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"轻截_{DateTime.Now:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid().ToString("N")[..4]}.png");
        SaveTo(image, path);
        return path;
    }

    internal static void SaveTo(Bitmap image, string path)
    {
        var format = Path.GetExtension(path).Equals(".jpg", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(path).Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ? ImageFormat.Jpeg : ImageFormat.Png;
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { image.Save(temporary, format); File.Move(temporary, path, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
