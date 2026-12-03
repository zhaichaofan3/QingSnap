using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace QingSnap.UI;

internal static class Theme
{
    private static readonly Dictionary<(float, FontStyle), Font> TextFonts = [];
    internal static readonly Color Background = Color.FromArgb(246, 248, 250);
    internal static readonly Color Ink = Color.FromArgb(29, 42, 52);
    internal static readonly Color Muted = Color.FromArgb(119, 133, 143);
    internal static readonly Color Green = Color.FromArgb(32, 124, 99);
    internal static readonly Color Pale = Color.FromArgb(233, 245, 239);
    internal static readonly Color Line = Color.FromArgb(230, 235, 237);
    internal static Font Font(float size = 10, FontStyle style = FontStyle.Regular) => new("Microsoft YaHei UI", size, style, GraphicsUnit.Pixel);
    internal static GraphicsPath Round(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        if (d < 1) { path.AddRectangle(rect); return path; }
        path.AddArc(rect.X, rect.Y, d, d, 180, 90); path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90); path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure(); return path;
    }
    internal static void Fill(Graphics graphics, RectangleF rect, Color color, float radius = 12)
    {
        using var path = Round(rect, radius); using var brush = new SolidBrush(color); graphics.FillPath(brush, path);
    }
    internal static void Border(Graphics graphics, RectangleF rect, Color color, float radius = 12)
    {
        using var path = Round(rect, radius); using var pen = new Pen(color); graphics.DrawPath(pen, path);
    }
    internal static void Text(Graphics graphics, string text, float x, float y, float size = 13, Color? color = null, FontStyle style = FontStyle.Regular)
    {
        if (!TextFonts.TryGetValue((size, style), out var font)) TextFonts[(size, style)] = font = Font(size, style);
        using var brush = new SolidBrush(color ?? Ink); graphics.DrawString(text, font, brush, x, y, StringFormat.GenericTypographic);
    }
    internal static void Prepare(Graphics graphics) { graphics.SmoothingMode = SmoothingMode.AntiAlias; graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; }
    internal static void PaintParentSurface(Control control, PaintEventArgs args, Action<Control, PaintEventArgs> paintParent)
    {
        // Rounded controls must initialize the whole buffer, including pixels outside the rounded path.
        // Repaint the parent's artwork at the child's origin so gradients and cards stay continuous.
        var g = args.Graphics;
        var state = g.Save();
        try
        {
            g.Clear(control.Parent?.BackColor ?? Background);
            if (control.Parent is not { } parent) return;
            g.TranslateTransform(-control.Left, -control.Top);
            if (parent is HomeForm home) { home.PaintControlBackground(g, control.Bounds); return; }
            using var parentArgs = new PaintEventArgs(g, control.Bounds);
            paintParent(parent, parentArgs);
        }
        finally { g.Restore(state); }
    }
    internal static void ReleaseFonts() { foreach (var font in TextFonts.Values) font.Dispose(); TextFonts.Clear(); }
    internal static void Icon(Graphics g, string name, RectangleF rect, Color color, float width = 1.7f)
    {
        var saved = g.Save(); g.TranslateTransform(rect.X, rect.Y); g.ScaleTransform(rect.Width / 24, rect.Height / 24);
        using var p = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        switch (name)
        {
            case "capture": g.DrawLines(p, [new(9, 3), new(3, 3), new(3, 9)]); g.DrawLines(p, [new(15, 3), new(21, 3), new(21, 9)]); g.DrawLines(p, [new(3, 15), new(3, 21), new(9, 21)]); g.DrawLines(p, [new(15, 21), new(21, 21), new(21, 15)]); g.DrawRectangle(p, 8, 8, 8, 8); break;
            case "home": g.DrawLines(p, [new(3, 10), new(12, 3), new(21, 10)]); g.DrawLines(p, [new(6, 9), new(6, 21), new(18, 21), new(18, 9)]); g.DrawLines(p, [new(10, 21), new(10, 14), new(14, 14), new(14, 21)]); break;
            case "settings": g.DrawEllipse(p, 4, 4, 16, 16); g.DrawEllipse(p, 9, 9, 6, 6); for (var i = 0; i < 8; i++) { var a = i * Math.PI / 4; g.DrawLine(p, 12 + 8 * (float)Math.Cos(a), 12 + 8 * (float)Math.Sin(a), 12 + 10 * (float)Math.Cos(a), 12 + 10 * (float)Math.Sin(a)); } break;
            case "folder": g.DrawLines(p, [new(3, 7), new(3, 20), new(21, 20), new(21, 7), new(11, 7), new(9, 4), new(3, 4), new(3, 7), new(21, 7)]); break;
            case "arrow": g.DrawLine(p, 4, 20, 20, 4); g.DrawLines(p, [new(10, 4), new(20, 4), new(20, 14)]); break;
            case "next": g.DrawLine(p, 4, 12, 20, 12); g.DrawLines(p, [new(14, 6), new(20, 12), new(14, 18)]); break;
            case "zoom": g.DrawEllipse(p, 3, 3, 13, 13); g.DrawLine(p, 14, 14, 21, 21); g.DrawLine(p, 6, 9.5f, 13, 9.5f); g.DrawLine(p, 9.5f, 6, 9.5f, 13); break;
            case "pen": g.DrawLines(p, [new(4, 20), new(5, 14), new(17, 2), new(22, 7), new(10, 19), new(4, 20)]); g.DrawLine(p, 14, 5, 19, 10); break;
            case "rectangle": g.DrawRectangle(p, 4, 5, 16, 14); break;
            case "ellipse": g.DrawEllipse(p, 3, 4, 18, 16); break;
            case "text": g.DrawLine(p, 4, 4, 20, 4); g.DrawLine(p, 12, 4, 12, 21); g.DrawLine(p, 8, 21, 16, 21); break;
            case "mosaic": for (var y = 0; y < 3; y++) for (var x = 0; x < 3; x++) { if ((x + y) % 2 == 0) { using var b = new SolidBrush(color); g.FillRectangle(b, 4 + x * 6, 4 + y * 6, 4, 4); } else g.DrawRectangle(p, 4 + x * 6, 4 + y * 6, 4, 4); } break;
            case "undo": g.DrawLines(p, [new(4, 4), new(4, 11), new(11, 11)]); g.DrawArc(p, 4, 6, 16, 14, 205, 265); break;
            case "save": g.DrawLines(p, [new(4, 3), new(17, 3), new(21, 7), new(21, 21), new(3, 21), new(3, 3), new(4, 3)]); g.DrawRectangle(p, 7, 3, 9, 6); g.DrawRectangle(p, 7, 14, 10, 7); break;
            case "copy": g.DrawRectangle(p, 8, 8, 13, 13); g.DrawLines(p, [new(16, 5), new(16, 3), new(3, 3), new(3, 16), new(5, 16)]); break;
            case "check": g.DrawLines(p, [new(4, 12), new(9, 17), new(20, 6)]); break;
            case "close": g.DrawLine(p, 6, 6, 18, 18); g.DrawLine(p, 18, 6, 6, 18); break;
            case "minimize": g.DrawLine(p, 5, 15, 19, 15); break;
            case "keyboard": g.DrawRectangle(p, 2, 5, 20, 14); for (var x = 5; x < 20; x += 4) { g.DrawLine(p, x, 9, x + .3f, 9); g.DrawLine(p, x, 12, x + .3f, 12); } g.DrawLine(p, 7, 16, 17, 16); break;
            case "leaf": g.DrawBezier(p, 4, 20, 2, 8, 10, 3, 21, 3); g.DrawBezier(p, 21, 3, 21, 17, 12, 22, 4, 20); g.DrawLine(p, 4, 20, 15, 9); break;
            case "info": g.DrawEllipse(p, 3, 3, 18, 18); g.DrawLine(p, 12, 11, 12, 17); g.DrawLine(p, 12, 7, 12, 7.1f); break;
            case "power": g.DrawArc(p, 4, 4, 16, 16, -55, 290); g.DrawLine(p, 12, 2, 12, 11); break;
            case "cursor": g.DrawPolygon(p, [new(5, 3), new(8, 21), new(12, 15), new(19, 14), new(5, 3)]); break;
        }
        g.Restore(saved);
    }

    internal static Icon CreateIcon()
    {
        using var bitmap = new Bitmap(64, 64);
        using (var g = Graphics.FromImage(bitmap)) { Prepare(g); Fill(g, new(1, 1, 62, 62), Green, 17); Icon(g, "capture", new(14, 14, 36, 36), Color.White, 2); }
        var handle = bitmap.GetHicon();
        try { return (Icon)System.Drawing.Icon.FromHandle(handle).Clone(); } finally { Core.Native.DestroyIcon(handle); }
    }
}

