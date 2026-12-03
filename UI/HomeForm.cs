using System.Drawing.Drawing2D;
using QingSnap.Core;

namespace QingSnap.UI;

internal sealed class HomeForm : Form
{
    private readonly CaptureApp _app;
    private readonly List<Control> _homeControls = [], _settingsControls = [], _guideControls = [];
    private readonly FlatButton[] _navigation;
    private readonly FlatButton _shortcut;
    private readonly Toggle _startup, _smart, _magnifier, _clipboard, _autoSave, _homeStartup, _homeClipboard;
    private int _page;
    private string _notice = "";
    private readonly ToolTip _tips = new();
    private float _layoutScale = 1;
    private Icon? _ownedIcon;

    internal HomeForm(CaptureApp app)
    {
        _app = app; Text = "轻截 · QingSnap"; Icon = _ownedIcon = Theme.CreateIcon();
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new(1020, 730); FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen; BackColor = Theme.Background;
        DoubleBuffered = true; MaximizeBox = false; KeyPreview = true;
        _navigation = [Button("截屏工作台", "home", 16, 144, 164, 44, () => SetPage(0)), Button("偏好设置", "settings", 16, 198, 164, 44, () => SetPage(1)), Button("使用指南", "info", 16, 252, 164, 44, () => SetPage(2))];
        foreach (var button in _navigation) button.BackColor = Color.White;
        Button("", "minimize", 928, 14, 34, 30, () => WindowState = FormWindowState.Minimized);
        var close = Button("", "close", 970, 14, 34, 30, Close); close.AccessibleName = "关闭到系统托盘"; _tips.SetToolTip(close, "收起到托盘，快捷键仍可截图");
        Button("截图文件夹", "folder", 16, 621, 164, 42, _app.OpenSaveDirectory);
        var start = Button("开始截图", "capture", 262, 284, 155, 44, _app.StartCapture); start.Primary = true; _homeControls.Add(start);
        var shortcutLink = Button(app.Settings.Shortcut, "keyboard", 431, 284, 198, 44, () => SetPage(1)); shortcutLink.BackColor = Color.FromArgb(234, 244, 239); shortcutLink.ForeColor = Theme.Green; _homeControls.Add(shortcutLink);
        _homeStartup = Switch("开机自启动", 910, 544, Startup.Enabled, value => ChangeStartup(value)); _homeControls.Add(_homeStartup);
        _homeClipboard = Switch("截图自动复制", 910, 602, app.Settings.CopyToClipboard, value => { app.Settings.CopyToClipboard = value; app.SaveSettings(); Sync(); }); _homeControls.Add(_homeClipboard);
        var allSettings = Button("全部设置", "next", 847, 490, 118, 32, () => SetPage(1)); allSettings.BackColor = Color.White; allSettings.ForeColor = Theme.Green; _homeControls.Add(allSettings);

        _shortcut = Button(app.Settings.Shortcut, "keyboard", 752, 159, 199, 38, ChangeShortcut); _shortcut.FillColor = Theme.Background; _settingsControls.Add(_shortcut);
        _startup = AddSettingSwitch("开机自启动", 237, Startup.Enabled, ChangeStartup);
        _smart = AddSettingSwitch("智能识别选区", 309, app.Settings.SmartSelection, v => { app.Settings.SmartSelection = v; app.SaveSettings(); });
        _magnifier = AddSettingSwitch("像素放大镜", 381, app.Settings.Magnifier, v => { app.Settings.Magnifier = v; app.SaveSettings(); });
        _clipboard = AddSettingSwitch("自动复制到剪贴板", 453, app.Settings.CopyToClipboard, v => { app.Settings.CopyToClipboard = v; app.SaveSettings(); Sync(); });
        _autoSave = AddSettingSwitch("完成后自动保存", 525, app.Settings.AutoSave, v => { app.Settings.AutoSave = v; app.SaveSettings(); });
        var folder = Button("更改位置", "folder", 812, 609, 139, 38, ChooseDirectory); _settingsControls.Add(folder);
        var guideCapture = Button("试着截一张", "capture", 265, 608, 165, 42, _app.StartCapture); guideCapture.Primary = true; _guideControls.Add(guideCapture);
        SetPage(0);
        MouseDown += (_, e) => { if (e.Button == MouseButtons.Left && e.Y < 65 * _layoutScale) { Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); } };
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e); ApplyDpi(DeviceDpi / 96f);
    }
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e); ApplyDpi(e.DeviceDpiNew / 96f); FitToScreen(false);
    }
    protected override void OnShown(EventArgs e) { base.OnShown(e); FitToScreen(true); }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        // Minimizing returns to the tiny resident host and releases the dashboard process.
        if (WindowState == FormWindowState.Minimized && IsHandleCreated) BeginInvoke(Close);
    }
    private void FitToScreen(bool center)
    {
        var area = Screen.FromHandle(Handle).WorkingArea;
        Location = center
            ? new(area.Left + Math.Max(0, (area.Width - Width) / 2), area.Top + Math.Max(0, (area.Height - Height) / 2))
            : new(Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - Width)), Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - Height)));
    }
    private void ApplyDpi(float scale)
    {
        var area = Screen.FromHandle(Handle).WorkingArea;
        scale = Math.Min(scale, Math.Min((area.Width - 24) / 1020f, (area.Height - 24) / 730f));
        var ratio = scale / _layoutScale;
        if (Math.Abs(ratio - 1) > .001)
        {
            foreach (Control control in Controls) control.Bounds = new((int)Math.Round(control.Left * ratio), (int)Math.Round(control.Top * ratio), (int)Math.Round(control.Width * ratio), (int)Math.Round(control.Height * ratio));
            ClientSize = new((int)(1020 * scale), (int)(730 * scale)); _layoutScale = scale;
        }
        foreach (Control control in Controls)
        {
            if (control is FlatButton button) button.RenderScale = scale;
            else if (control is Toggle toggle) toggle.RenderScale = scale;
        }
        using var path = Theme.Round(ClientRectangle, 16 * scale);
        var previous = Region; Region = new Region(path); previous?.Dispose(); Invalidate(true);
    }

    private FlatButton Button(string text, string icon, int x, int y, int w, int h, Action click)
    {
        var b = new FlatButton(text, icon) { Bounds = new(x, y, w, h), BackColor = Theme.Background };
        b.Click += (_, _) => click(); Controls.Add(b); return b;
    }
    private Toggle Switch(string name, int x, int y, bool value, Action<bool> changed)
    {
        var toggle = new Toggle(name) { Location = new(x, y), Checked = value, BackColor = Color.White };
        toggle.Click += (_, _) => changed(toggle.Checked); Controls.Add(toggle); return toggle;
    }
    private Toggle AddSettingSwitch(string name, int y, bool value, Action<bool> changed)
    {
        var toggle = Switch(name, 909, y, value, changed); _settingsControls.Add(toggle); return toggle;
    }
    internal void SetPage(int page)
    {
        _page = page;
        foreach (var c in _homeControls) c.Visible = page == 0;
        foreach (var c in _settingsControls) c.Visible = page == 1;
        foreach (var c in _guideControls) c.Visible = page == 2;
        for (var i = 0; i < _navigation.Length; i++) { _navigation[i].Selected = i == page; _navigation[i].Invalidate(); }
        Invalidate();
    }
    private void ChangeStartup(bool value)
    {
        try { Startup.Set(value); _notice = value ? "已开启：登录 Windows 后在托盘静默待命。" : "已关闭开机自启动。"; }
        catch (Exception e) { _notice = "自启动设置未能保存：" + e.Message; }
        Sync();
    }
    private void Sync()
    {
        _startup.Checked = _homeStartup.Checked = Startup.Enabled;
        _clipboard.Checked = _homeClipboard.Checked = _app.Settings.CopyToClipboard;
        _shortcut.Text = _app.Settings.Shortcut;
        foreach (var b in _homeControls.OfType<FlatButton>().Where(x => x.Glyph == "keyboard")) b.Text = _app.Settings.Shortcut;
        Invalidate(true);
    }
    private void ChangeShortcut()
    {
        _app.CaptureSuspended = true;
        try
        {
            using var dialog = new ShortcutDialog(_app);
            if (dialog.ShowDialog(this) == DialogResult.OK) { _notice = "快捷键已更新，在其他应用中也能使用。"; Sync(); }
        }
        finally { _app.CaptureSuspended = false; }
    }
    private void ChooseDirectory()
    {
        using var dialog = new FolderBrowserDialog { Description = "选择截图保存位置", UseDescriptionForTitle = true, SelectedPath = _app.Settings.SaveDirectory };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        _app.Settings.SaveDirectory = dialog.SelectedPath; _app.SaveSettings(); _notice = "保存位置已更新。"; Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); var g = e.Graphics; var state = g.Save();
        try
        {
        Theme.Prepare(g); g.ScaleTransform(_layoutScale, _layoutScale);
        using (var brush = new SolidBrush(Color.White)) g.FillRectangle(brush, 0, 0, 196, 730);
        using (var p = new Pen(Theme.Line)) { g.DrawLine(p, 196, 0, 196, 730); g.DrawLine(p, 22, 606, 174, 606); }
        Theme.Fill(g, new(25, 32, 42, 42), Theme.Green, 13); Theme.Icon(g, "capture", new(35, 42, 22, 22), Color.White, 2);
        Theme.Text(g, "轻截", 79, 32, 24, Theme.Ink, FontStyle.Bold); Theme.Text(g, "QING SNAP", 81, 62, 9, Theme.Muted, FontStyle.Bold);
        Theme.Fill(g, new(25, 526, 146, 60), Theme.Pale, 12); Theme.Icon(g, "leaf", new(36, 539, 20, 20), Theme.Green);
        Theme.Text(g, "轻量，常伴左右", 64, 537, 11, Theme.Green, FontStyle.Bold); Theme.Text(g, "按需截图 · 本地处理", 37, 561, 10, Theme.Green);
        Theme.Text(g, "QingSnap  /  v1.0.2", 26, 690, 10, Theme.Muted);
        Theme.Text(g, _page == 0 ? "工作台  /  截取你的好时刻" : _page == 1 ? "工作台  /  偏好设置" : "工作台  /  使用指南", 236, 27, 11, Theme.Muted);
        Theme.Fill(g, new(838, 68, 141, 28), Theme.Pale, 14);
        using (var dot = new SolidBrush(Theme.Green)) g.FillEllipse(dot, 851, 79, 6, 6);
        Theme.Text(g, _app.HotkeyReady ? "全局快捷键已就绪" : "请设置全局快捷键", 865, 75, 10, Theme.Green);
        if (_page == 0) PaintHome(g); else if (_page == 1) PaintSettings(g); else PaintGuide(g);
        Theme.Text(g, _notice.Length == 0 ? "截图只留在你的设备上。轻截无需联网，也无需登录。" : _notice, 237, 690, 11, _notice.Length > 0 ? Theme.Green : Theme.Muted);
        }
        finally { g.Restore(state); }
    }
    private void PaintHome(Graphics g)
    {
        Theme.Text(g, "每一刻，都值得好好截取。", 236, 69, 25, Theme.Ink, FontStyle.Bold);
        using (var path = Theme.Round(new(236, 125, 743, 227), 18))
        using (var brush = new LinearGradientBrush(new Rectangle(236, 125, 743, 227), Color.FromArgb(227, 241, 232), Color.FromArgb(241, 247, 239), 20f)) g.FillPath(brush, path);
        Theme.Text(g, "LESS FRICTION. MORE INSPIRATION.", 264, 153, 9, Theme.Green, FontStyle.Bold);
        Theme.Text(g, "轻一点，\n截好每一刻。", 260, 183, 29, Color.FromArgb(28, 76, 59), FontStyle.Bold);
        PaintIllustration(g);
        Feature(g, 236, "cursor", "智能选区", "窗口与控件，悬停即识别", Color.FromArgb(232, 240, 254), Color.FromArgb(85, 121, 184));
        Feature(g, 490, "zoom", "像素放大", "细节看得清，边界选得准", Color.FromArgb(241, 233, 251), Color.FromArgb(148, 108, 178));
        Feature(g, 744, "pen", "即截即编辑", "标注、马赛克，一步完成", Color.FromArgb(255, 239, 222), Color.FromArgb(196, 137, 64));
        Theme.Fill(g, new(236, 485, 743, 166), Color.White, 15); Theme.Border(g, new(236, 485, 743, 166), Theme.Line, 15);
        Theme.Text(g, "让截图更顺手", 260, 500, 14, Theme.Ink, FontStyle.Bold);
        Row(g, 544, "power", "开机自启动", "登录 Windows 后安静待命，随时唤起");
        using (var p = new Pen(Theme.Line)) g.DrawLine(p, 261, 585, 955, 585);
        Row(g, 602, "copy", "截图自动复制", "完成后直接粘贴到聊天、文档或笔记");
        Theme.Text(g, "小提示：截屏时拖动框选，双击或按 Enter 完成。Esc 随时退出。", 247, 662, 11, Theme.Muted);
    }
    private static void PaintIllustration(Graphics g)
    {
        Theme.Fill(g, new(707, 166, 213, 130), Color.FromArgb(204, 225, 211), 13);
        Theme.Fill(g, new(695, 153, 213, 130), Color.White, 12); Theme.Border(g, new(695, 153, 213, 130), Color.FromArgb(211, 228, 216), 12);
        for (var i = 0; i < 3; i++) { using var b = new SolidBrush(i == 0 ? Color.FromArgb(222, 171, 159) : i == 1 ? Color.FromArgb(230, 207, 159) : Color.FromArgb(166, 202, 174)); g.FillEllipse(b, 709 + i * 12, 166, 5, 5); }
        using (var line = new Pen(Theme.Line)) g.DrawLine(line, 696, 184, 907, 184);
        Theme.Fill(g, new(709, 197, 50, 70), Color.FromArgb(243, 246, 241), 5);
        Theme.Fill(g, new(770, 197, 121, 11), Color.FromArgb(234, 239, 233), 4);
        Theme.Fill(g, new(770, 217, 98, 6), Color.FromArgb(238, 242, 236), 3);
        Theme.Fill(g, new(770, 232, 110, 6), Color.FromArgb(238, 242, 236), 3);
        Theme.Fill(g, new(765, 193, 132, 76), Color.FromArgb(16, 32, 124, 99), 1);
        using (var p = new Pen(Theme.Green, 1.5f) { DashStyle = DashStyle.Dash }) g.DrawRectangle(p, 765, 193, 132, 76);
        foreach (var point in new Point[] { new(765, 193), new(897, 193), new(765, 269), new(897, 269) }) { using var b = new SolidBrush(Color.White); g.FillRectangle(b, point.X - 3, point.Y - 3, 6, 6); using var p = new Pen(Theme.Green); g.DrawRectangle(p, point.X - 3, point.Y - 3, 6, 6); }
        Theme.Fill(g, new(803, 280, 102, 29), Theme.Green, 8); Theme.Icon(g, "check", new(815, 286, 15, 15), Color.White); Theme.Text(g, "美好，已捕捉", 836, 289, 9, Color.White);
        Theme.Icon(g, "cursor", new(881, 249, 29, 29), Color.FromArgb(28, 76, 59), 2.3f);
    }
    private static void Feature(Graphics g, int x, string icon, string title, string description, Color pale, Color accent)
    {
        Theme.Fill(g, new(x, 372, 235, 92), Color.White, 14); Theme.Border(g, new(x, 372, 235, 92), Theme.Line, 14);
        Theme.Fill(g, new(x + 17, 389, 34, 34), pale, 10); Theme.Icon(g, icon, new(x + 25, 397, 18, 18), accent);
        Theme.Text(g, title, x + 64, 390, 14, Theme.Ink, FontStyle.Bold); Theme.Text(g, description, x + 17, 435, 11, Theme.Muted);
    }
    private static void Row(Graphics g, int y, string icon, string title, string description)
    {
        Theme.Icon(g, icon, new(264, y + 2, 21, 21), Theme.Muted);
        Theme.Text(g, title, 301, y - 3, 13, Theme.Ink, FontStyle.Bold); Theme.Text(g, description, 301, y + 19, 10, Theme.Muted);
    }
    private void PaintSettings(Graphics g)
    {
        Theme.Text(g, "按你的习惯，恰到好处。", 236, 69, 25, Theme.Ink, FontStyle.Bold);
        Theme.Fill(g, new(236, 131, 743, 451), Color.White, 15); Theme.Border(g, new(236, 131, 743, 451), Theme.Line, 15);
        Row(g, 163, "keyboard", "全局截图快捷键", "点击右侧后按下组合键，支持 Ctrl + 空格");
        Row(g, 237, "power", "开机自启动", "登录 Windows 后启动，直接进入系统托盘");
        Row(g, 309, "cursor", "智能识别选区", "自动圈定鼠标下的窗口与原生控件；按住 Alt 选整个窗口");
        Row(g, 381, "zoom", "像素放大镜", "选区时放大指针周围像素，同时显示坐标与色值");
        Row(g, 453, "copy", "自动复制到剪贴板", "完成后复制最终图片，保留你的全部标注");
        Row(g, 525, "save", "完成后自动保存", "点击完成时，额外保存一份 PNG 图片");
        using (var p = new Pen(Theme.Line)) for (var y = 215; y <= 503; y += 72) g.DrawLine(p, 261, y, 955, y);
        Theme.Fill(g, new(236, 596, 743, 68), Color.White, 14); Theme.Border(g, new(236, 596, 743, 68), Theme.Line, 14);
        Theme.Icon(g, "folder", new(264, 611, 21, 21), Theme.Green); Theme.Text(g, "图片保存位置", 301, 608, 12, Theme.Ink, FontStyle.Bold);
        using var font = Theme.Font(10); using var brush = new SolidBrush(Theme.Muted);
        using var format = new StringFormat { Trimming = StringTrimming.EllipsisPath, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(_app.Settings.SaveDirectory, font, brush, new RectangleF(301, 631, 485, 18), format);
    }
    private static void PaintGuide(Graphics g)
    {
        Theme.Text(g, "三步，把画面留下。", 236, 69, 25, Theme.Ink, FontStyle.Bold);
        Theme.Fill(g, new(236, 131, 743, 537), Color.White, 16); Theme.Border(g, new(236, 131, 743, 537), Theme.Line, 16);
        var rows = new[] { ("01", "唤起截图", "按你设置的全局快捷键，或从托盘选择「开始截图」。"), ("02", "选中想要的画面", "悬停自动选区，单击确认；也可以按住左键自由框选。\n选定后拖动内部移动选区，拖动边角调整大小。"), ("03", "标注，然后完成", "用矩形、椭圆、箭头、画笔、文字或马赛克编辑。\n按 Enter 完成；自动复制开启时，可直接 Ctrl + V 粘贴。") };
        var y = 158;
        foreach (var row in rows) { Theme.Fill(g, new(263, y, 42, 42), Theme.Pale, 13); Theme.Text(g, row.Item1, 274, y + 12, 14, Theme.Green, FontStyle.Bold); Theme.Text(g, row.Item2, 326, y, 17, Theme.Ink, FontStyle.Bold); Theme.Text(g, row.Item3, 326, y + 34, 12, Theme.Muted); y += 119; }
        Theme.Fill(g, new(263, 525, 687, 65), Theme.Background, 11);
        Theme.Text(g, "Enter  完成    Ctrl + S  另存为    Ctrl + C  复制并完成    Esc  取消", 280, 540, 11, Theme.Ink);
        Theme.Text(g, "Ctrl + Z  撤销    Ctrl + Y  重做    方向键  微调选区（Shift 加速）", 280, 564, 11, Theme.Muted);
    }
    internal void PaintControlBackground(Graphics g, Rectangle childBounds)
    {
        var state = g.Save();
        try
        {
            g.ScaleTransform(_layoutScale, _layoutScale);
            var child = new RectangleF(childBounds.X / _layoutScale, childBounds.Y / _layoutScale, childBounds.Width / _layoutScale, childBounds.Height / _layoutScale);
            using var white = new SolidBrush(Color.White);
            if (child.Left < 196) g.FillRectangle(white, 0, 0, 196, 730);
            if (_page == 0)
            {
                if (child.IntersectsWith(new(236, 125, 743, 227)))
                {
                    using var path = Theme.Round(new(236, 125, 743, 227), 18);
                    using var brush = new LinearGradientBrush(new Rectangle(236, 125, 743, 227), Color.FromArgb(227, 241, 232), Color.FromArgb(241, 247, 239), 20f);
                    g.FillPath(brush, path);
                }
                if (child.IntersectsWith(new(236, 485, 743, 166))) Theme.Fill(g, new(236, 485, 743, 166), Color.White, 15);
            }
            else if (_page == 1)
            {
                if (child.IntersectsWith(new(236, 131, 743, 451))) Theme.Fill(g, new(236, 131, 743, 451), Color.White, 15);
                if (child.IntersectsWith(new(236, 596, 743, 68))) Theme.Fill(g, new(236, 596, 743, 68), Color.White, 14);
            }
            else if (child.IntersectsWith(new(236, 131, 743, 537))) Theme.Fill(g, new(236, 131, 743, 537), Color.White, 16);
        }
        finally { g.Restore(state); }
    }
    internal void TestDpiLayout(int dpi) { ApplyDpi(dpi / 96f); FitToScreen(true); Invalidate(true); }
    protected override void Dispose(bool disposing)
    {
        if (disposing) _tips.Dispose();
        base.Dispose(disposing);
        // Form.Icon falls back to a shared system icon after clearing it. Only free our own icon,
        // and only after the window has stopped using its handle. Dispose may be called twice.
        if (disposing) { _ownedIcon?.Dispose(); _ownedIcon = null; }
    }
}
