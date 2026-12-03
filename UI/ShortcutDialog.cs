using QingSnap.Core;
using System.Runtime.InteropServices;

namespace QingSnap.UI;

internal sealed class ShortcutDialog : DpiDialog
{
    private readonly CaptureApp _app;
    private readonly Label _value, _status;
    private uint _modifiers;
    private Keys _key;
    private readonly KeyboardProc _keyboardProc;
    private IntPtr _keyboardHook;
    private delegate IntPtr KeyboardProc(int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int type, KeyboardProc callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
    internal ShortcutDialog(CaptureApp app) : base(new(445, 238))
    {
        _app = app; _keyboardProc = RecordKeyboard; Text = "设置截图快捷键"; FormBorderStyle = FormBorderStyle.FixedDialog;
        ClientSize = new(445, 238); StartPosition = FormStartPosition.CenterParent; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        BackColor = Color.White; KeyPreview = true; AutoScaleMode = AutoScaleMode.None;
        Controls.Add(new Label { Text = "按下你想使用的组合键", Bounds = new(25, 23, 380, 30), Font = new Font("Microsoft YaHei UI", 12, FontStyle.Bold), ForeColor = Theme.Ink });
        _value = new Label { Text = "例如 Ctrl + 空格", Bounds = new(25, 66, 395, 53), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Microsoft YaHei UI", 15, FontStyle.Bold), BackColor = Theme.Pale, ForeColor = Theme.Green }; Controls.Add(_value);
        _status = new Label { Text = "至少包含 Ctrl、Alt、Shift 或 Win 之一。Esc 取消。", Bounds = new(25, 132, 395, 36), ForeColor = Theme.Muted }; Controls.Add(_status);
        var save = new FlatButton("保存快捷键", "check") { Bounds = new(270, 179, 150, 38), Primary = true }; save.Click += (_, _) => Save(); Controls.Add(save);
        var cancel = new FlatButton("取消") { Bounds = new(175, 179, 80, 38) }; cancel.Click += (_, _) => Close(); Controls.Add(cancel);
    }
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // Only record while this dialog is foreground; remove the hook as soon as it closes.
        // This also prevents the old global shortcut from opening a capture during recording.
        _keyboardHook = SetWindowsHookEx(13, _keyboardProc, GetModuleHandle(null), 0);
    }
    private IntPtr RecordKeyboard(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0 && (message == (IntPtr)0x100 || message == (IntPtr)0x104) && GetForegroundWindow() == Handle)
        {
            var key = (Keys)Marshal.ReadInt32(data);
            if (key is not (Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LControlKey or Keys.RControlKey or Keys.LShiftKey or Keys.RShiftKey or Keys.LMenu or Keys.RMenu or Keys.LWin or Keys.RWin))
            {
                uint mods = 0;
                if (GetAsyncKeyState(0x11) < 0) mods |= Native.MOD_CONTROL;
                if (GetAsyncKeyState(0x12) < 0) mods |= Native.MOD_ALT;
                if (GetAsyncKeyState(0x10) < 0) mods |= Native.MOD_SHIFT;
                if (GetAsyncKeyState(0x5B) < 0 || GetAsyncKeyState(0x5C) < 0) mods |= Native.MOD_WIN;
                if (key == Keys.Escape) { BeginInvoke(Close); return (IntPtr)1; }
                if (mods == 0 && key is Keys.Enter or Keys.Tab) return CallNextHookEx(_keyboardHook, code, message, data);
                Record(mods, key); return (IntPtr)1;
            }
        }
        return CallNextHookEx(_keyboardHook, code, message, data);
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        if (key == Keys.Escape) { Close(); return true; }
        if (key is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin) return true;
        if (key == Keys.Enter && (keyData & Keys.Modifiers) == 0) { Save(); return true; }
        if (key == Keys.Tab && (keyData & Keys.Modifiers) == 0) return base.ProcessCmdKey(ref msg, keyData);
        _modifiers = 0;
        if ((keyData & Keys.Control) != 0) _modifiers |= Native.MOD_CONTROL;
        if ((keyData & Keys.Alt) != 0) _modifiers |= Native.MOD_ALT;
        if ((keyData & Keys.Shift) != 0) _modifiers |= Native.MOD_SHIFT;
        Record(_modifiers, key);
        return true;
    }
    private void Record(uint modifiers, Keys key)
    {
        _modifiers = modifiers; _key = key; _value.Text = AppSettings.FormatShortcut(_modifiers, _key);
        _status.ForeColor = Theme.Muted;
        _status.Text = HotkeyWindow.IsValid(_modifiers, _key) ? "组合键已录入，点击保存后生效。" : "请使用 Ctrl、Alt、Shift 或 Win 加另一个按键。";
    }
    private void Save()
    {
        if (!HotkeyWindow.IsValid(_modifiers, _key)) { _status.Text = "先按下有效的组合键，例如 Ctrl + 空格。"; return; }
        if (!_app.ChangeHotkey(_modifiers, _key)) { _status.Text = "这个组合键被系统或其他应用占用，请换一组。原快捷键仍有效。"; _status.ForeColor = Color.FromArgb(188, 80, 65); return; }
        DialogResult = DialogResult.OK; Close();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && _keyboardHook != IntPtr.Zero) { UnhookWindowsHookEx(_keyboardHook); _keyboardHook = IntPtr.Zero; }
        base.Dispose(disposing);
    }
}
