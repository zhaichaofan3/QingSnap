using System.Diagnostics;
using System.Drawing.Imaging;
using System.Text.Json;
using QingSnap.Core;
using QingSnap.UI;

namespace QingSnap.Tests;

internal static class SelfTests
{
    internal static int Run(string[] args)
    {
        var output = args.SkipWhile(x => x != "--output").Skip(1).FirstOrDefault() ?? Path.Combine(AppContext.BaseDirectory, "artifacts");
        output = Path.GetFullPath(output); Directory.CreateDirectory(output);
        var cases = new List<object>(); var failures = 0;
        void Check(string name, Action test)
        {
            File.AppendAllText(Path.Combine(output, "progress.txt"), $"{DateTimeOffset.Now:O} START {name}\n");
            try { test(); cases.Add(new { name, passed = true, detail = "OK" }); }
            catch (Exception e) { failures++; cases.Add(new { name, passed = false, detail = e.ToString() }); }
            File.AppendAllText(Path.Combine(output, "progress.txt"), $"{DateTimeOffset.Now:O} END {name}\n");
        }
        static void Assert(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
        var data = Path.Combine(output, "isolated-settings");
        Check("settings: atomic persistence and Unicode paths", () =>
        {
            var store = new SettingsStore(data); var s = new AppSettings { Key = Keys.F8, AutoSave = true, SaveDirectory = Path.Combine(output, "测试保存") };
            store.Save(s); var loaded = store.Load(); Assert(loaded.Key == Keys.F8 && loaded.AutoSave && loaded.SaveDirectory == s.SaveDirectory, "Settings round trip failed");
            Assert(!File.Exists(Path.Combine(data, "settings.json.tmp")), "Temporary file not committed");
        });
        Check("settings: corrupt JSON recovery and shortcut validation", () =>
        {
            var store = new SettingsStore(Path.Combine(data, "corrupt")); Directory.CreateDirectory(Path.Combine(data, "corrupt"));
            File.WriteAllText(Path.Combine(data, "corrupt", "settings.json"), "{broken");
            Assert(store.Load().Key == Keys.Space && store.LoadWarning is not null, "Corrupt settings were not recovered");
            Assert(!HotkeyWindow.IsValid(0, Keys.A) && !HotkeyWindow.IsValid(2, Keys.ControlKey) && HotkeyWindow.IsValid(2, Keys.Space), "Shortcut validation failed");
            Assert(AppSettings.FormatShortcut(2, Keys.Space) == "Ctrl + 空格", "Space shortcut label failed");
        });
        Check("hotkey: real registration, conflict, previous binding preserved", () =>
        {
            using var first = new HotkeyWindow(); using var second = new HotkeyWindow(); using var probe = new HotkeyWindow();
            Assert(first.TryRegister(3, Keys.F23), "Could not reserve integration-test shortcut F23");
            Assert(second.TryRegister(3, Keys.F24), "Could not reserve integration-test shortcut F24");
            Assert(!second.TryRegister(3, Keys.F23), "Shortcut conflict should be rejected");
            Assert(!probe.TryRegister(3, Keys.F24), "Old binding was lost after a conflict");
        });
        Check("startup: executable path quoted, silent startup argument", () =>
        {
            Assert(Startup.Command.StartsWith('"') && Startup.Command.EndsWith("\" --startup"), "Startup paths containing spaces must be quoted");
        });
        Check("selection: reverse drag, clipped geometry, negative monitor origin", () =>
        {
            Assert(ScreenCapture.Normalize(new(500, 400), new(-20, -20), new(0, 0, 800, 600)) == new Rectangle(0, 0, 500, 400), "Reverse clipping failed");
            var desktop = new Rectangle(-1920, 0, 3840, 1080);
            var top = new WindowCandidate(new(-1800, 50, 800, 600), [new(-1750, 100, 200, 100)]);
            var windows = new List<WindowCandidate> { top, new(desktop, []) };
            Assert(ScreenCapture.HitTest(new(-1700, 120), windows, desktop) == top.Children[0], "Child control hit failed");
            Assert(ScreenCapture.HitTest(new(-1700, 120), windows, desktop, true) == top.Bounds, "Window-only hit failed");
            Assert(ScreenCapture.HitTest(new(-1050, 500), windows, desktop) == top.Bounds, "Window Z-order failed");
        });
        Check("annotations: export, undo, redo, mosaic, image formats", () =>
        {
            using var source = Fixture(800, 500); using var document = new AnnotationDocument((Bitmap)source.Clone());
            var rectangle = new Annotation { Kind = Tool.Rectangle, Color = Color.Red, Width = 4 }; rectangle.Points.AddRange([new(20, 20), new(180, 110)]); document.Add(rectangle);
            using (var rendered = document.Render()) Assert(rendered.GetPixel(20, 60).R > 220, "Rectangle missing from rendered output");
            document.Undo(); using (var undone = document.Render()) Assert(undone.GetPixel(20, 60) == source.GetPixel(20, 60), "Undo left edited pixels");
            document.Redo(); Assert(document.Items.Count == 1, "Redo failed");
            var mosaic = new Annotation { Kind = Tool.Mosaic }; mosaic.Points.AddRange([new(250, 150), new(400, 250)]); document.Add(mosaic);
            var arrow = new Annotation { Kind = Tool.Arrow, Color = Color.FromArgb(32, 124, 99), Width = 5 }; arrow.Points.AddRange([new(450, 300), new(650, 100)]); document.Add(arrow);
            var text = new Annotation { Kind = Tool.Text, Text = "已捕捉 · QingSnap", Color = Color.FromArgb(32, 124, 99) }; text.Points.Add(new(50, 350)); document.Add(text);
            using var result = document.Render(); Assert(result.GetPixel(251, 151) == result.GetPixel(259, 159), "Mosaic block is not uniform");
            var png = ScreenCapture.Save(result, Path.Combine(output, "exports"));
            using (var reload = new Bitmap(png)) Assert(reload.Size == result.Size && reload.GetPixel(251, 151) == result.GetPixel(251, 151), "PNG round trip changed output");
            var jpeg = Path.Combine(output, "exports", "sample.jpg"); ScreenCapture.SaveTo(result, jpeg);
            using (var reload = new Bitmap(jpeg)) Assert(reload.RawFormat.Guid == ImageFormat.Jpeg.Guid && reload.Size == result.Size, "JPEG output invalid");
            result.Save(Path.Combine(output, "edited-preview.png"));
            document.Undo(); document.Add(rectangle); var count = document.Items.Count; document.Redo(); Assert(document.Items.Count == count, "New annotation must clear redo stack");
        });
        Check("crop: shared pixels, moved exports, partial mosaic blocks and redo", () =>
        {
            using var source = Fixture(600, 400);
            using (var document = new AnnotationDocument(source, new(90, 70, 240, 180)))
            {
                Assert(ReferenceEquals(document.Source, source), "Crop should borrow the desktop instead of duplicating its pixels");
                var mosaic = new Annotation { Kind = Tool.Mosaic }; mosaic.Points.AddRange([new(13, 17), new(80, 66)]); document.Add(mosaic);
                foreach (var crop in new Rectangle[] { new(90, 70, 240, 180), new(150, 110, 250, 200) })
                {
                    document.SetCrop(crop); using var image = document.Render();
                    Assert(image.Size == crop.Size && image.GetPixel(2, 3) == source.GetPixel(crop.X + 2, crop.Y + 3), "Crop export did not use updated desktop coordinates");
                    for (var y = 17; y < 66; y++) for (var x = 13; x < 80; x++)
                    {
                        var sampleX = Math.Min(13 + (x - 13) / 12 * 12 + 6, 79);
                        var sampleY = Math.Min(17 + (y - 17) / 12 * 12 + 6, 65);
                        Assert(image.GetPixel(x, y) == source.GetPixel(crop.X + sampleX, crop.Y + sampleY), "Cached mosaic changed block pixels or shifted alignment");
                    }
                }
                document.Undo(); document.SetCrop(new(110, 80, 260, 220)); document.Redo(); Assert(document.Items.Count == 1, "Crop adjustment discarded redo history");
            }
            Assert(source.GetPixel(0, 0).A == 255, "Disposing a borrowed document freed the desktop image");
        });
        Check("overlay: partial repaints match complete repaints without magnifier trails", () =>
        {
            using var overlay = new CaptureOverlay(Fixture(1100, 740), new(0, 0, 1100, 740), [], new() { SmartSelection = false });
            overlay.Show(); Application.DoEvents(); overlay.Update();
            foreach (var point in new Point[] { new(250, 250), new(470, 360), new(1080, 720), new(10, 10) })
            {
                var paints = overlay.PaintCount; overlay.TestHover(point); overlay.Update(); Native.DwmFlush();
                Assert(overlay.PaintCount > paints, "Partial hover update did not repaint");
                using var partial = ScreenCapture.Grab(overlay.Bounds);
                overlay.Invalidate(); overlay.Update(); Native.DwmFlush();
                using var complete = ScreenCapture.Grab(overlay.Bounds);
                for (var y = 0; y < complete.Height; y += 3) for (var x = 0; x < complete.Width; x += 3)
                    Assert(partial.GetPixel(x, y) == complete.GetPixel(x, y), $"Partial repaint left stale pixels at {x}, {y}");
            }
            overlay.TestSelect(new(80, 80), new(900, 580)); overlay.Update();
            overlay.TestTool(Tool.Mosaic); overlay.TestSelect(new(160, 220), new(750, 430)); overlay.Update();
            using (var preview = ScreenCapture.Grab(overlay.Bounds)) preview.Save(Path.Combine(output, "mosaic-live.png"));
            overlay.TestKey(Keys.Escape);
        });
        Check("native capture: desktop pixels and window candidates", () =>
        {
            var bounds = SystemInformation.VirtualScreen;
            using var capture = ScreenCapture.Grab(new(bounds.Left, bounds.Top, 64, 64)); Assert(capture.Size == new Size(64, 64), "Desktop capture dimensions incorrect");
            var windows = ScreenCapture.Windows(bounds); Assert(windows.All(w => bounds.Contains(w.Bounds)), "Candidates must be clipped to desktop");
        });
        Check("tiled rendering: small updates are pixel-identical to a complete render", () =>
        {
            using var overlay = new CaptureOverlay(Fixture(1100, 740), new(0, 0, 1100, 740), [], new() { SmartSelection = false });
            overlay.Show(); Application.DoEvents(); overlay.TestHover(new(100, 150));
            using var partial = new Bitmap(1100, 740); using var expected = new Bitmap(1100, 740);
            using var partialGraphics = Graphics.FromImage(partial); using var expectedGraphics = Graphics.FromImage(expected);
            overlay.TestPaint(partialGraphics, overlay.ClientRectangle);
            var invalidations = new List<Rectangle>(); overlay.Invalidated += (_, args) => invalidations.Add(args.InvalidRect);
            foreach (var point in new Point[] { new(310, 250), new(1080, 720), new(10, 10) })
            {
                invalidations.Clear(); overlay.TestHover(point); Assert(invalidations.Count > 0, "Hover must invalidate changed pixels");
                foreach (var dirty in invalidations) overlay.TestPaint(partialGraphics, dirty);
                overlay.TestPaint(expectedGraphics, overlay.ClientRectangle);
                for (var y = 0; y < 740; y += 2) for (var x = 0; x < 1100; x += 2)
                    Assert(partial.GetPixel(x, y) == expected.GetPixel(x, y), $"Stale partial-render pixel: {x}, {y}");
            }
            overlay.TestKey(Keys.Escape);
        });
        Check("dashboard: render all three real Windows pages", () =>
        {
            using var app = new CaptureApp(true, new SettingsStore(Path.Combine(data, "ui")), true);
            using var form = new HomeForm(app); form.Show(); Application.DoEvents();
            for (var page = 0; page < 3; page++) { form.SetPage(page); Application.DoEvents(); using var bitmap = new Bitmap(form.Width, form.Height); form.DrawToBitmap(bitmap, form.ClientRectangle); bitmap.Save(Path.Combine(output, $"page-{page}.png")); }
            using (var shortcut = new ShortcutDialog(app)) { shortcut.Show(form); Application.DoEvents(); using var bitmap = new Bitmap(shortcut.Width, shortcut.Height); shortcut.DrawToBitmap(bitmap, new Rectangle(Point.Empty, shortcut.Size)); bitmap.Save(Path.Combine(output, "shortcut-dialog.png")); shortcut.Close(); }
            using (var text = new TextEntryDialog(Color.White)) { text.Show(form); Application.DoEvents(); using var bitmap = new Bitmap(text.Width, text.Height); text.DrawToBitmap(bitmap, new Rectangle(Point.Empty, text.Size)); bitmap.Save(Path.Combine(output, "text-dialog.png")); text.Close(); }
            form.Close(); Application.DoEvents();
        });
        Check("live window: rounded buttons and toggles paint every background pixel", () =>
        {
            using var app = new CaptureApp(true, new SettingsStore(Path.Combine(data, "live-ui")), true);
            using var form = new HomeForm(app) { TopMost = true };
            form.Show(); Application.DoEvents();
            for (var page = 0; page < 3; page++)
            {
                form.SetPage(page); form.Invalidate(true); form.Update(); Application.DoEvents();
                Thread.Sleep(100); Native.DwmFlush();
                using var screen = ScreenCapture.Grab(form.RectangleToScreen(form.ClientRectangle));
                var scale = form.ClientSize.Width / 1020f;
                Assert(screen.GetPixel((int)(29 * scale), (int)(53 * scale)).ToArgb() == Theme.Green.ToArgb(), "Dashboard must be visible before verifying screen pixels");
                screen.Save(Path.Combine(output, $"live-page-{page}.png"));
                Assert(Screen.FromControl(form).WorkingArea.Contains(form.Bounds), $"Dashboard extends outside work area: {form.Bounds}");
                foreach (var control in form.Controls.Cast<Control>().Where(c => c.Visible && c is FlatButton or Toggle))
                {
                    foreach (var point in new Point[] { new(2, 2), new(control.Width - 3, 2), new(2, control.Height - 3), new(control.Width - 3, control.Height - 3) })
                    {
                        var color = screen.GetPixel(control.Left + point.X, control.Top + point.Y);
                        Assert(color.R > 100 && color.G > 100 && color.B > 100, $"Unpainted corner on page {page}, {control.AccessibleName}: {color}");
                    }
                }
            }
            form.SetPage(0);
            foreach (var button in form.Controls.OfType<FlatButton>().Where(c => c.Visible)) button.TestHover(true);
            foreach (var toggle in form.Controls.OfType<Toggle>().Where(c => c.Visible)) toggle.Checked = !toggle.Checked;
            form.Update(); Application.DoEvents(); Thread.Sleep(100); Native.DwmFlush();
            using (var screen = ScreenCapture.Grab(form.RectangleToScreen(form.ClientRectangle)))
            {
                screen.Save(Path.Combine(output, "live-hover-and-toggle.png"));
                foreach (var control in form.Controls.Cast<Control>().Where(c => c.Visible && c is FlatButton or Toggle))
                {
                    var corner = screen.GetPixel(control.Left + 2, control.Top + 2);
                    Assert(corner.R > 100 && corner.G > 100 && corner.B > 100, "Hover/toggle left stale background pixels");
                }
            }
            form.Close(); Application.DoEvents();
        });
        Check("capture pointer: crosshair hotspot, selection, resizing, text and toolbar states", () =>
        {
            using (var precise = new PrecisionCursor(1.75f))
            {
                Assert(PrecisionCursor.GetIconInfo(precise.Cursor.Handle, out var info), "Cursor cannot be read by Windows");
                try { Assert(!info.Icon && info.HotspotX == precise.Center && info.HotspotY == precise.Center, "Crosshair hotspot must be exactly at the center"); }
                finally { if (info.Mask != IntPtr.Zero) PrecisionCursor.DeleteObject(info.Mask); if (info.Color != IntPtr.Zero) PrecisionCursor.DeleteObject(info.Color); }
            }
            using var overlay = new CaptureOverlay(Fixture(1100, 740), new(0, 0, 1100, 740), [], new() { SmartSelection = false });
            overlay.Show(); Application.DoEvents(); overlay.TestHover(new(240, 220));
            var crosshair = overlay.Cursor; Assert(crosshair != Cursors.SizeAll && crosshair != Cursors.Arrow, "Initial capture incorrectly shows the move cursor");
            using (var bitmap = new Bitmap(overlay.Width, overlay.Height))
            {
                overlay.DrawToBitmap(bitmap, overlay.ClientRectangle);
                using (var g = Graphics.FromImage(bitmap)) crosshair.Draw(g, new Rectangle(240 - crosshair.HotSpot.X, 220 - crosshair.HotSpot.Y, crosshair.Size.Width, crosshair.Size.Height));
                bitmap.Save(Path.Combine(output, "capture-pointer-preview.png"));
            }
            overlay.TestSelect(new(160, 140), new(950, 585));
            overlay.TestHover(new(450, 350)); Assert(overlay.Cursor == Cursors.SizeAll, "Moving a selected region should use a move cursor");
            overlay.TestHover(new(30, 400)); Assert(overlay.Cursor == Cursors.Arrow, "Outside selected region should use a normal arrow");
            var handles = new (Point position, Cursor cursor)[] { (new(160, 140), Cursors.SizeNWSE), (new(555, 140), Cursors.SizeNS), (new(950, 140), Cursors.SizeNESW), (new(950, 362), Cursors.SizeWE), (new(950, 585), Cursors.SizeNWSE), (new(555, 585), Cursors.SizeNS), (new(160, 585), Cursors.SizeNESW), (new(160, 362), Cursors.SizeWE) };
            foreach (var (position, cursor) in handles) { overlay.TestHover(position); Assert(overlay.Cursor == cursor, $"Wrong resize cursor at {position}"); }
            overlay.TestHover(new(450, 350)); overlay.TestTool(Tool.Text); Assert(overlay.Cursor == Cursors.IBeam, "Text entry should use an I-beam");
            overlay.TestTool(Tool.Pen); Assert(overlay.Cursor == crosshair, "Drawing should use the precise crosshair");
            overlay.TestHover(new(30, 400)); Assert(overlay.Cursor == Cursors.Arrow, "Drawing outside crop must use an arrow");
            foreach (var panel in overlay.Controls.OfType<Panel>()) Assert(panel.Cursor == Cursors.Arrow && panel.Controls.OfType<FlatButton>().All(button => button.Cursor == Cursors.Hand), "Toolbar must not inherit the capture crosshair");
            overlay.TestKey(Keys.Escape);
        });
        Check("dashboard: simulated DPI layouts remain within the monitor work area", () =>
        {
            using var app = new CaptureApp(true, new SettingsStore(Path.Combine(data, "dpi-layout")), true);
            using var form = new HomeForm(app) { TopMost = true }; form.Show(); Application.DoEvents();
            foreach (var dpi in new[] { 96, 120, 144, 168, 192, 240 })
            {
                form.TestDpiLayout(dpi); Application.DoEvents();
                Assert(Screen.FromControl(form).WorkingArea.Contains(form.Bounds), $"Window does not fit at requested DPI {dpi}");
                foreach (var control in form.Controls.Cast<Control>().Where(c => c.Visible)) Assert(form.ClientRectangle.Contains(control.Bounds), $"Control clipped at DPI {dpi}: {control.AccessibleName}");
            }
            form.Close();
        });
        Check("dashboard: minimizing closes and disposes the window", () =>
        {
            using var app = new CaptureApp(true, new SettingsStore(Path.Combine(data, "minimize")), true);
            using var form = new HomeForm(app); form.Show(); Application.DoEvents();
            form.WindowState = FormWindowState.Minimized; Application.DoEvents();
            Assert(form.IsDisposed, "Minimizing must dispose the dashboard to release its resources");
        });
        Check("overlay: hover magnifier, automatic selection and cancel", () =>
        {
            using var overlay = new CaptureOverlay(Fixture(1100, 740), new(0, 0, 1100, 740), [new(new(80, 90, 820, 520), [new(150, 180, 340, 220)])], new());
            overlay.Show(); Application.DoEvents(); overlay.TestHover(new(200, 220));
            Assert(overlay.Selection == new Rectangle(150, 180, 340, 220), "Hover did not detect native child");
            using (var bitmap = new Bitmap(overlay.Width, overlay.Height)) { overlay.DrawToBitmap(bitmap, overlay.ClientRectangle); bitmap.Save(Path.Combine(output, "overlay-magnifier.png")); }
            overlay.TestSelect(new(200, 220), new(200, 220)); Assert(overlay.Document is not null && overlay.Document.CanvasSize == new Size(340, 220), "Click did not lock auto region");
            overlay.TestKey(Keys.Escape); Assert(!overlay.Visible, "Escape did not cancel");
        });
        Check("overlay: drag, edit, move, undo, redo, completion callback", () =>
        {
            using var overlay = new CaptureOverlay(Fixture(1100, 740), new(0, 0, 1100, 740), [], new() { SmartSelection = false });
            overlay.Show(); overlay.TestSelect(new(160, 140), new(950, 585));
            Assert(overlay.Selection == new Rectangle(160, 140, 790, 445), "Free selection coordinates incorrect");
            overlay.TestTool(Tool.Rectangle); overlay.TestSelect(new(210, 210), new(440, 360));
            Assert(overlay.Document?.Items.Count == 1, "Rectangle action not committed");
            overlay.TestKey(Keys.Control | Keys.Z); Assert(overlay.Document?.Items.Count == 0, "Undo key failed");
            overlay.TestKey(Keys.Control | Keys.Y); Assert(overlay.Document?.Items.Count == 1, "Redo key failed");
            overlay.TestTool(Tool.Arrow); overlay.TestSelect(new(650, 420), new(490, 300));
            overlay.TestKey(Keys.V); overlay.TestKey(Keys.Shift | Keys.Right);
            Assert(overlay.Selection.X == 170, "Pixel nudge failed");
            Assert(overlay.Document?.CanvasSize.Width == 790, "Nudge changed crop dimensions");
            Application.DoEvents(); using (var bitmap = new Bitmap(overlay.Width, overlay.Height)) { overlay.DrawToBitmap(bitmap, overlay.ClientRectangle); bitmap.Save(Path.Combine(output, "overlay-editor.png")); }
            var completed = false;
            overlay.CompleteRequested = (image, save, copy) => { Assert(image.Size == new Size(790, 445), "Completion returned the desktop instead of the crop"); image.Save(Path.Combine(output, "overlay-export.png")); completed = true; return true; };
            overlay.TestKey(Keys.Enter); Assert(completed && !overlay.Visible, "Completion pipeline failed");
        });
        Check("overlay: cancellation of save retains the editor", () =>
        {
            using var overlay = new CaptureOverlay(Fixture(800, 600), new(0, 0, 800, 600), [], new() { SmartSelection = false });
            overlay.Show(); overlay.TestSelect(new(50, 50), new(700, 450));
            overlay.CompleteRequested = (_, save, _) => { Assert(save, "Save action flag absent"); return false; };
            overlay.TestKey(Keys.Control | Keys.S); Assert(overlay.Visible && overlay.Document is not null, "Cancel must keep crop available");
            overlay.TestKey(Keys.Escape);
        });
        if (args.Contains("--host-integration"))
        {
            Check("native host: real IPC, shortcut conflicts and startup target", () =>
            {
                var host = Native.FindWindow("QingSnap.NativeHost.v1", null); Assert(host != IntPtr.Zero, "Start QingSnap.exe --startup first");
                var original = Native.SendMessage(host, (int)Native.HostMessage, (IntPtr)2, IntPtr.Zero).ToInt32();
                Assert(original != 0, "Native hotkey is not registered");
                try
                {
                    using var conflict = new HotkeyWindow(); Assert(conflict.TryRegister(3, Keys.F24), "Could not reserve conflict shortcut");
                    using var app = new CaptureApp(true, new SettingsStore(Path.Combine(data, "native")), true, true);
                    Assert(app.ChangeHotkey(3, Keys.F23), "Editor could not change native host shortcut");
                    Assert(!app.ChangeHotkey(3, Keys.F24), "Native host accepted an occupied shortcut");
                    Assert(Native.SendMessage(host, (int)Native.HostMessage, (IntPtr)2, IntPtr.Zero).ToInt32() == ((3 << 16) | (int)Keys.F23), "Native host lost old binding");
                    Assert(Path.GetFileName(Startup.Command.Split('"')[1]) == "QingSnap.exe", "Autostart should target lightweight host");
                }
                finally { Assert(Native.SendMessage(host, (int)Native.HostMessage, (IntPtr)1, (IntPtr)original) != IntPtr.Zero, "Could not restore original host shortcut"); }
                using var readyApp = new CaptureApp(true, new SettingsStore(Path.Combine(data, "native-preview")), true, true);
                readyApp.ShowHome(); Application.DoEvents();
                var readyHome = Application.OpenForms.OfType<HomeForm>().Single();
                readyHome.TopMost = true; readyHome.BringToFront(); readyHome.Activate();
                readyHome.Invalidate(true); readyHome.Update(); Application.DoEvents(); Thread.Sleep(100); Native.DwmFlush();
                using (var preview = ScreenCapture.Grab(readyHome.RectangleToScreen(readyHome.ClientRectangle)))
                {
                    var scale = readyHome.ClientSize.Width / 1020f;
                    Assert(preview.GetPixel((int)(29 * scale), (int)(53 * scale)).ToArgb() == Theme.Green.ToArgb(), "Preview must capture the dashboard in front of other windows");
                    preview.Save(Path.Combine(output, "home-ready.png"));
                }
                readyHome.Close();
            });
            Check("hosted app: real desktop capture, annotation, save and teardown", () =>
            {
                using var fixture = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = new(50, 50, 1150, 750), TopMost = true, BackgroundImage = Fixture(1150, 750), AutoScaleMode = AutoScaleMode.None, ShowInTaskbar = false };
                fixture.Show(); Application.DoEvents();
                using var app = new CaptureApp(true, new SettingsStore(Path.Combine(data, "real-capture")), true, true);
                app.Settings.SmartSelection = false; app.Settings.AutoSave = true; app.Settings.CopyToClipboard = false;
                app.Settings.SaveDirectory = Path.Combine(output, "real-capture-exports");
                var initialCaptureCount = app.Settings.CaptureCount;
                var before = Directory.Exists(app.Settings.SaveDirectory) ? Directory.GetFiles(app.Settings.SaveDirectory, "*.png").Length : 0;
                using var timer = new System.Windows.Forms.Timer { Interval = 120 };
                var exercised = false;
                timer.Tick += (_, _) =>
                {
                    var overlay = Application.OpenForms.OfType<CaptureOverlay>().FirstOrDefault();
                    if (overlay is null) return;
                    timer.Stop(); exercised = true;
                    overlay.TestSelect(new(120, 150), new(900, 580)); overlay.TestTool(Tool.Arrow); overlay.TestSelect(new(350, 380), new(600, 250)); overlay.TestKey(Keys.Enter);
                };
                timer.Start(); app.StartCapture();
                var timeout = Stopwatch.StartNew();
                while (!exercised && timeout.Elapsed.TotalSeconds < 12) { Application.DoEvents(); Thread.Sleep(10); }
                Application.DoEvents();
                Assert(exercised && app.Settings.CaptureCount == initialCaptureCount + 1, "Real capture did not complete");
                Assert(Directory.GetFiles(app.Settings.SaveDirectory, "*.png").Length == before + 1, "Final PNG was not persisted");
                using var saved = new Bitmap(app.Settings.LastSavedFile!); Assert(saved.Size == new Size(780, 430), "Actual screenshot export dimensions incorrect");
                Assert(!Application.OpenForms.OfType<CaptureOverlay>().Any(), "Full-screen editor was not released");
                fixture.Close(); fixture.BackgroundImage?.Dispose();
            });
            Check("native launcher: editor process opens and exits while tray survives", () =>
            {
                var host = Native.FindWindow("QingSnap.NativeHost.v1", null); Assert(host != IntPtr.Zero, "Host vanished");
                Native.SendMessage(host, (int)Native.HostMessage, (IntPtr)3, (IntPtr)2);
                var timer = Stopwatch.StartNew(); IntPtr editor;
                while ((editor = Native.FindWindow(null, "QingSnap.Editor.Commands")) == IntPtr.Zero && timer.Elapsed.TotalSeconds < 12) Thread.Sleep(50);
                Assert(editor != IntPtr.Zero, "Native launcher did not start the editor");
                Native.GetWindowThreadProcessId(editor, out var id); Assert(id != Environment.ProcessId, "Launcher selected the test process");
                using var process = Process.GetProcessById((int)id);
                // Closing the command endpoint follows the same app exit path used after a capture.
                Native.PostMessage(editor, Native.ShowMessage, (IntPtr)5, IntPtr.Zero);
                Assert(process.WaitForExit(12000), "Editor process remained resident");
                Assert(Native.SendMessage(host, (int)Native.HostMessage, (IntPtr)2, IntPtr.Zero) != IntPtr.Zero, "Tray stopped after editor exit");
            });
        }
        Application.DoEvents();
        File.WriteAllText(Path.Combine(output, "test-results.json"), JsonSerializer.Serialize(new { passed = cases.Count - failures, failed = failures, desktop = SystemInformation.VirtualScreen.ToString(), cases }, new JsonSerializerOptions { WriteIndented = true }));
        return failures == 0 ? 0 : 1;
    }

    private static Bitmap Fixture(int width, int height)
    {
        var bitmap = new Bitmap(width, height);
        using var g = Graphics.FromImage(bitmap); g.Clear(Theme.Background); Theme.Prepare(g);
        Theme.Fill(g, new(40, 40, width - 80, height - 80), Color.White, 20);
        Theme.Text(g, "一张截图，留下此刻的灵感。", 85, 90, 32, Theme.Green, FontStyle.Bold);
        Theme.Text(g, "QING SNAP   /   CAPTURE WHAT MATTERS", 88, 146, 13, Theme.Muted);
        for (var y = 200; y < height - 80; y += 30) for (var x = 85; x < width - 90; x += 30)
        { using var b = new SolidBrush(Color.FromArgb(170 + x % 80, 175 + y % 75, 160 + (x + y) % 90)); g.FillRectangle(b, x, y, 25, 25); }
        return bitmap;
    }
}
