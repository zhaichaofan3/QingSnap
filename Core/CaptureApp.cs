using System.Diagnostics;
using QingSnap.UI;

namespace QingSnap.Core;

internal sealed class CaptureApp : ApplicationContext
{
    private readonly SettingsStore _store;
    private readonly HotkeyWindow _hotkeys;
    private readonly NotifyIcon? _tray;
    private readonly ContextMenuStrip? _menu;
    private HomeForm? _home;
    private CaptureOverlay? _overlay;
    private bool _capturing, _exiting;
    private uint _registeredModifiers;
    private Keys _registeredKey;
    private readonly bool _hosted;
    private readonly IntPtr _hostWindow;
    internal AppSettings Settings { get; }
    internal bool HotkeyReady { get; private set; }
    internal bool CaptureSuspended { get; set; }

    internal CaptureApp(bool startup, SettingsStore? store = null, bool testing = false, bool hosted = false)
    {
        _hosted = hosted; _hostWindow = hosted ? Native.FindWindow("QingSnap.NativeHost.v1", null) : IntPtr.Zero;
        if (hosted && _hostWindow == IntPtr.Zero) throw new InvalidOperationException("请运行同文件夹内的 QingSnap.exe。");
        _store = store ?? new(); Settings = _store.Load();
        _hotkeys = new(hosted); _hotkeys.CaptureRequested += StartCapture; _hotkeys.CommandRequested += HandleCommand;
        if (!hosted && !testing)
        {
        _menu = new ContextMenuStrip { Font = new Font("Microsoft YaHei UI", 10), ShowImageMargin = false };
        _menu.Items.Add("开始截图", null, (_, _) => StartCapture());
        _menu.Items.Add("打开工作台", null, (_, _) => ShowHome());
        _menu.Items.Add("偏好设置", null, (_, _) => { ShowHome(); _home?.SetPage(1); });
        _menu.Items.Add("打开截图文件夹", null, (_, _) => OpenSaveDirectory());
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("退出轻截", null, (_, _) => Exit());
        _tray = new() { Icon = Theme.CreateIcon(), Text = "轻截 · 随时截取好时刻", ContextMenuStrip = _menu, Visible = !testing && !hosted };
        _tray.DoubleClick += (_, _) => ShowHome();
        }
        if (hosted)
        {
            var registered = Native.SendMessage(_hostWindow, (int)Native.HostMessage, (IntPtr)2, IntPtr.Zero).ToInt32();
            HotkeyReady = registered != 0;
            if (HotkeyReady) { _registeredModifiers = Settings.Modifiers = (uint)(registered >> 16) & 15; _registeredKey = Settings.Key = (Keys)(registered & 0xFFFF); }
        }
        else if (!testing)
        {
            HotkeyReady = ChangeHotkey(Settings.Modifiers, Settings.Key);
            if (!HotkeyReady)
            {
                var requested = Settings.Shortcut;
                if (ChangeHotkey(Native.MOD_CONTROL | Native.MOD_SHIFT, Keys.A))
                    Notify($"{requested} 已被占用，已改用 {Settings.Shortcut}。可在偏好设置中更改。");
                else Notify("默认快捷键已被占用，请从托盘打开偏好设置并更换。");
            }
            if (!startup) ShowHome();
            if (_store.LoadWarning is not null) Notify(_store.LoadWarning);
        }
    }

