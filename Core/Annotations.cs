using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace QingSnap.Core;

internal enum Tool { Select, Rectangle, Ellipse, Arrow, Pen, Text, Mosaic }

internal sealed class Annotation : IDisposable
{
    private Bitmap? _mosaic;
    private Bitmap? _sampledSource;
    private Rectangle _sampledRegion;
    internal Tool Kind { get; init; }
    internal Color Color { get; init; } = Color.FromArgb(240, 80, 85);
    internal float Width { get; init; } = 3;
    internal List<Point> Points { get; } = [];
    internal string Text { get; set; } = "";
    internal Rectangle Bounds => Points.Count == 0 ? Rectangle.Empty : ScreenCapture.Normalize(Points[0], Points[^1], new Rectangle(-100000, -100000, 200000, 200000));
    internal void Draw(Graphics g, Bitmap background, Rectangle sourceBounds)
    {
        if (Points.Count == 0) return;
        using var p = new Pen(Color, Width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        var r = Bounds;
        switch (Kind)
        {
            case Tool.Rectangle: if (r.Width > 0 && r.Height > 0) g.DrawRectangle(p, r); break;
            case Tool.Ellipse: if (r.Width > 0 && r.Height > 0) g.DrawEllipse(p, r); break;
            case Tool.Arrow:
                if (Points[0] != Points[^1]) { using var cap = new AdjustableArrowCap(4, 5, true); p.CustomEndCap = cap; g.DrawLine(p, Points[0], Points[^1]); } break;
            case Tool.Pen:
                if (Points.Count > 1) g.DrawLines(p, CollectionsMarshal.AsSpan(Points)); else { using var dot = new SolidBrush(Color); g.FillEllipse(dot, Points[0].X - Width / 2, Points[0].Y - Width / 2, Width, Width); } break;
            case Tool.Text:
                using (var font = UI.Theme.Font(20 + Width * 2, FontStyle.Bold)) using (var brush = new SolidBrush(Color)) g.DrawString(Text, font, brush, Points[0]); break;
            case Tool.Mosaic:
                r = Rectangle.Intersect(r, new(Point.Empty, sourceBounds.Size));
                if (r.Width < 1 || r.Height < 1) return;
                var sampleRegion = new Rectangle(r.X + sourceBounds.X, r.Y + sourceBounds.Y, r.Width, r.Height);
                EnsureMosaic(background, sampleRegion);
                var state = g.Save();
                try
                {
                    g.SetClip(r, CombineMode.Intersect); g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half; g.SmoothingMode = SmoothingMode.None;
                    var visible = Rectangle.Intersect(r, Rectangle.Ceiling(g.ClipBounds));
                    if (visible.Width > 0 && visible.Height > 0)
                    {
                        var sx = (visible.Left - r.Left) / 12; var sy = (visible.Top - r.Top) / 12;
                        var sw = (visible.Right - r.Left + 11) / 12 - sx; var sh = (visible.Bottom - r.Top + 11) / 12 - sy;
                        g.DrawImage(_mosaic!, new Rectangle(r.X + sx * 12, r.Y + sy * 12, sw * 12, sh * 12), sx, sy, sw, sh, GraphicsUnit.Pixel);
                    }
                }
                finally { g.Restore(state); }
                break;
        }
    }
    private unsafe void EnsureMosaic(Bitmap source, Rectangle region)
    {
        if (_mosaic is not null && ReferenceEquals(_sampledSource, source) && region == _sampledRegion) return;
        _mosaic?.Dispose(); _mosaic = null;
        var sample = new Bitmap((region.Width + 11) / 12, (region.Height + 11) / 12, PixelFormat.Format32bppRgb);
        try
        {
            var input = source.LockBits(region, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                var output = sample.LockBits(new(Point.Empty, sample.Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                try
                {
                    for (var y = 0; y < sample.Height; y++)
                    {
                        var row = (uint*)((byte*)input.Scan0 + Math.Min(y * 12 + 6, region.Height - 1) * input.Stride);
                        var dest = (uint*)((byte*)output.Scan0 + y * output.Stride);
                        for (var x = 0; x < sample.Width; x++) dest[x] = row[Math.Min(x * 12 + 6, region.Width - 1)] | 0xFF000000;
                    }
                }
                finally { sample.UnlockBits(output); }
            }
            finally { source.UnlockBits(input); }
            _mosaic = sample; _sampledSource = source; _sampledRegion = region;
        }
        catch { sample.Dispose(); throw; }
    }
    public void Dispose() { _mosaic?.Dispose(); _mosaic = null; _sampledSource = null; }
}

internal sealed class AnnotationDocument : IDisposable
{
    private readonly bool _ownsSource;
    internal Bitmap Source { get; }
    internal Rectangle SourceBounds { get; private set; }
    internal Size CanvasSize => SourceBounds.Size;
    internal AnnotationDocument(Bitmap source) : this(source, new(Point.Empty, source.Size), true) { }
    internal AnnotationDocument(Bitmap source, Rectangle crop, bool ownsSource = false)
    {
        Source = source; _ownsSource = ownsSource; SetCrop(crop);
    }
    internal void SetCrop(Rectangle crop)
    {
        if (crop.Width <= 0 || crop.Height <= 0 || !new Rectangle(Point.Empty, Source.Size).Contains(crop)) throw new ArgumentOutOfRangeException(nameof(crop));
        SourceBounds = crop;
    }
    internal List<Annotation> Items { get; } = [];
    private readonly Stack<Annotation> _redo = [];
    internal void Add(Annotation item) { Items.Add(item); foreach (var abandoned in _redo) abandoned.Dispose(); _redo.Clear(); }
    internal void Undo() { if (Items.Count > 0) { _redo.Push(Items[^1]); Items.RemoveAt(Items.Count - 1); } }
    internal void Redo() { if (_redo.TryPop(out var item)) Items.Add(item); }
    internal Bitmap Render(Annotation? preview = null)
    {
        var image = Source.Clone(SourceBounds, PixelFormat.Format32bppRgb);
        try { using var g = Graphics.FromImage(image); g.SmoothingMode = SmoothingMode.AntiAlias; Draw(g, preview); return image; }
        catch { image.Dispose(); throw; }
    }
    internal void Draw(Graphics g, Annotation? preview = null)
    {
        foreach (var item in Items) item.Draw(g, Source, SourceBounds);
        preview?.Draw(g, Source, SourceBounds);
    }
    public void Dispose()
    {
        foreach (var item in Items) item.Dispose(); Items.Clear();
        foreach (var item in _redo) item.Dispose(); _redo.Clear();
        if (_ownsSource) Source.Dispose();
    }
}
