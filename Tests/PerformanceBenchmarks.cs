using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text.Json;
using QingSnap.Core;
using QingSnap.UI;

namespace QingSnap.Tests;

internal static class PerformanceBenchmarks
{
    [DllImport("user32.dll")] private static extern uint GetGuiResources(IntPtr process, uint flags);
    private static object Memory(string stage)
    {
        using var process = Process.GetCurrentProcess(); process.Refresh();
        return new { stage, workingSetMB = process.WorkingSet64 / 1048576d, privateMB = process.PrivateMemorySize64 / 1048576d, managedMB = GC.GetTotalMemory(false) / 1048576d, handles = process.HandleCount, gdiObjects = GetGuiResources(process.Handle, 0), userObjects = GetGuiResources(process.Handle, 1) };
    }
    internal static int Run(string[] args)
    {
        var output = Path.GetFullPath(args.SkipWhile(x => x != "--output").Skip(1).FirstOrDefault() ?? "artifacts/performance");
        Directory.CreateDirectory(output);
        var mode = args.SkipWhile(x => x != "--scenario").Skip(1).FirstOrDefault() ?? "capture";
        if (mode == "standby") return StandbyBenchmarks.Run(output);
        var snapshots = new List<object>(); var timings = new List<object>();
        void Measure(string name, int iterations, Action<int> action)
        {
            using var process = Process.GetCurrentProcess();
            var cpu = process.TotalProcessorTime.TotalMilliseconds;
            var allocated = GC.GetTotalAllocatedBytes(false); var clock = Stopwatch.StartNew();
            for (var i = 0; i < iterations; i++) action(i);
            timings.Add(new { name, iterations, wallMs = clock.Elapsed.TotalMilliseconds, cpuMs = process.TotalProcessorTime.TotalMilliseconds - cpu, allocatedMB = (GC.GetTotalAllocatedBytes(false) - allocated) / 1048576d });
        }
        try
        {
            snapshots.Add(Memory("start"));
            if (mode == "home")
            {
                using var app = new CaptureApp(true, new SettingsStore(Path.Combine(output, "settings")), true);
                using var form = new HomeForm(app) { TopMost = true };
                form.Show(); Application.DoEvents(); form.Update(); snapshots.Add(Memory("home-open"));
                var button = form.Controls.OfType<FlatButton>().First(x => x.Primary);
                Measure("button-hover-paints", 80, i => { button.TestHover(i % 2 == 0); button.Update(); });
                snapshots.Add(Memory("home-after-hover")); form.Close();
            }
            else
            {
                var bounds = SystemInformation.VirtualScreen;
                var crop = new Rectangle(120, 150, bounds.Width - 300, bounds.Height - 400);
                using (var overlay = MakeOverlay(bounds))
                {
                    overlay.Show(); Application.DoEvents(); overlay.Update(); snapshots.Add(Memory("capture-open"));
                    for (var i = 0; i < 8; i++) { overlay.TestHover(new(300 + i, 250)); overlay.Update(); }
                    var beforePaint = overlay.PaintCount; var beforePixels = overlay.PaintedPixels;
                    Measure("magnifier-moves", 120, i => { overlay.TestHover(new(300 + i % 100 * 5, 250 + i % 30 * 5)); overlay.Update(); });
                    timings.Add(new { name = "hover-paint-validation", paints = overlay.PaintCount - beforePaint, pixels = overlay.PaintedPixels - beforePixels, window = overlay.Bounds.ToString() });
                    if (overlay.PaintCount - beforePaint < 120) throw new InvalidOperationException("Benchmark window was occluded: repeat while the test window can be displayed.");
                    overlay.TestSelect(crop.Location, new(crop.Right, crop.Bottom)); overlay.Update(); snapshots.Add(Memory("selection-locked"));
                    Measure("selection-nudge", 40, i => { overlay.TestKey(i % 2 == 0 ? Keys.Right : Keys.Left); overlay.Update(); });
                    overlay.TestTool(Tool.Mosaic); overlay.TestSelect(new(210, 250), new(bounds.Width - 220, bounds.Height - 300)); overlay.Update();
                    Measure("mosaic-repaint", 30, _ => { overlay.Invalidate(crop); overlay.Update(); });
                    Measure("render-export", 10, _ => { using var image = overlay.Document!.Render(); });
                    snapshots.Add(Memory("edited")); overlay.TestKey(Keys.Escape);
                }
                Application.DoEvents(); snapshots.Add(Memory("capture-disposed"));
                Measure("repeated-capture-cancel", 8, _ => { using var overlay = MakeOverlay(bounds); overlay.Show(); Application.DoEvents(); overlay.TestSelect(crop.Location, new(crop.Right, crop.Bottom)); overlay.Update(); overlay.TestKey(Keys.Escape); });
                Application.DoEvents(); snapshots.Add(Memory("after-eight-captures"));
                // Diagnostic only: distinguish collectable framework objects from unreleased native resources.
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); snapshots.Add(Memory("after-test-only-gc"));
            }
            File.WriteAllText(Path.Combine(output, mode + ".json"), JsonSerializer.Serialize(new { mode, desktop = SystemInformation.VirtualScreen.ToString(), snapshots, timings }, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        catch (Exception e) { File.WriteAllText(Path.Combine(output, mode + "-error.txt"), e.ToString()); return 1; }
    }
    private static CaptureOverlay MakeOverlay(Rectangle bounds)
    {
        var image = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(image))
        {
            using var brush = new LinearGradientBrush(new Rectangle(Point.Empty, bounds.Size), Color.White, Color.SteelBlue, 35f);
            g.FillRectangle(brush, new Rectangle(Point.Empty, bounds.Size));
        }
        return new(image, bounds, [], new() { SmartSelection = false });
    }
}