    internal bool ChangeHotkey(uint modifiers, Keys key)
    {
        if (HotkeyReady && _registeredModifiers == modifiers && _registeredKey == key) return true;
        if (_hosted)
        {
            if (!HotkeyWindow.IsValid(modifiers, key) || Native.SendMessage(_hostWindow, (int)Native.HostMessage, (IntPtr)1, (IntPtr)((modifiers << 16) | (uint)key)) == IntPtr.Zero) return false;
        }
        else if (!_hotkeys.TryRegister(modifiers, key)) return false;
        _registeredModifiers = Settings.Modifiers = modifiers; _registeredKey = Settings.Key = key;
        HotkeyReady = true; SaveSettings(); if (_menu is not null) _menu.Items[0].Text = "开始截图    " + Settings.Shortcut;
        return true;
    }
    internal void SaveSettings()
    {
        try { _store.Save(Settings); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Notify("设置未能保存：" + e.Message); }
    }
    internal void ShowHome()
    {
        if (_exiting || _capturing) return;
        if (_home is null || _home.IsDisposed)
        {
            _home = new(this); _home.FormClosed += (_, _) => { _home = null; if (_hosted && !_capturing) Exit(); }; _home.Show();
        }
        _home.WindowState = FormWindowState.Normal; _home.Show(); _home.Activate();
    }
    internal async void StartCapture()
    {
        if (_capturing || _exiting || CaptureSuspended) return;
        _capturing = true;
        var returnHome = _home is { Visible: true };
        var completed = false;
        // Release the dashboard before allocating the screenshot. Recreate it only after cancellation.
        _home?.Close(); _home = null;
        Bitmap? screenshot = null;
        try
        {
            // Let the compositor remove our own dashboard before reading the desktop.
            if (returnHome) await Task.Delay(80);
            if (_exiting) return;
            Native.DwmFlush();
            var bounds = SystemInformation.VirtualScreen;
            var windows = Settings.SmartSelection ? ScreenCapture.Windows(bounds) : [];
            screenshot = ScreenCapture.Grab(bounds);
            _overlay = new(screenshot, bounds, windows, Settings);
            screenshot = null; // Overlay owns the desktop bitmap from this point.
            _overlay.CompleteRequested = (image, saveAs, copy) =>
            {
                var success = CompleteCapture(image, saveAs, copy, _overlay);
                if (success) completed = true;
                return success;
            };
            _overlay.ShowDialog();
        }
        catch (Exception e) { Program.Log(e.ToString()); Notify("截图没有完成：" + e.Message); }
        finally
        {
            screenshot?.Dispose(); _overlay?.Dispose(); _overlay = null;
            _capturing = false;
            if (!_exiting)
            {
                if (!completed && returnHome) ShowHome();
                else { _home?.Close(); _home = null; if (_hosted) Exit(); }
            }
        }
    }
    private bool CompleteCapture(Bitmap image, bool saveAs, bool forceCopy, IWin32Window? owner)
    {
        string? path = null;
        try
        {
            if (saveAs)
            {
                using var dialog = new SaveFileDialog
                {
                    Title = "保存截图", FileName = $"轻截_{DateTime.Now:yyyyMMdd_HHmmss}.png",
                    InitialDirectory = Directory.Exists(Settings.SaveDirectory) ? Settings.SaveDirectory : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                    Filter = "PNG 图片（无损）|*.png|JPEG 图片|*.jpg", DefaultExt = "png", AddExtension = true, OverwritePrompt = true
                };
                if (dialog.ShowDialog(owner) != DialogResult.OK) return false;
                ScreenCapture.SaveTo(image, dialog.FileName); path = dialog.FileName;
            }
            else if (Settings.AutoSave) path = ScreenCapture.Save(image, Settings.SaveDirectory);

            var copy = forceCopy || Settings.CopyToClipboard;
            // With both automatic destinations off, completing still offers a real output.
            if (!copy && path is null) return CompleteCapture(image, true, false, owner);
            if (copy)
            {
                var data = new DataObject(); data.SetImage(image);
                Clipboard.SetDataObject(data, true, 6, 50);
            }
            Settings.CaptureCount++; if (path is not null) Settings.LastSavedFile = path; SaveSettings();
            Notify(copy && path is not null ? "截图已复制到剪贴板，并已保存。" : copy ? "截图已复制到剪贴板，按 Ctrl + V 即可粘贴。" : "截图已保存到：" + path);
            return true;
        }
        catch (Exception e)
        {
            Program.Log(e.ToString());
            MessageBox.Show(owner, (path is not null ? "图片已经保存，但后续操作未完成。\n" : "操作未完成，选区和标注已保留。\n") + e.Message + "\n可以重试复制，或点击保存换一个位置。", "轻截", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }
    internal void OpenSaveDirectory()
    {
        try { Directory.CreateDirectory(Settings.SaveDirectory); Process.Start(new ProcessStartInfo("explorer.exe", Settings.SaveDirectory) { UseShellExecute = true }); }
        catch (Exception e) { Notify("无法打开文件夹：" + e.Message); }
    }
    private void Notify(string message)
    {
        if (_exiting) return;
        if (_hosted) { HostNotify(message); return; }
        if (_tray is not null) { _tray.BalloonTipTitle = "轻截"; _tray.BalloonTipText = message; _tray.BalloonTipIcon = ToolTipIcon.Info; _tray.ShowBalloonTip(2500); }
    }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct CopyData { internal IntPtr Id; internal int Length; internal IntPtr Text; }
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendCopyData(IntPtr window, int message, IntPtr parameter, ref CopyData data);
    private void HostNotify(string message)
    {
        var pointer = System.Runtime.InteropServices.Marshal.StringToHGlobalUni(message);
        try { var data = new CopyData { Id = (IntPtr)2, Length = (message.Length + 1) * 2, Text = pointer }; SendCopyData(_hostWindow, 0x004A, _hotkeys.Handle, ref data); }
        finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(pointer); }
    }
    internal void HandleCommand(int command)
    {
        if (_exiting) return;
        if (command == 1) { StartCapture(); return; }
        if (command == 4) { OpenSaveDirectory(); if (_hosted && _home is null && !_capturing) Exit(); return; }
        if (command == 5) { Exit(); return; }
        ShowHome(); if (command == 3) _home?.SetPage(1);
    }
    internal void Exit()
    {
        _exiting = true; _overlay?.Close(); _home?.Close(); if (_tray is not null) _tray.Visible = false; ExitThread();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_tray is not null) { _tray.Visible = false; _tray.Icon?.Dispose(); _tray.Dispose(); }
            _menu?.Dispose(); _hotkeys.Dispose(); _home?.Dispose(); _overlay?.Dispose();
        }
        base.Dispose(disposing);
    }
}
