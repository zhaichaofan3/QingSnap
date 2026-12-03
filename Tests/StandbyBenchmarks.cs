using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using QingSnap.Core;

namespace QingSnap.Tests;

internal static class StandbyBenchmarks
{
    [DllImport("user32.dll")] private static extern uint GetGuiResources(IntPtr process, uint flags);
    internal static int Run(string output)
    {
        try
        {
            var window = Native.FindWindow("QingSnap.NativeHost.v1", null);
            if (window == IntPtr.Zero) throw new InvalidOperationException("Launch the resident host with --startup first.");
            Native.GetWindowThreadProcessId(window, out var pid); using var host = Process.GetProcessById((int)pid);
            var snapshots = new List<object>(); var cycles = new List<object>();
            var canCapture = true;
            try { var screen = SystemInformation.VirtualScreen; using var probe = ScreenCapture.Grab(new(screen.Left, screen.Top, 8, 8)); }
            catch { canCapture = false; }
            var clock = Stopwatch.StartNew();
            void Sample(string phase)
            {
                host.Refresh(); snapshots.Add(new { phase, seconds = clock.Elapsed.TotalSeconds, workingSetMB = host.WorkingSet64 / 1048576d, privateMB = host.PrivateMemorySize64 / 1048576d, cpuMs = host.TotalProcessorTime.TotalMilliseconds, handles = host.HandleCount, threads = host.Threads.Count, gdiObjects = GetGuiResources(host.Handle, 0), userObjects = GetGuiResources(host.Handle, 1) });
            }
            Sample("start");
            foreach (var seconds in new[] { 10, 30, 60 }) { while (clock.Elapsed.TotalSeconds < seconds) Thread.Sleep(100); Sample("idle-" + seconds); }
            for (var i = 0; i < 12; i++)
            {
                var command = !canCapture || i % 4 == 0 ? 2 : 1;
                var launch = Stopwatch.StartNew(); Native.SendMessage(window, (int)Native.HostMessage, (IntPtr)3, (IntPtr)command);
                IntPtr editorWindow = IntPtr.Zero;
                while (launch.Elapsed.TotalSeconds < 15 && (editorWindow = Native.FindWindow(null, "QingSnap.Editor.Commands")) == IntPtr.Zero) Thread.Sleep(10);
                if (editorWindow == IntPtr.Zero) throw new InvalidOperationException("Native host failed to launch the editor.");
                Native.GetWindowThreadProcessId(editorWindow, out var childId);
                using var child = Process.GetProcessById((int)childId);
                Thread.Sleep(600); child.Refresh();
                var childMemory = child.WorkingSet64 / 1048576d;
                var action = "capture/cancel";
                if (command == 2)
                {
                    var dashboard = child.MainWindowHandle;
                    if (dashboard == IntPtr.Zero) throw new InvalidOperationException("Dashboard did not become visible.");
                    var minimize = i % 2 == 0;
                    // Exercise the real window lifecycle, including the low-memory minimize path.
                    Native.PostMessage(dashboard, minimize ? 0x0112u : 0x0010u, minimize ? (IntPtr)0xF020 : IntPtr.Zero, IntPtr.Zero);
                    action = minimize ? "open/minimize dashboard" : "open/close dashboard";
                }
                else Native.PostMessage(editorWindow, Native.ShowMessage, (IntPtr)5, IntPtr.Zero);
                if (!child.WaitForExit(10000)) throw new InvalidOperationException("Editor survived after closing.");
                Thread.Sleep(80); host.Refresh();
                cycles.Add(new { cycle = i + 1, action, editorWorkingSetMB = childMemory, elapsedMs = launch.Elapsed.TotalMilliseconds, hostHandles = host.HandleCount });
            }
            Thread.Sleep(1000); Sample("after-12-cycles");
            host.Refresh(); var cpu = host.TotalProcessorTime.TotalMilliseconds;
            Thread.Sleep(30000); Sample("after-final-30s-idle"); host.Refresh();
            var remainingEditors = Process.GetProcessesByName("QingSnap.Editor");
            var others = remainingEditors.Count(p => p.Id != Environment.ProcessId);
            foreach (var p in remainingEditors) p.Dispose();
            File.WriteAllText(Path.Combine(output, "standby.json"), JsonSerializer.Serialize(new { canCapture, snapshots, cycles, finalIdleCpuMs = host.TotalProcessorTime.TotalMilliseconds - cpu, remainingEditors = others, modules = host.Modules.Cast<ProcessModule>().Select(m => m.ModuleName).ToArray() }, new JsonSerializerOptions { WriteIndented = true }));
            return others == 0 ? 0 : 1;
        }
        catch (Exception e) { File.WriteAllText(Path.Combine(output, "standby-error.txt"), e.ToString()); return 1; }
    }
}