internal sealed class FlatButton : Button
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] internal string? Glyph { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] internal bool Primary { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] internal bool Selected { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] internal Color? FillColor { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] internal float? RenderScale { get; set; }
    private bool _hover;
    internal FlatButton(string text, string? glyph = null)
    {
        Text = text; Glyph = glyph; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque | ControlStyles.ResizeRedraw, true);
        BackColor = Color.White; ForeColor = Theme.Ink; Font = Theme.Font(13); AccessibleName = text;
        Size = new(120, 40);
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.PaintParentSurface(this, e, (parent, args) => { InvokePaintBackground(parent, args); InvokePaint(parent, args); });
        var g = e.Graphics; var state = g.Save();
        try
        {
        Theme.Prepare(g); var scale = RenderScale ?? DeviceDpi / 96f; g.ScaleTransform(scale, scale);
        var w = Width / scale; var h = Height / scale;
        var fill = Primary ? (_hover ? Color.FromArgb(23, 105, 83) : Theme.Green) : Selected ? Theme.Pale : _hover ? Color.FromArgb(238, 242, 243) : FillColor ?? BackColor;
        Theme.Fill(g, new(0, 0, w - 1, h - 1), fill, 9);
        var color = !Enabled ? Theme.Muted : Primary ? Color.White : Selected ? Theme.Green : ForeColor;
        var textWidth = g.MeasureString(Text, Font).Width;
        var x = Glyph is null ? (w - textWidth) / 2 : string.IsNullOrEmpty(Text) ? (w - 20) / 2 : 14;
        if (Glyph is not null) { Theme.Icon(g, Glyph, new(x, (h - 20) / 2, 20, 20), color); x += 30; }
        if (Text.Length > 0) { using var b = new SolidBrush(color); g.DrawString(Text, Font, b, x, (h - Font.GetHeight(g)) / 2); }
        if (Focused && ShowFocusCues) { using var p = new Pen(color) { DashStyle = DashStyle.Dot }; using var path = Theme.Round(new(3, 3, w - 7, h - 7), 7); g.DrawPath(p, path); }
        }
        finally { g.Restore(state); }
    }
    internal void TestHover(bool hovering) { if (hovering) OnMouseEnter(EventArgs.Empty); else OnMouseLeave(EventArgs.Empty); }
}

