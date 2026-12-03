using System.Text.Json;
using Microsoft.Win32;

namespace QingSnap.Core;

internal sealed class AppSettings
{
    public uint Modifiers { get; set; } = Native.MOD_CONTROL;
    public Keys Key { get; set; } = Keys.Space;
    public bool SmartSelection { get; set; } = true;
    public bool Magnifier { get; set; } = true;
    public bool CopyToClipboard { get; set; } = true;
    public bool AutoSave { get; set; }
    public string SaveDirectory { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "轻截");
    public int CaptureCount { get; set; }
    public string? LastSavedFile { get; set; }

    public string Shortcut => FormatShortcut(Modifiers, Key);
    public static string FormatShortcut(uint modifiers, Keys key)
    {
        var parts = new List<string>();
        if ((modifiers & Native.MOD_CONTROL) != 0) parts.Add("Ctrl");
        if ((modifiers & Native.MOD_ALT) != 0) parts.Add("Alt");
        if ((modifiers & Native.MOD_SHIFT) != 0) parts.Add("Shift");
        if ((modifiers & Native.MOD_WIN) != 0) parts.Add("Win");
        parts.Add(key == Keys.Space ? "空格" : key.ToString());
        return string.Join(" + ", parts);
    }
}

internal sealed class SettingsStore(string? directory = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    public static string DataDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QingSnap");
    private readonly string _directory = directory ?? DataDirectory;
    public string? LoadWarning { get; private set; }

    public AppSettings Load()
    {
        try
        {
            var path = Path.Combine(_directory, "settings.json");
            if (!File.Exists(path)) return new();
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new();
            if (string.IsNullOrWhiteSpace(settings.SaveDirectory) || !Path.IsPathFullyQualified(settings.SaveDirectory))
                settings.SaveDirectory = new AppSettings().SaveDirectory;
            if (!HotkeyWindow.IsValid(settings.Modifiers, settings.Key)) { settings.Modifiers = Native.MOD_CONTROL; settings.Key = Keys.Space; }
            return settings;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            LoadWarning = "上次的设置未能读取，已使用默认设置。";
            Program.Log(e.Message);
            return new();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(_directory);
        var temporary = Path.Combine(_directory, "settings.json.tmp");
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(temporary, Path.Combine(_directory, "settings.json"), true);
    }
}

internal static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static string Command
    {
        get
        {
            var host = Path.Combine(AppContext.BaseDirectory, "QingSnap.exe");
            return $"\"{(File.Exists(host) ? host : Environment.ProcessPath)}\" --startup";
        }
    }
    public static bool Enabled
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(RunKey); return string.Equals(key?.GetValue("QingSnap") as string, Command, StringComparison.OrdinalIgnoreCase); }
    }
    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue("QingSnap", Command);
        else key.DeleteValue("QingSnap", false);
    }
}
