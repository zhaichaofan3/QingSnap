using System.Runtime.InteropServices;

namespace QingSnap.Core;

internal static class Native
{
    internal const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;
    internal const int WM_HOTKEY = 0x0312;
    internal static readonly uint ShowMessage = RegisterWindowMessage("QingSnap.Desktop.Show.v1");
    internal static readonly uint HostMessage = RegisterWindowMessage("QingSnap.Host.Command.v1");
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr FindWindow(string? className, string? title);
    internal delegate bool EnumWindowProc(IntPtr hwnd, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] internal struct RECT
    {
        internal int Left, Top, Right, Bottom;
        internal readonly Rectangle Rectangle => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern uint RegisterWindowMessage(string message);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool EnumWindows(EnumWindowProc callback, IntPtr lParam);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool EnumChildWindows(IntPtr parent, EnumWindowProc callback, IntPtr lParam);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("dwmapi.dll")] internal static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT value, int size);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] internal static extern int DwmGetWindowAttributeInt(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("user32.dll")] internal static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool ReleaseCapture();
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool DestroyIcon(IntPtr icon);
    [DllImport("dwmapi.dll")] internal static extern int DwmFlush();
}

internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private int _activeId;
    internal event Action? CaptureRequested;
    internal event Action<int>? CommandRequested;
    internal HotkeyWindow(bool hosted = false) => CreateHandle(new CreateParams { Caption = hosted ? "QingSnap.Editor.Commands" : "QingSnap.Hotkeys", X = -32000, Y = -32000 });
    internal bool TryRegister(uint modifiers, Keys key)
    {
        if (!IsValid(modifiers, key)) return false;
        var candidate = _activeId == 100 ? 101 : 100;
        // Register first: a conflict must leave the previous shortcut working.
        if (!Native.RegisterHotKey(Handle, candidate, modifiers | Native.MOD_NOREPEAT, (uint)key)) return false;
        if (_activeId != 0) Native.UnregisterHotKey(Handle, _activeId);
        _activeId = candidate;
        return true;
    }
    internal static bool IsValid(uint modifiers, Keys key) => (modifiers & 0xF) != 0 && (modifiers & ~0xFu) == 0
        && Enum.IsDefined(key) && key is not (Keys.None or Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin or Keys.Escape or Keys.Packet)
        && (uint)key <= 0xFE;
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == _activeId) CaptureRequested?.Invoke();
        else if ((uint)m.Msg == Native.ShowMessage) CommandRequested?.Invoke(m.WParam.ToInt32());
        base.WndProc(ref m);
    }
    public void Dispose() { if (_activeId != 0) Native.UnregisterHotKey(Handle, _activeId); DestroyHandle(); }
}