internal sealed class Toggle : CheckBox
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] internal float? RenderScale { get; set; }
    internal Toggle(string accessibleName)
    {
        AccessibleName = accessibleName; Text = ""; Size = new(44, 26); Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.PaintParentSurface(this, e, (parent, args) => { InvokePaintBackground(parent, args); InvokePaint(parent, args); });
        var state = e.Graphics.Save();
        try
        {
        Theme.Prepare(e.Graphics); e.Graphics.ScaleTransform(RenderScale ?? DeviceDpi / 96f, RenderScale ?? DeviceDpi / 96f);
        Theme.Fill(e.Graphics, new(1, 2, 40, 22), Checked ? Theme.Green : Color.FromArgb(215, 222, 226), 11);
        using var b = new SolidBrush(Color.White); e.Graphics.FillEllipse(b, Checked ? 22 : 4, 5, 16, 16);
        if (Focused && ShowFocusCues) Theme.Border(e.Graphics, new(0, 0, 43, 25), Theme.Muted, 12);
        }
        finally { e.Graphics.Restore(state); }
    }
}

internal class DpiDialog(Size designSize) : Form
{
    private float _layoutScale = 1;
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ApplyDpi(DeviceDpi / 96f); }
    protected override void OnDpiChanged(DpiChangedEventArgs e) { base.OnDpiChanged(e); ApplyDpi(e.DeviceDpiNew / 96f); }
    private void ApplyDpi(float scale)
    {
        var ratio = scale / _layoutScale;
        if (Math.Abs(ratio - 1) < .001f) return;
        foreach (Control control in Controls) control.Bounds = new((int)Math.Round(control.Left * ratio), (int)Math.Round(control.Top * ratio), (int)Math.Round(control.Width * ratio), (int)Math.Round(control.Height * ratio));
        ClientSize = new((int)(designSize.Width * scale), (int)(designSize.Height * scale)); _layoutScale = scale;
    }
}
