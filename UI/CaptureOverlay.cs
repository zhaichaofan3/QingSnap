using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using QingSnap.Core;

namespace QingSnap.UI;

internal sealed class CaptureOverlay : Form
{
    private readonly Bitmap _desktop;
    private readonly Rectangle _virtualBounds;
    private readonly List<WindowCandidate> _windows;
    private readonly AppSettings _settings;
    private readonly Panel _toolbar;
    private readonly Panel _palette;
    private readonly List<FlatButton> _tools = [];
    private readonly ToolTip _tips = new();
    private Rectangle _selection;
    private Point _mouse, _anchor, _dragStart;
    private Rectangle _originalSelection;
    private bool _selected, _dragging, _moving, _finishing;
    private int _resizeHandle = -1;
    private AnnotationDocument? _document;
    private Annotation? _pending;
    private Tool _tool;
    private Color _color = Color.FromArgb(240, 80, 85);
    private float _stroke = 3;
    private bool _windowOnly;
    private float _toolbarScale = 1;
    private PrecisionCursor? _precisionCursor;
    private readonly BufferedGraphicsContext _paintBuffers = new() { MaximumBuffer = new(513, 513) };
    private Rectangle _lastMagnifier, _lastHoverSelection;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<Bitmap, bool, bool, bool>? CompleteRequested { get; set; }
    internal Rectangle Selection => _selection;
    internal AnnotationDocument? Document => _document;
    internal int PaintCount { get; private set; }
    internal long PaintedPixels { get; private set; }

    internal CaptureOverlay(Bitmap desktop, Rectangle bounds, List<WindowCandidate> windows, AppSettings settings)
    {
        _desktop = desktop; _virtualBounds = bounds; _windows = windows; _settings = settings;
        AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual; Bounds = bounds; ShowInTaskbar = false; TopMost = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
        KeyPreview = true; Text = "轻截 · 选择截图区域"; Cursor = Cursors.Cross;
        _toolbar = new Panel { BackColor = Color.White, Size = new(666, 46), Visible = false, TabStop = false, Cursor = Cursors.Arrow };
        _palette = new Panel { BackColor = Color.White, Size = new(306, 35), Visible = false, Cursor = Cursors.Arrow };
        Controls.Add(_toolbar); Controls.Add(_palette);
        var names = new[] { (Tool.Select, "cursor", "移动选区 (V)"), (Tool.Rectangle, "rectangle", "矩形 (R)"), (Tool.Ellipse, "ellipse", "椭圆 (O)"), (Tool.Arrow, "arrow", "箭头 (A)"), (Tool.Pen, "pen", "画笔 (P)"), (Tool.Text, "text", "文字 (T)"), (Tool.Mosaic, "mosaic", "马赛克 (M)") };
        var x = 5;
        foreach (var (tool, icon, tip) in names)
        {
            var button = ToolbarButton(icon, tip, x, 38, () => SetTool(tool)); _tools.Add(button); x += 40;
        }
        ToolbarButton("undo", "撤销 (Ctrl + Z)", 291, 38, () => { _document?.Undo(); Invalidate(_selection); });
        ToolbarButton("save", "另存为 (Ctrl + S)", 334, 38, () => Finish(true));
        ToolbarButton("copy", "复制并完成 (Ctrl + C)", 377, 38, () => Finish(false, true));
        var reset = new FlatButton("重选") { Bounds = new(421, 5, 61, 36), Font = Theme.Font(12) }; reset.Click += (_, _) => ResetSelection(); _toolbar.Controls.Add(reset); _tips.SetToolTip(reset, "重新框选，将清除当前标注");
        ToolbarButton("close", "取消 (Esc)", 489, 38, Close);
        var done = new FlatButton("完成", "check") { Bounds = new(535, 5, 124, 36), Primary = true }; done.Click += (_, _) => Finish(); _toolbar.Controls.Add(done); _tips.SetToolTip(done, "完成 (Enter)");
        var colors = new[] { Color.FromArgb(240, 80, 85), Color.FromArgb(242, 178, 54), Color.FromArgb(32, 157, 112), Color.FromArgb(65, 131, 241), Color.FromArgb(163, 101, 221), Color.White, Color.FromArgb(28, 36, 42) };
        for (var i = 0; i < colors.Length; i++)
        {
            var color = colors[i]; var swatch = new Button { Bounds = new(8 + i * 29, 8, 21, 21), BackColor = color, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, AccessibleName = "标注颜色 " + color.Name };
            swatch.FlatAppearance.BorderColor = Theme.Line; swatch.FlatAppearance.BorderSize = 1;
            swatch.Click += (_, _) => { _color = color; _palette.Invalidate(); }; _palette.Controls.Add(swatch);
        }
        var stroke = new FlatButton("3 px") { Bounds = new(218, 2, 78, 31), Font = Theme.Font(11) };
        stroke.Click += (_, _) => { _stroke = _stroke == 3 ? 6 : _stroke == 6 ? 9 : 3; stroke.Text = $"{_stroke} px"; stroke.Invalidate(); }; _palette.Controls.Add(stroke);
        _toolbar.Paint += (_, e) => { using var pen = new Pen(Theme.Line); e.Graphics.DrawRectangle(pen, 0, 0, _toolbar.Width - 1, _toolbar.Height - 1); };
        _palette.Paint += (_, e) => { using var pen = new Pen(_color, 2); e.Graphics.DrawRectangle(pen, 1, 1, _palette.Width - 3, _palette.Height - 3); };
        SetTool(Tool.Select);
        Shown += (_, _) => { Activate(); Focus(); _mouse = PointToClient(MousePosition); UpdateHover(); };
        // Cancel if the desktop topology changes rather than exporting stale pixel coordinates.
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplayChanged;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _precisionCursor?.Dispose(); _precisionCursor = new(DeviceDpi / 96f);
        UpdateCaptureCursor();
        var scale = Math.Max(.8f, Math.Min(DeviceDpi / 96f, (Width - 16) / 666f));
        ScaleToolbar(_toolbar, scale); ScaleToolbar(_palette, scale); _toolbarScale = scale;
    }
    private static void ScaleToolbar(Panel panel, float scale)
    {
        panel.Size = new((int)(panel.Width * scale), (int)(panel.Height * scale));
        foreach (Control control in panel.Controls)
        {
            control.Bounds = new((int)(control.Left * scale), (int)(control.Top * scale), (int)(control.Width * scale), (int)(control.Height * scale));
            if (control is FlatButton button) button.RenderScale = scale;
        }
    }

