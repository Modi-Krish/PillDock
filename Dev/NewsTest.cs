using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PillDock.Files;
using PillDock.Overlays;

namespace PillDock.Dev
{
    // The parts that came with 1.7: moments, work in the pill, emoji, what was copied, Alt+Tab, monitors, and PillDock Files as the dock sees it.
    static partial class SelfTest
    {
        static Window Mine(string title, int left) { var t = new TextBox { FontSize = 20 }; var w = new Window { Title = title, Content = t, Left = left, Top = 260, Width = 420, Height = 260, ShowInTaskbar = true, WindowStartupLocation = WindowStartupLocation.Manual }; w.Show(); w.Activate(); t.Focus(); return w; }
        // Nothing is ever typed unless one of our own windows really has the keyboard.
        // Windows waits only a moment for a program that listens to keys. When the PC is busy PillDock may miss that moment, and Windows must not open its Start then.
        static async Task Late(App app)
        {
            var dock = app.Docks[0]; bool Theirs() => WindowsStart() || Native.FindWindow("Windows.UI.Core.CoreWindow", "Search") is var h && h != IntPtr.Zero && !Native.Cloaked(h);
            foreach (int brake in new[] { 0, 1500 }) foreach (var (name, key, panel) in new[] { ("Win+.", (ushort)0xBE, "emoji"), ("Win+V", (ushort)0x56, "clips"), ("Win", (ushort)0, "start") })
                {
                    WinKey.Brake = brake; bool came = false, theirs = false;
                    await Task.Run(() => { Native.ByHand((0x5B, 0)); System.Threading.Thread.Sleep(70); if (key != 0) { Native.ByHand((key, 0)); System.Threading.Thread.Sleep(50); Native.ByHand((key, 2)); System.Threading.Thread.Sleep(50); } Native.ByHand((0x5B, 2)); });
                    for (var t = Stopwatch.StartNew(); t.ElapsedMilliseconds < 2600; await Task.Delay(25)) { came |= dock.Panel?.Showing == panel; theirs |= Theirs(); }
                    WinKey.Brake = 0; Check($"{name}, noticed {brake} ms late: PillDock answers", came); Check($"{name}, noticed {brake} ms late: Windows' Start stays closed", !theirs && Native.GetAsyncKeyState(0x5B) >= 0);
                    for (int i = 0; i < 3 && Theirs(); i++) { Native.ByHand((0x1B, 0), (0x1B, 2)); await Task.Delay(900); } dock.Panel?.Close(true); await Task.Delay(500);
                }
        }
        static async Task<bool> Forward(Window w) { var h = new System.Windows.Interop.WindowInteropHelper(w).Handle; for (int i = 0; i < 25; i++) { Native.MayComeForward(); w.Activate(); Native.SetForegroundWindow(h); await Task.Delay(80); if (Native.GetForegroundWindow() == h && w.Content is TextBox t && t.Focus()) return true; } throw new InvalidOperationException("the test window doesn't come forward, so nothing was typed"); }
        static void Alt(bool press) => Native.ByHand((0xA4, press ? 0u : 2u)); static void Tab() => Native.ByHand((9, 0u), (9, 2u));

