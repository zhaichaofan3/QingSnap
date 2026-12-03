using QingSnap.Core;
using QingSnap.Tests;

namespace QingSnap;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetDefaultFont(new Font("Microsoft YaHei UI", 9F));
        if (args.Contains("--self-test"))
        {
            // Surface window-message failures in the test results instead of a modal error dialog.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Environment.ExitCode = SelfTests.Run(args); return;
        }
        if (args.Contains("--benchmark")) { Environment.ExitCode = PerformanceBenchmarks.Run(args); return; }
        var hosted = args.Contains("--hosted");
        using var instance = new Mutex(true, hosted ? "Local\\QingSnap.Editor.v1" : "Local\\QingSnap.Desktop.v1", out var first);
        if (!first)
        {
            Native.PostMessage(new IntPtr(0xffff), Native.ShowMessage, (IntPtr)(args.Contains("--capture") ? 1 : args.Contains("--settings") ? 3 : 2), IntPtr.Zero);
            return;
        }
        Application.ThreadException += (_, e) => ShowError(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log(e.ExceptionObject.ToString() ?? "未知错误");
        try
        {
            using var app = new CaptureApp(hosted || args.Contains("--startup"), hosted: hosted);
            if (hosted)
            {
                EventHandler? initial = null;
                initial = (_, _) => { Application.Idle -= initial; app.HandleCommand(args.Contains("--capture") ? 1 : args.Contains("--settings") ? 3 : args.Contains("--open-folder") ? 4 : 2); };
                Application.Idle += initial;
            }
            Application.Run(app);
        }
        catch (Exception e) { ShowError(e); }
        finally { UI.Theme.ReleaseFonts(); }
    }

    internal static void Log(string text)
    {
        try { Directory.CreateDirectory(SettingsStore.DataDirectory); File.AppendAllText(Path.Combine(SettingsStore.DataDirectory, "error.log"), $"{DateTimeOffset.Now:u} {text}\n"); } catch { }
    }

    private static void ShowError(Exception e)
    {
        Log(e.ToString());
        MessageBox.Show("操作未完成：" + e.Message + "\n你可以重试，或从托盘退出后重新打开。", "轻截", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}