    private FlatButton ToolbarButton(string icon, string tip, int x, int width, Action action)
    {
        var button = new FlatButton("", icon) { Bounds = new(x, 5, width, 36), AccessibleName = tip };
        button.Click += (_, _) => action(); _toolbar.Controls.Add(button); _tips.SetToolTip(button, tip); return button;
    }
    private void DisplayChanged(object? sender, EventArgs e) { if (!IsDisposed && IsHandleCreated) BeginInvoke(Close); }
    private void SetTool(Tool tool)
    {
        _tool = tool;
        for (var i = 0; i < _tools.Count; i++) { _tools[i].Selected = i == (int)tool; _tools[i].Invalidate(); }
        _palette.Visible = _selected && tool is not (Tool.Select or Tool.Mosaic);
        UpdateCaptureCursor();
        Focus();
    }
    private void UpdateCaptureCursor()
    {
        var crosshair = _precisionCursor?.Cursor ?? Cursors.Cross;
        if (!_selected) { Cursor = crosshair; return; }
        if (_tool != Tool.Select)
        {
            Cursor = !_selection.Contains(_mouse) && _pending is null ? Cursors.Arrow : _tool == Tool.Text ? Cursors.IBeam : crosshair;
            return;
        }
        var handle = _dragging ? _resizeHandle : HitHandle(_mouse);
        Cursor = handle switch
        {
            0 or 4 => Cursors.SizeNWSE,
            2 or 6 => Cursors.SizeNESW,
            1 or 5 => Cursors.SizeNS,
            3 or 7 => Cursors.SizeWE,
            _ => _moving || _selection.Contains(_mouse) ? Cursors.SizeAll : Cursors.Arrow
        };
    }
    private void UpdateHover()
    {
        UpdateCaptureCursor();
        if (_selected || _dragging) return;
        var global = new Point(_mouse.X + _virtualBounds.Left, _mouse.Y + _virtualBounds.Top);
        var candidate = _settings.SmartSelection ? ScreenCapture.HitTest(global, _windows, _virtualBounds, _windowOnly) : Rectangle.Empty;
        candidate.Offset(-_virtualBounds.Left, -_virtualBounds.Top);
        _selection = candidate;
        // Hovering within the same window only changes the small magnifier, not the entire desktop.
        if (_lastHoverSelection != candidate)
        {
            InvalidateSelection(_lastHoverSelection); InvalidateSelection(candidate); _lastHoverSelection = candidate;
        }
        var magnifier = _settings.Magnifier ? MagnifierBounds() : Rectangle.Empty;
        if (magnifier != _lastMagnifier || _settings.Magnifier)
        {
            if (!_lastMagnifier.IsEmpty) Invalidate(_lastMagnifier);
            if (!magnifier.IsEmpty) Invalidate(magnifier);
            _lastMagnifier = magnifier;
        }
    }
    private void InvalidateSelection(Rectangle selection)
    {
        if (selection.IsEmpty) return;
        Invalidate(Rectangle.Inflate(selection, 5, 5));
        Invalidate(new Rectangle(Math.Clamp(selection.Left, 0, Math.Max(0, Width - 153)), selection.Top >= 34 ? selection.Top - 30 : selection.Top + 8, 153, 25));
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); _mouse = e.Location; UpdateCaptureCursor();
        if (_pending is not null)
        {
            var p = ImagePoint(e.Location);
            var previous = _pending.Kind == Tool.Pen ? _pending.Points[^1] : _pending.Points[0];
            var oldBounds = _pending.Bounds;
            if (_pending.Kind == Tool.Pen) { if (_pending.Points[^1] != p) _pending.Points.Add(p); }
            else _pending.Points[^1] = p;
            var changed = _pending.Kind == Tool.Pen
                ? Rectangle.FromLTRB(Math.Min(previous.X, p.X), Math.Min(previous.Y, p.Y), Math.Max(previous.X, p.X) + 1, Math.Max(previous.Y, p.Y) + 1)
                : Rectangle.Union(oldBounds, _pending.Bounds);
            changed.Inflate((int)(_pending.Width * 8 + 4), (int)(_pending.Width * 8 + 4));
            changed.Offset(_selection.Location); Invalidate(Rectangle.Intersect(changed, _selection)); return;
        }
        if (_dragging)
        {
            var previous = _selection;
            if (!_selected) _selection = ScreenCapture.Normalize(_anchor, e.Location, ClientRectangle);
            else if (_moving)
            {
                var x = Math.Clamp(_originalSelection.X + e.X - _dragStart.X, 0, Math.Max(0, Width - _originalSelection.Width));
                var y = Math.Clamp(_originalSelection.Y + e.Y - _dragStart.Y, 0, Math.Max(0, Height - _originalSelection.Height));
                _selection.Location = new(x, y);
            }
            else if (_resizeHandle >= 0) ResizeSelection(e.Location);
            if (_selected) _document?.SetCrop(_selection);
            _toolbar.Visible = _palette.Visible = false;
            InvalidateSelection(previous); InvalidateSelection(_selection);
            if (!_selected && _settings.Magnifier) { Invalidate(_lastMagnifier); _lastMagnifier = MagnifierBounds(); Invalidate(_lastMagnifier); }
        }
        else if (!_selected) UpdateHover();
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Right) { if (_selected) ResetSelection(); else Close(); return; }
        if (e.Button != MouseButtons.Left) return;
        Focus(); _mouse = e.Location;
        if (!_selected) { _anchor = _dragStart = e.Location; _originalSelection = _selection; _dragging = true; Capture = true; UpdateCaptureCursor(); return; }
        if (_tool == Tool.Select)
        {
            _resizeHandle = HitHandle(e.Location); _moving = _resizeHandle < 0 && _selection.Contains(e.Location);
            if (!_moving && _resizeHandle < 0) return;
            _originalSelection = _selection; _dragStart = e.Location; _dragging = true; Capture = true; UpdateCaptureCursor();
            return;
        }
        if (!_selection.Contains(e.Location)) return;
        if (_tool == Tool.Text)
        {
            using var dialog = new TextEntryDialog(_color);
            if (dialog.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.Value))
            {
                var annotation = new Annotation { Kind = Tool.Text, Text = dialog.Value, Color = _color, Width = _stroke };
                annotation.Points.Add(ImagePoint(e.Location)); _document?.Add(annotation); Invalidate(_selection);
            }
            return;
        }
        _pending = new() { Kind = _tool, Color = _color, Width = _stroke };
        _pending.Points.Add(ImagePoint(e.Location)); _pending.Points.Add(ImagePoint(e.Location)); Capture = true;
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        Capture = false;
        _mouse = e.Location;
        if (_pending is not null) { _document?.Add(_pending); _pending = null; UpdateCaptureCursor(); Invalidate(_selection); return; }
        if (!_dragging) return;
        _dragging = false;
        if (!_selected)
        {
            if (Math.Abs(e.X - _anchor.X) < 4 && Math.Abs(e.Y - _anchor.Y) < 4) _selection = _originalSelection;
            if (_selection.Width < 2 || _selection.Height < 2) { UpdateHover(); return; }
            _selected = true;
        }
        if (_selection.Width < 2 || _selection.Height < 2) _selection = _originalSelection;
        RebuildDocument(); _moving = false; _resizeHandle = -1; UpdateCaptureCursor(); PositionToolbar(); Invalidate();
    }
    protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); if (_selected && _tool == Tool.Select && _selection.Contains(e.Location)) { _dragging = false; Capture = false; Finish(); } }
    private Point ImagePoint(Point point) => new(Math.Clamp(point.X - _selection.Left, 0, Math.Max(0, _selection.Width - 1)), Math.Clamp(point.Y - _selection.Top, 0, Math.Max(0, _selection.Height - 1)));
    private Point[] Handles() => [new(_selection.Left, _selection.Top), new(_selection.Left + _selection.Width / 2, _selection.Top), new(_selection.Right, _selection.Top), new(_selection.Right, _selection.Top + _selection.Height / 2), new(_selection.Right, _selection.Bottom), new(_selection.Left + _selection.Width / 2, _selection.Bottom), new(_selection.Left, _selection.Bottom), new(_selection.Left, _selection.Top + _selection.Height / 2)];
    private int HitHandle(Point p)
    {
        var handles = Handles(); for (var i = 0; i < handles.Length; i++) if (Math.Abs(handles[i].X - p.X) <= 7 && Math.Abs(handles[i].Y - p.Y) <= 7) return i;
        return -1;
    }
    private void ResizeSelection(Point p)
    {
        var r = _originalSelection; var l = r.Left; var t = r.Top; var right = r.Right; var b = r.Bottom;
        if (_resizeHandle is 0 or 6 or 7) l = Math.Clamp(p.X, 0, right - 2);
        if (_resizeHandle is 0 or 1 or 2) t = Math.Clamp(p.Y, 0, b - 2);
        if (_resizeHandle is 2 or 3 or 4) right = Math.Clamp(p.X, l + 2, Width);
        if (_resizeHandle is 4 or 5 or 6) b = Math.Clamp(p.Y, t + 2, Height);
        _selection = Rectangle.FromLTRB(l, t, right, b);
    }
    private void RebuildDocument()
    {
        // The document borrows the frozen desktop. Cropping allocates pixels only when exporting.
        // Updating bounds retains both annotations and redo history without copying the screen.
        if (_document is null) _document = new(_desktop, _selection);
        else _document.SetCrop(_selection);
    }
    private void PositionToolbar()
    {
        // A native panel cannot span monitors at different DPI scales reliably; keep its geometry in desktop pixels.
        var gap = (int)(8 * _toolbarScale);
        _toolbar.Location = new(Math.Clamp(_selection.Right - _toolbar.Width, gap, Math.Max(gap, Width - _toolbar.Width - gap)), _selection.Bottom + _toolbar.Height + gap * 2 < Height ? _selection.Bottom + gap : Math.Max(gap, _selection.Top - _toolbar.Height - gap));
        _palette.Location = new(_toolbar.Left, _toolbar.Bottom + gap + _palette.Height < Height ? _toolbar.Bottom + gap : Math.Max(0, _toolbar.Top - _palette.Height - gap));
        _toolbar.Visible = true; _palette.Visible = _tool is not (Tool.Select or Tool.Mosaic);
    }
    private void ResetSelection()
    {
        _document?.Dispose(); _document = null; _selected = _dragging = _moving = false; _pending?.Dispose(); _pending = null;
        _toolbar.Visible = _palette.Visible = false; SetTool(Tool.Select); UpdateHover(); Invalidate();
    }
    private void Finish(bool saveAs = false, bool forceCopy = false)
    {
        if (!_selected || _document is null || _finishing) return;
        _finishing = true;
        try { using var image = _document.Render(); if (CompleteRequested?.Invoke(image, saveAs, forceCopy) == true) Close(); }
        finally { _finishing = false; }
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        if (!_selected) return base.ProcessCmdKey(ref msg, keyData);
        if (keyData == Keys.Enter) { Finish(); return true; }
        if (keyData == (Keys.Control | Keys.S)) { Finish(true); return true; }
        if (keyData == (Keys.Control | Keys.C)) { Finish(false, true); return true; }
        if (keyData == (Keys.Control | Keys.Z)) { _document?.Undo(); Invalidate(_selection); return true; }
        if (keyData == (Keys.Control | Keys.Y)) { _document?.Redo(); Invalidate(_selection); return true; }
        var tool = keyData switch { Keys.V => Tool.Select, Keys.R => Tool.Rectangle, Keys.O => Tool.Ellipse, Keys.A => Tool.Arrow, Keys.P => Tool.Pen, Keys.T => Tool.Text, Keys.M => Tool.Mosaic, _ => (Tool?)null };
        if (tool.HasValue) { SetTool(tool.Value); return true; }
        var key = keyData & Keys.KeyCode;
        if (key is Keys.Left or Keys.Right or Keys.Up or Keys.Down)
        {
            var step = (keyData & Keys.Shift) != 0 ? 10 : 1;
            var dx = key == Keys.Left ? -step : key == Keys.Right ? step : 0; var dy = key == Keys.Up ? -step : key == Keys.Down ? step : 0;
            var previous = _selection;
            _selection.Location = new(Math.Clamp(_selection.X + dx, 0, Width - _selection.Width), Math.Clamp(_selection.Y + dy, 0, Height - _selection.Height));
            if (_selection != previous) { RebuildDocument(); PositionToolbar(); InvalidateSelection(previous); InvalidateSelection(_selection); }
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Menu) { _windowOnly = true; UpdateHover(); } }
    protected override void OnKeyUp(KeyEventArgs e) { base.OnKeyUp(e); if (e.KeyCode == Keys.Menu) { _windowOnly = false; UpdateHover(); } }
    protected override void OnPaint(PaintEventArgs e)
    {
        PaintCount++; PaintedPixels += (long)e.ClipRectangle.Width * e.ClipRectangle.Height;
        // Bound backing storage to 1 MiB even on multiple 4K displays.
        // Only damaged rectangles are painted, using small flicker-free tiles.
        var dirty = Rectangle.Intersect(e.ClipRectangle, ClientRectangle);
        for (var y = dirty.Top; y < dirty.Bottom; y += 512)
            for (var x = dirty.Left; x < dirty.Right; x += 512)
            {
                var tile = new Rectangle(x, y, Math.Min(512, dirty.Right - x), Math.Min(512, dirty.Bottom - y));
                using var buffer = _paintBuffers.Allocate(e.Graphics, tile);
                var state = buffer.Graphics.Save();
                try { buffer.Graphics.SetClip(tile); PaintScene(buffer.Graphics, tile); }
                finally { buffer.Graphics.Restore(state); }
                buffer.Render(e.Graphics);
            }
    }
    private void PaintScene(Graphics g, Rectangle dirty)
    {
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(_desktop, dirty, dirty, GraphicsUnit.Pixel);
        g.CompositingMode = CompositingMode.SourceOver;
        // The selected pixels already have their final brightness. Blend only outside them.
        using (var shade = new SolidBrush(Color.FromArgb(112, 10, 21, 28)))
        {
            var bright = Rectangle.Intersect(_selection, dirty);
            if (bright.Width <= 0 || bright.Height <= 0) g.FillRectangle(shade, dirty);
            else
            {
                if (bright.Top > dirty.Top) g.FillRectangle(shade, dirty.X, dirty.Y, dirty.Width, bright.Top - dirty.Top);
                if (bright.Bottom < dirty.Bottom) g.FillRectangle(shade, dirty.X, bright.Bottom, dirty.Width, dirty.Bottom - bright.Bottom);
                if (bright.Left > dirty.Left) g.FillRectangle(shade, dirty.X, bright.Top, bright.Left - dirty.Left, bright.Height);
                if (bright.Right < dirty.Right) g.FillRectangle(shade, bright.Right, bright.Top, dirty.Right - bright.Right, bright.Height);
            }
        }
        if (_selection.Width > 0 && _selection.Height > 0)
        {
            var bright = Rectangle.Intersect(_selection, dirty);
            if (bright.Width > 0 && bright.Height > 0 && _selected && _document is not null)
            {
                var state = g.Save(); g.SetClip(_selection, CombineMode.Intersect); g.TranslateTransform(_selection.X, _selection.Y); g.SmoothingMode = SmoothingMode.AntiAlias;
                _document.Draw(g, _pending); g.Restore(state);
            }
            using var border = new Pen(Color.FromArgb(61, 208, 161), 2); g.DrawRectangle(border, _selection);
            if (_selected)
                foreach (var p in Handles()) { using var b = new SolidBrush(Color.White); g.FillRectangle(b, p.X - 3, p.Y - 3, 6, 6); g.DrawRectangle(border, p.X - 3, p.Y - 3, 6, 6); }
            var tag = $"{_selection.Width} × {_selection.Height} px";
            var label = new Rectangle(_selection.Left, _selection.Top >= 34 ? _selection.Top - 30 : _selection.Top + 8, 153, 25);
            label.X = Math.Clamp(label.X, 0, Math.Max(0, Width - label.Width));
            if (dirty.IntersectsWith(label)) { Theme.Fill(g, label, Color.FromArgb(233, 26, 39, 45), 6); Theme.Text(g, tag, label.X + 10, label.Y + 5, 12, Color.White); }
        }
        if (!_selected)
        {
            var hint = "拖动框选  ·  单击智能选区  ·  Alt 选择窗口  ·  Esc 取消";
            var hintBounds = new Rectangle(Math.Max(8, (Width - 484) / 2), 20, 484, 37);
            if (dirty.IntersectsWith(hintBounds)) { Theme.Fill(g, hintBounds, Color.FromArgb(236, 26, 39, 45), 10); Theme.Text(g, hint, hintBounds.X + 17, 31, 12, Color.White); }
            if (_settings.Magnifier && dirty.IntersectsWith(MagnifierBounds())) DrawMagnifier(g);
        }
    }
    private Rectangle MagnifierBounds()
    {
        var x = Math.Clamp(_mouse.X + 27, 0, Math.Max(0, Width - 172)); var y = Math.Clamp(_mouse.Y + 28, 0, Math.Max(0, Height - 183));
        if (x < _mouse.X + 15 && x + 172 > _mouse.X && _mouse.X > 180) x = _mouse.X - 189;
        if (y < _mouse.Y + 15 && y + 183 > _mouse.Y && _mouse.Y > 195) y = _mouse.Y - 198;
        return new(x, y, 172, 183);
    }
    private void DrawMagnifier(Graphics g)
    {
        var bounds = MagnifierBounds(); var x = bounds.X; var y = bounds.Y;
        Theme.Fill(g, new(x, y, 170, 181), Color.FromArgb(249, 250, 252), 9);
        var mx = Math.Clamp(_mouse.X, 0, _desktop.Width - 1); var my = Math.Clamp(_mouse.Y, 0, _desktop.Height - 1);
        var source = Rectangle.Intersect(new(mx - 10, my - 8, 21, 17), new(Point.Empty, _desktop.Size));
        var state = g.Save(); g.SetClip(new Rectangle(x + 6, y + 6, 158, 125), CombineMode.Intersect);
        g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
        var target = new Rectangle(x + 85 + (source.X - mx) * 8 - 4, y + 68 + (source.Y - my) * 8 - 4, source.Width * 8, source.Height * 8);
        g.DrawImage(_desktop, target, source, GraphicsUnit.Pixel); g.Restore(state);
        using (var shadow = new Pen(Color.FromArgb(190, 255, 255, 255), 3)) { g.DrawLine(shadow, x + 8, y + 68, x + 162, y + 68); g.DrawLine(shadow, x + 85, y + 8, x + 85, y + 127); }
        using (var p = new Pen(Theme.Green)) { g.DrawLine(p, x + 8, y + 68, x + 162, y + 68); g.DrawLine(p, x + 85, y + 8, x + 85, y + 127); g.DrawRectangle(p, x + 81, y + 64, 8, 8); }
        var pixel = _desktop.GetPixel(mx, my);
        Theme.Text(g, $"X {mx + _virtualBounds.X}   Y {my + _virtualBounds.Y}", x + 10, y + 139, 10, Theme.Ink);
        Theme.Text(g, $"#{pixel.R:X2}{pixel.G:X2}{pixel.B:X2}   ·   8×", x + 10, y + 158, 10, Theme.Muted);
    }

    // Deterministic app-level interaction used by the integration harness, without injecting desktop input.
    internal void TestSelect(Point start, Point end) { OnMouseDown(new(MouseButtons.Left, 1, start.X, start.Y, 0)); OnMouseMove(new(MouseButtons.Left, 0, end.X, end.Y, 0)); OnMouseUp(new(MouseButtons.Left, 1, end.X, end.Y, 0)); }
    internal void TestHover(Point point) { _mouse = point; UpdateHover(); }
    internal void TestTool(Tool tool) => SetTool(tool);
    internal void TestKey(Keys key) { var message = Message.Create(Handle, 0, IntPtr.Zero, IntPtr.Zero); ProcessCmdKey(ref message, key); }
    internal void TestPaint(Graphics graphics, Rectangle clip)
    {
        var state = graphics.Save();
        try { graphics.SetClip(clip); OnPaint(new PaintEventArgs(graphics, clip)); }
        finally { graphics.Restore(state); }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayChanged; Cursor = Cursors.Arrow; _precisionCursor?.Dispose(); _precisionCursor = null; _tips.Dispose(); _paintBuffers.Dispose(); _pending?.Dispose(); _pending = null; _document?.Dispose(); _desktop.Dispose(); }
        base.Dispose(disposing);
    }
}

internal sealed class TextEntryDialog : DpiDialog
{
    private readonly TextBox _text;
    internal string Value => _text.Text;
    internal TextEntryDialog(Color color) : base(new(410, 206))
    {
        Text = "添加文字"; ClientSize = new(410, 206); FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        BackColor = Color.White; AutoScaleMode = AutoScaleMode.None;
        _text = new TextBox { Bounds = new(20, 20, 370, 118), Multiline = true, AcceptsReturn = true, Font = new Font("Microsoft YaHei UI", 13), ForeColor = Theme.Ink, MaxLength = 2000, ScrollBars = ScrollBars.Vertical, AccessibleName = "标注文字" }; Controls.Add(_text);
        var ok = new FlatButton("添加", "check") { Bounds = new(276, 153, 113, 36), Primary = true, DialogResult = DialogResult.OK }; Controls.Add(ok);
        var cancel = new FlatButton("取消") { Bounds = new(179, 153, 82, 36), DialogResult = DialogResult.Cancel }; Controls.Add(cancel); CancelButton = cancel;
        Shown += (_, _) => _text.Focus();
    }
}
