using System.Runtime.InteropServices;
using RegretPill.Shared;
using System.Drawing.Imaging;
using System.Text.Json;

namespace WukongGuard.Overlay;

internal static class InputSmoke
{
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    internal static int Run(string output)
    {
        Directory.CreateDirectory(output);
        SettingsStore.SmokeDirectory = Path.Combine(output, "profile");
        RegretPill.Shared.HistoryStore.SmokeDirectory = SettingsStore.SmokeDirectory;
        OverlayLog.SmokeDirectory = SettingsStore.SmokeDirectory;
        // No real controller, game, user preferences or saved games are changed by this test.
        SettingsStore.SaveGamepadMenuHold(false);
        var report = new List<string>();
        // Provide a separate foreground window on a clean Windows CI desktop.
        using var foregroundFixture = new Form { Text = "Input smoke fixture", Width = 320, Height = 160 };
        foregroundFixture.Show();
        foregroundFixture.Activate();
        WindowFocus.SetForegroundWindow(foregroundFixture.Handle);
        var previous = WindowFocus.GetForegroundWindow();
        report.Add($"Fixture={foregroundFixture.Handle}, foreground before constructor={previous}");
        using var alert = new AlertForm(managedSession: true);
        report.Add($"Foreground after constructor={WindowFocus.GetForegroundWindow()}");
        alert.HandleCreated += (_, _) => report.Add($"Foreground on handle creation={WindowFocus.GetForegroundWindow()}");
        alert.Activated += (_, _) => report.Add($"Unexpected toast activation at {Environment.TickCount64}");
        int exitCode = 1;
        alert.RunHidden(async () =>
        {
            try
            {
                CheckMenuGesture();
                await Task.Delay(100);
                var foreground = WindowFocus.GetForegroundWindow();
                report.Add($"Foreground before_start={previous}, after_start={foreground}, toast={alert.Handle}");
                Assert(!WindowFocus.IsWindowVisible(alert.Handle), "No window shown on startup");
                Assert(foreground != IntPtr.Zero && foreground != alert.Handle,
                    "Starting the hidden overlay does not take foreground");
                if (foreground != previous) report.Add("NOTE: Another foreground change occurred during startup");
                const string id = "ch1_wight_before_secret_entry";
                string[] source = { "若尚未击败幽魂，一旦进入旧观音禅院，幽魂将消失。", "一级测试", "二级测试", "三级测试" };
                SettingsStore.SaveLanguage("en");
                alert.ShowAlert(id, source);
                Assert(WindowFocus.IsWindowVisible(alert.Handle), "Native toast window is visible");
                Assert(alert.Controls.OfType<Label>().All(l => WindowFocus.IsWindowVisible(l.Handle)),
                    "All toast labels are visible");
                Assert(Contains(alert, "The Wandering Wight") && Contains(alert, "Closes in"), "English toast");
                Capture(alert, "toast-en.png");
                SettingsStore.SaveLanguage("zh");
                Assert(WindowFocus.GetForegroundWindow() == foreground,
                    "Showing the notification preserves foreground");
                int styles = GetWindowLong(alert.Handle, -20 /* GWL_EXSTYLE */);
                Assert((styles & 0x08080020) == 0x08080020,
                    "Live toast has NOACTIVATE, LAYERED and TRANSPARENT styles");
                Assert(SendMessage(alert.Handle, 0x0021, IntPtr.Zero, IntPtr.Zero) == new IntPtr(3),
                    "Mouse activation is rejected");
                Assert(SendMessage(alert.Handle, 0x0084, IntPtr.Zero, IntPtr.Zero) == new IntPtr(-1),
                    "Mouse hit testing passes through the toast");
                // A hotkey received while another application is active must not open details.
                SendMessage(alert.Handle, 0x0312, new IntPtr(1), IntPtr.Zero);
                Assert(!Application.OpenForms.OfType<DetailForm>().Any(),
                    "Details remain closed when the game is not foreground");
                await Task.Delay(750);
                Assert(Contains(alert, "若尚未击败幽魂") && Contains(alert, "弹窗"), "Visible toast changes to Chinese");
                Capture(alert, "toast-zh.png");
                AssertForeground(foreground);
                int samples = 0;
                int externalChanges = 0;
                var lastForeground = foreground;
                var deadline = Environment.TickCount64 + 9800;
                while (Environment.TickCount64 < deadline)
                {
                    await Task.Delay(25);
                    var current = WindowFocus.GetForegroundWindow();
                    if (current == alert.Handle)
                        throw new InvalidOperationException("Passive toast acquired foreground");
                    if (current != lastForeground) { externalChanges++; lastForeground = current; }
                    if (Application.OpenForms.OfType<DetailForm>().Any())
                        throw new InvalidOperationException("Details opened without an explicit request");
                    samples++;
                }
                Assert(!WindowFocus.IsWindowVisible(alert.Handle), "The notification closes automatically after ten seconds");
                report.Add($"PASS: Toast never acquired foreground throughout notification and expiry ({samples} samples)");
                report.Add($"NOTE: Foreground changes between other windows during test={externalChanges}");
                SettingsStore.SaveLanguage("en");
                alert.ShowAlert(id, source);
                alert.ShowAlert("hidden_ch1_old_guanyin", new[] { "第一章还有一处可回访的隐藏地区。", "一", "二", "三" });
                alert.OpenDetail("smoke");
                var detail = Application.OpenForms.OfType<DetailForm>().Single();
                var more = detail.Controls.OfType<Button>().Single(b => b.Text == "More hints");
                more.PerformClick();
                Assert(Contains(detail, "Check an early boss"), "Reveal in English");
                SettingsStore.SaveLanguage("zh");
                await Task.Delay(750);
                Assert(Contains(detail, "一级测试") && more.Text == "更多提示", "Live detail retains hint level in Chinese");
                SettingsStore.SaveLanguage("en");
                await Task.Delay(750);
                more.PerformClick();
                more.PerformClick();
                Assert(!more.Enabled && Contains(detail, "Defeat the Wandering Wight"), "Last English hint");
                Capture(detail, "detail-en.png");
                CheckHintLayout(alert.MessageLabel, detail.MessageLabel);
                detail.Close();
                await Task.Delay(250);
                Assert(Contains(alert, "You can return") && Contains(alert, "Secret area"), "Queued secret area renders in English");
                Assert(WindowFocus.IsWindowVisible(alert.Handle) && WindowFocus.GetForegroundWindow() != alert.Handle,
                    "Queued toast is visible without activating");
                foreground = WindowFocus.GetForegroundWindow();
                alert.Close();
                Assert(WindowFocus.GetForegroundWindow() == foreground,
                    "Showing again and exiting the overlay preserves foreground");
                exitCode = 0;
            }
            catch (Exception ex) { report.Add("FAIL: " + ex); }
            finally
            {
                File.WriteAllLines(Path.Combine(output, "input-smoke.txt"), report);
                bool owned = !alert.IsDisposed && WindowFocus.GetForegroundWindow() == alert.Handle;
                if (!alert.IsDisposed) alert.Close();
                if (owned && WindowFocus.IsWindow(previous)) WindowFocus.SetForegroundWindow(previous);
            }
        });
        return exitCode;

        bool Contains(Form form, string value) => form.Controls.OfType<Label>().Any(l => l.Text.Contains(value));

        void Capture(Form form, string name)
        {
            using var bitmap = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
            bitmap.Save(Path.Combine(output, name), ImageFormat.Png);
        }

        void Assert(bool valid, string name)
        { if (!valid) throw new InvalidOperationException(name); report.Add("PASS: " + name); }

        void AssertForeground(IntPtr expected)
        {
            var actual = WindowFocus.GetForegroundWindow();
            if (actual != expected)
                throw new InvalidOperationException($"Foreground changed: expected={expected}, actual={actual}");
        }

        void CheckHintLayout(Label toast, Label detail)
        {
            var path = Path.Combine(AppContext.BaseDirectory, "..", "rules.json");
            if (!File.Exists(path)) return; // A standalone developer build has no installed rules.
            using var rules = JsonDocument.Parse(File.ReadAllText(path));
            var index = 0;
            foreach (var rule in rules.RootElement.GetProperty("Rules").EnumerateArray())
            {
                var id = rule.GetProperty("Id").GetString()!;
                var source = rule.GetProperty("Spoilers").Deserialize<string[]>()!;
                for (int level = 0; level < 4; level++)
                {
                    foreach (var value in new[] { source[level], AlertText.Level(id, source, level) })
                    {
                        var label = level == 0 ? toast : detail;
                        var size = TextRenderer.MeasureText(value, label.Font, new Size(label.Width, int.MaxValue),
                            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                        if (size.Height > label.Height || size.Width > label.Width)
                            throw new InvalidOperationException($"Hint clipped: {id}/{level} {size} in {label.Size}");
                        index++;
                    }
                }
            }
            Assert(index == 104, "All 52 hints fit in both languages at the test desktop DPI");
        }

        void CheckMenuGesture()
        {
            var gesture = new GamepadMenuGesture();
            Assert(!gesture.Update(0, true, true, 0) && !gesture.Update(0, true, true, 2000),
                "Menu already held before notification cannot open details");
            gesture.Update(0, true, false, 2100);
            Assert(!gesture.Update(0, true, true, 2200) && !gesture.Update(0, true, true, 3199),
                "A new Menu press shorter than one second cannot open details");
            Assert(gesture.Update(0, true, true, 3200) && !gesture.Update(0, true, true, 5000),
                "A deliberate one-second Menu hold opens details once per press");
            gesture.Update(0, true, false, 5100);
            gesture.Update(0, true, true, 5200);
            Assert(gesture.Update(0, true, true, 6200), "Releasing permits another deliberate Menu hold");
            gesture.Reset();
            gesture.Update(1, true, false, 0);
            gesture.Update(1, true, true, 100);
            gesture.Update(1, false, false, 500);
            Assert(!gesture.Update(1, true, true, 1500), "Disconnecting cancels an incomplete Menu hold");
            gesture.Reset();
            Assert(!gesture.Update(0, true, true, 10000), "Changing foreground cancels a stale Menu hold");
        }
    }
}