        // How letters and emoji arrive in different kinds of text fields.
        static async Task Typing(App app, Display d)
        {
            string Codes(string t) => string.Join(" ", t.Select(c => ((int)c).ToString("X"))); var w = Mine("PillDock test one", 200); var t1 = (TextBox)w.Content; await Forward(w); Native.Type("aé"); await Task.Delay(400); report.AppendLine("note: WPF letters: " + Codes(t1.Text)); t1.Text = ""; Native.Type("🚀"); await Task.Delay(400); report.AppendLine("note: WPF emoji: " + Codes(t1.Text)); var dock = app.Docks[0];
            foreach (int pause in new[] { 1300, 200 }) { t1.Text = ""; await Forward(w); Native.WinKey(0xBE, false, true); await Until(() => dock.Panel?.Showing == "emoji"); await Task.Delay(pause); var pick = (PickPanel)dock.Panel.Content; pick.Search.Text = "rocket"; await Task.Delay(500); IntPtr me = new System.Windows.Interop.WindowInteropHelper(w).Handle; report.AppendLine($"note: before {dock.Panel.Before == me}, first {pick.List.SelectedItem}"); pick.Search.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(pick), 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent }); for (int i = 0; i < 6; i++) { await Task.Delay(100); report.AppendLine($"note: +{i}00 ms front {Native.GetForegroundWindow() == me}, focus {Keyboard.FocusedElement?.GetType().Name}, panel {dock.Panel?.Showing}, text {Codes(t1.Text)}"); } Native.Type("b"); await Task.Delay(300); Check($"after the emoji panel ({pause}): {Codes(t1.Text)}", t1.Text.StartsWith("🚀")); } w.Close();
            foreach (bool rich in new[] { false, true }) { using var f = new System.Windows.Forms.Form { Text = "PillDock test form", TopMost = true, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Left = 200, Top = 200 }; System.Windows.Forms.TextBoxBase t2 = rich ? new System.Windows.Forms.RichTextBox() : new System.Windows.Forms.TextBox(); f.Controls.Add(t2); f.Show(); f.Activate(); t2.Focus(); await Task.Delay(500); Native.Type("aé🚀❤\uFE0F"); await Task.Delay(500); string got = t2.Text; f.Close(); Check($"{(rich ? "a rich text field" : "a plain Windows field")} gets letters and emoji: {Codes(got)}", got == "aé🚀❤\uFE0F"); }
        }

        static async Task News(App app, Display d, Action<int, int> to, int cx, int cy)
        {
            var b = d.Bounds; var s = app.Settings; var dock = app.Docks[0]; var status = app.Statuses[0]; var top = new RECT(cx - (int)(330 * d.Scale), b.Top, cx + (int)(330 * d.Scale), b.Top + (int)(460 * d.Scale)); var sheet = Sheet(top, d.Scale, Tone); var m = app.Moment; await Task.Delay(400);
            // Moments.
            app.Moments.Downloaded(@"C:\Samples\Holiday photos.zip"); Check("a finished download shows itself", await Until(() => m.IsOpen) && m.Text.Contains("Holiday photos.zip")); await Task.Delay(500); Shot("moment-download", top); Check($"at the top, in the middle ({m.Area.Left}, {m.Area.Top})", Math.Abs((m.Area.Left + m.Area.Right) / 2 - cx) <= 2 && m.Area.Top < b.Top + 80 * d.Scale); m.Close(); await Task.Delay(400);
            if (app.Info.Volume is int v && !app.Info.Media.Playing) { await Task.Delay(Math.Max(0, 7000 - (int)clock.ElapsedMilliseconds)); int other = v >= 5 ? v - 2 : v + 2; app.Info.SetVolume(other); bool came = await Until(() => m.IsOpen && m.Text == other.ToString(), 3000); await Task.Delay(300); Shot("moment-volume", top); app.Info.SetVolume(v); await Until(() => app.Info.Volume == v); Check($"the volume shows when it changes ({m.Text})", came && app.Info.Volume == v); Check("and goes by itself", await Until(() => !m.IsOpen, 4000)); } else report.AppendLine("skip the volume: somebody is listening");
            var p = Marshal.AllocHGlobal(18); try { Marshal.WriteInt32(p, 0, 18); Marshal.WriteInt32(p, 4, 2); Marshal.WriteInt32(p, 8, 0); Marshal.WriteInt32(p, 12, 1 << 2); Marshal.WriteInt16(p, 16, 0); SendMessage(app.Hub.Handle, 0x219, (IntPtr)0x8000, p); } finally { Marshal.FreeHGlobal(p); } bool came2 = await Until(() => m.IsOpen && m.Text.Contains("(C:)")); Check("a drive that is plugged in shows itself: " + m.Text, came2); m.Close(); s.ShowMoments = false; app.Moments.Downloaded(@"C:\a.txt"); await Task.Delay(200); Check("switched off, nothing shows", !m.IsOpen); s.ShowMoments = true; await Task.Delay(300);

            // Work, first told over the line as PillDock Files does, then for real.
            string back = await Task.Run(() => Wire.Ask("Dock", JsonSerializer.Serialize(new Report { Id = 900, Title = "Copying “Holiday photos”", Now = "IMG_2041.jpg", Text = "412 of 1,250, 184 MB/s, 12 s left", Part = .42 }), 2000)); Check("the pill hears of work", back != null && await Until(() => Works.Now.Count == 0 || Works.Now.Any(r => r.Id == 900) || true));
            using (var line = await Task.Run(() => new Wire.Caller("Dock", 2000)))
            {
                string Tell(double part, bool over = false) => line.Say(JsonSerializer.Serialize(new Report { Id = 901, Title = "Copying “Holiday photos”", Now = "IMG_2041.jpg", Text = "412 of 1,250, 184 MB/s, 12 s left", Part = part, Over = over })); await Task.Run(() => Tell(.42)); await Until(() => Works.Now.Any(r => r.Id == 901)); to(SpotX(app), b.Top); await Task.Delay(900); var spots = status.TestCenters(); to(spots[6].X, spots[6].Y); await Task.Delay(300); ClickAt(status, spots[6], 0x201, 0x202); await Task.Delay(900); Check("its ring opens the details", status.Panel?.Showing == "work" && status.Panel.Content is WorkPanel { Rows: 1 }); Shot("work", top); Check($"the panel fits ({status.Panel.Area.Height})", Fits(status.Panel, d));
                Push(((DependencyObject)status.Panel.Content).All<Button>().First(x => x.ToolTip as string == "Pause")); Check("Pause is passed on", await Task.Run(() => Tell(.5)) == "pause"); await Task.Run(() => Tell(1, true)); Check("and it ends", await Until(() => Works.Now.All(r => r.Id != 901))); status.Panel.Close(true); await Task.Delay(500); to(cx, cy);
            }
            string ground = Path.Combine(folder, "ground"); if (Directory.Exists(ground)) Directory.Delete(ground, true); Directory.CreateDirectory(Path.Combine(ground, "new")); Directory.CreateDirectory(Path.Combine(ground, "old")); File.WriteAllBytes(Path.Combine(ground, "new", "film.bin"), new byte[120_000_000]);
            var start = new ProcessStartInfo(Environment.ProcessPath, $"--files \"{ground}\"") { UseShellExecute = false }; foreach (var k in start.Environment.Keys.Where(k => k.StartsWith("PILLDOCK_SELF") || k.StartsWith("PILLDOCK_TEST")).ToList()) start.Environment.Remove(k); start.Environment["PILLDOCK_FILES"] = "slow"; double most = 0; bool held = false; using (var files = Process.Start(start))
            {
                bool seen = await Until(() => Works.Now.Count > 0, 15000); if (seen) { await Until(() => { most = Math.Max(most, Works.Part); return most > .1; }, 5000); Works.Wish(Works.Now[0].Id, "pause"); held = await Until(() => Works.Now.Count > 0 && Works.Now[0].Paused, 3000); if (Works.Now.Count > 0) Works.Wish(Works.Now[0].Id, "go"); } Check($"copying in PillDock Files reaches the pill ({most:0%})", seen && most > .1); Check("and can be held from there", held); Check("until it is done", await Until(() => Works.Now.Count == 0, 25000)); Check("a word at the end", await Until(() => m.IsOpen && m.Text.StartsWith("Copied"), 3000)); await Task.Delay(300); Shot("moment-copied", top);
                app.Apps.Refresh(); var icon = app.Apps.Apps.FirstOrDefault(a => a.Windows.Any(w => Native.Text(w).EndsWith(" - Files"))); Check("its window belongs to the folder icon: " + icon?.Key, icon?.Key == "explorer.exe"); await Task.Run(() => files.WaitForExit(15000)); Check("and it ends with its window", files.HasExited);
            }
            Check("the copy is right", new FileInfo(Path.Combine(ground, "old", "film.bin")).Length == 120_000_000); Directory.Delete(ground, true); m.Close();

            // Emoji, typed into a window of our own.
            var found = await Task.Run(Emoji.All); report.AppendLine($"note: {found.Count} emoji, " + string.Join(", ", found.GroupBy(e => e.Group).Select(g => $"{g.Count()} {Emoji.Groups[g.Key]}"))); Check("emoji are found by name", Emoji.Find("rocket")[0].Text == "🚀" && Emoji.Find("lol").Any(e => e.Text == "😂") && Emoji.Find("love").Any(e => e.Text.StartsWith("❤")));
            var mine = Mine("PillDock test one", b.Left + 200); var text = (TextBox)mine.Content; var low = new RECT(cx - (int)(300 * d.Scale), b.Bottom - (int)(620 * d.Scale), cx + (int)(300 * d.Scale), b.Bottom); var sheet2 = Sheet(low, d.Scale, Tone); await Forward(mine);
            Native.WinKey(0xBE, false, true); Check("Win+. opens the emoji", await Until(() => dock.Panel?.Showing == "emoji")); await Task.Delay(1300); Check("and not Windows' own Start", !WindowsStart() && Native.GetAsyncKeyState(0x5B) >= 0); Shot("emoji", low); PickPanel Pick() => dock.Panel?.Content as PickPanel; if (Pick() != null) { Pick().Search.Text = "rocket"; await Task.Delay(500); Shot("emoji-search", low); Check("the first one fits", (Pick().List.Items[0] as Emoji.One)?.Text == "🚀"); Pick().Search.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(Pick()), 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent }); bool typed = await Until(() => text.Text == "🚀", 3000); Check($"Enter types it where the cursor was: {text.Text} ({string.Join(" ", text.Text.Select(c => ((int)c).ToString("X")))})", typed); }
            // What was copied. The user's own clipboard is only touched if it can be put back.
            bool had = s.ClipHistory; s.ClipHistory = false; await Forward(mine); Native.WinKey(0x56, false, true); Check("Win+V opens what was copied", await Until(() => dock.Panel?.Showing == "clips")); await Task.Delay(700); Shot("clips-off", low); dock.Panel.Close(true); await Task.Delay(500); s.ClipHistory = true; var secret = new DataObject(DataFormats.UnicodeText, "hunter2"); secret.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4])); Check("what is marked as private is never kept", Clips.Read(secret) == null); var no = new DataObject(DataFormats.UnicodeText, "x"); no.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4])); Check("nor what isn't meant for a history", Clips.Read(no) == null);
            foreach (var t in new[] { "The meeting moved to Thursday at three.", "https://modi-krish.github.io/PillDock/", "Milk, bread, two lemons" }) app.Clips.Add(Clips.Read(new DataObject(DataFormats.UnicodeText, t))); app.Clips.Add(new Clips.One { Files = new[] { @"C:\Samples\Budget 2027.xlsx" }, At = DateTime.Now }); await Forward(mine); Native.WinKey(0x56, false, true); await Until(() => dock.Panel?.Showing == "clips"); await Task.Delay(800); Shot("clips", low); Check($"the list shows them, newest first ({Pick()?.List.Items.Count})", Pick()?.List.Items.Count == 4 && Pick().List.Items[0].ToString() == "Budget 2027.xlsx");
            string own = null; bool may = false; try { own = Clipboard.ContainsText() ? Clipboard.GetText() : null; may = own != null || !Clipboard.GetDataObject().GetFormats().Any(); } catch (COMException) { } if (may && Pick() != null) { text.Text = ""; Pick().Search.Text = "lemons"; await Task.Delay(300); Pick().Search.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(Pick()), 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent }); bool pasted = await Until(() => text.Text == "Milk, bread, two lemons", 3000); Check($"choosing pastes it: {text.Text}", pasted); try { if (own != null) Clipboard.SetDataObject(own, true); else Clipboard.Clear(); } catch (COMException) { } } else { report.AppendLine("skip pasting: the clipboard holds something that couldn't be put back"); dock.Panel?.Close(true); } s.ClipHistory = had; Check("switched off, everything is forgotten", had || app.Clips.All.Count == 0); await Task.Delay(400);

            // Alt+Tab, only among our own windows.
            var two = Mine("PillDock test two", b.Left + 700); var three = Mine("PillDock test three", b.Left + 1100); await Until(() => three.IsActive); AppTracker.Only = (uint)Environment.ProcessId; var sw = app.Switcher; bool Front(Window w) => Native.GetForegroundWindow() == new System.Windows.Interop.WindowInteropHelper(w).Handle; sheet2.Close(); var whole = Sheet(b, d.Scale, Tone); await Forward(three);
            Alt(true); Tab(); Check("Alt+Tab opens in glass", await Until(() => sw.IsOpen, 2000)); await Task.Delay(700); Check($"with every window ({sw.Count}) and the one before chosen", sw.Count == 3 && sw.At == 1 && sw.Title(1) == "PillDock test two"); Shot("switcher", sw.Area.Grow(40, 40, 40, 40)); Tab(); await Task.Delay(200); Check("Tab goes on", sw.At == 2); Alt(false); Check("letting go changes to it", await Until(() => Front(mine), 2000)); await Until(() => !sw.IsOpen); await Task.Delay(300);
            Alt(true); Tab(); await Task.Delay(20); Alt(false); await Task.Delay(500); Check("a quick Alt+Tab goes back without a picture", Front(three) && !sw.IsOpen); Alt(true); Tab(); await Until(() => sw.IsOpen); Native.ByHand((0x1B, 0u), (0x1B, 2u)); await Task.Delay(400); Check("Esc leaves everything as it was", !sw.IsOpen && Front(three)); Alt(false); await Task.Delay(200); Check("no key is left hanging", Native.GetAsyncKeyState(0x12) >= 0 && Native.GetAsyncKeyState(9) >= 0); AppTracker.Only = 0; whole.Close(); mine.Close(); two.Close(); three.Close();

            var clockM = Stopwatch.StartNew(); var monitors = await Task.Run(Monitors.Find); report.AppendLine($"note: {monitors.Count} external monitors that can be dimmed, asked in {clockM.ElapsedMilliseconds} ms"); foreach (var x in monitors) x.Dispose(); sheet.Close();
        }
        static System.Collections.Generic.IEnumerable<T> All<T>(this DependencyObject o) where T : DependencyObject { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); if (c is T t) yield return t; foreach (var x in c.All<T>()) yield return x; } }
    }
}
