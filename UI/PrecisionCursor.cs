using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using QingSnap.Core;

namespace QingSnap.UI;

internal sealed class PrecisionCursor : IDisposable
{
    private IntPtr _handle;
    internal Cursor Cursor { get; }
    internal int Center { get; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct IconInfo
    {
        [MarshalAs(UnmanagedType.Bool)] internal bool Icon;
        internal uint HotspotX, HotspotY;
        internal IntPtr Mask, Color;
    }
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool GetIconInfo(IntPtr icon, out IconInfo info);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr CreateIconIndirect(ref IconInfo info);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool DeleteObject(IntPtr value);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DestroyCursor(IntPtr cursor);

    internal PrecisionCursor(float scale)
    {
        var size = (int)Math.Round(29 * scale) | 1;
        Center = size / 2;
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.None;
            var gap = Math.Max(2, (int)Math.Round(3 * scale));
            var inset = Math.Max(1, (int)Math.Round(2 * scale));
            using var outline = new Pen(Color.FromArgb(245, 18, 29, 36), Math.Max(3, (int)Math.Round(3 * scale)) | 1);
            using var inner = new Pen(Color.White, Math.Max(1, (int)Math.Round(scale)) | 1);
            foreach (var pen in new[] { outline, inner })
            {
                g.DrawLine(pen, Center, inset, Center, Center - gap);
                g.DrawLine(pen, Center, Center + gap, Center, size - inset - 1);
                g.DrawLine(pen, inset, Center, Center - gap, Center);
                g.DrawLine(pen, Center + gap, Center, size - inset - 1, Center);
            }
        }
        var icon = bitmap.GetHicon();
        IconInfo info = default;
        try
        {
            if (!GetIconInfo(icon, out info)) throw new Win32Exception(Marshal.GetLastWin32Error());
            info.Icon = false; info.HotspotX = info.HotspotY = (uint)Center;
            _handle = CreateIconIndirect(ref info);
            if (_handle == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            Cursor = new Cursor(_handle);
        }
        finally
        {
            Native.DestroyIcon(icon);
            if (info.Mask != IntPtr.Zero) DeleteObject(info.Mask);
            if (info.Color != IntPtr.Zero) DeleteObject(info.Color);
        }
    }
    public void Dispose()
    {
        if (_handle == IntPtr.Zero) return;
        Cursor.Dispose(); DestroyCursor(_handle); _handle = IntPtr.Zero;
    }
}
