using System;
using System.IO;
using System.Linq;
using System.Net.Security;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using PillDock.Phone;

namespace PillDock.Dev
{
    // Plays the phone: pairs, moves the real mouse, types into a window of its own and sends files both ways. Only through this PC's own loopback.
    static class PhoneTest
    {
        static async Task<Line> Call()
        {
            var c = new TcpClient(); await c.ConnectAsync("127.0.0.1", Line.Port); var s = new SslStream(c.GetStream(), false, (a, b, d, e) => true); await s.AuthenticateAsClientAsync("PillDock"); print = Trust.PrintOf(s.RemoteCertificate.GetRawCertData()); return new Line(s) { Room = int.MaxValue };
        }
        static string print;
        static JsonObject M(string t, params (string name, JsonNode value)[] more) { var m = new JsonObject { ["t"] = t }; foreach (var (n, v) in more) m[n] = v; return m; }
        static async Task<(Line line, string answer)> Enter(string id, string key, string what) { var l = await Call(); await l.Say(M("hello", ("id", id), ("key", key), ("for", what))); return (l, Line.Text(await l.Message(default), "t")); }

        public static async Task Run(App app, Action<string, bool> check, Func<Func<bool>, int, Task<bool>> until, Action<string, RECT> shot, RECT screen)
        {
            static async Task<bool> Listening() { try { using var c = new TcpClient(); await c.ConnectAsync("127.0.0.1", Line.Port); return true; } catch (SocketException) { return false; } }
            check("nobody listens before it is switched on", !await Listening()); app.Settings.PhoneRemote = true; bool up = false; for (int i = 0; i < 50 && !up; i++) { await Task.Delay(100); up = await Listening(); } check($"it listens once it is switched on ({Phones.Problem ?? "no trouble"})", up && Phones.Problem == null);
            app.ShowSettings(SettingsWindow.PhonePage); await Task.Delay(700); Phones.BeginPairing(); await Task.Delay(700); shot("phone-code", screen); string code = Phones.Code;
            string id, key; using (var l = await Call()) { var secret = Trust.Secret(code, print); await l.Say(M("pair", ("name", "Test phone"), ("proof", Trust.Proof(secret, "phone")))); var m = await l.Message(default); id = Line.Text(m, "id"); key = Line.Text(m, "key"); check("the phone is paired", Line.Text(m, "t") == "paired" && Line.Text(m, "proof") == Trust.Proof(secret, "pc") && Phones.All.Count == 1); }
            var (line, answer) = await Enter(id, key, "control"); check("and let in", answer == "ok" && await until(() => Phones.IsHere(id), 3000)); await Task.Delay(500); check("the PC says so: " + app.Moment.Text, app.Moment.Text?.Contains("Test phone") == true); shot("phone-paired", screen); app.ShowSettings(0); await Task.Delay(300); app.CloseSettingsForTest();

            Native.GetCursorPos(out var from); await line.Say(M("move", ("x", 40), ("y", 30))); check("the mouse moves", await until(() => { Native.GetCursorPos(out var p); return p.X > from.X && p.Y > from.Y; }, 2000));
            int clicks = 0; var box = new TextBox { Height = 60, AcceptsReturn = true }; var hit = new Button { Content = "Click", Height = 120 }; hit.Click += (s, e) => clicks++; var all = new StackPanel(); all.Children.Add(box); all.Children.Add(hit); var w = new Window { Title = "PillDock test phone", Width = 420, Height = 260, Left = 300, Top = 300, Topmost = true, Content = all }; w.Show(); var h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            for (int i = 0; i < 20 && Native.GetForegroundWindow() != h; i++) { Native.MayComeForward(); w.Activate(); Native.SetForegroundWindow(h); await Task.Delay(100); } box.Focus(); await Task.Delay(300); var front = Native.GetForegroundWindow(); check(front == h ? "its window is in front" : $"its window is in front, and not “{Native.Text(front)}” ({Native.ClassOf(front)})", front == h);
            await line.Say(M("text", ("s", "Grüße \U0001F600x"))); await line.Say(M("key", ("k", "backspace"), ("with", new JsonArray()))); check("it types: " + box.Text, await until(() => box.Text == "Grüße \U0001F600", 2000));
            await line.Say(M("key", ("k", "a"), ("with", new JsonArray("ctrl")))); await line.Say(M("text", ("s", "one\ntwo"))); check("shortcuts and new lines", await until(() => box.Text.Replace("\r", "") == "one\ntwo", 2000)); await line.Say(M("key", ("k", "left"), ("with", new JsonArray("shift")))); check("Shift with an arrow marks", await until(() => box.SelectedText == "o", 2000));
            var spot = hit.PointToScreen(new Point(hit.ActualWidth / 2, hit.ActualHeight / 2)); for (int i = 0; i < 40; i++) { Native.GetCursorPos(out var p); int dx = (int)spot.X - p.X, dy = (int)spot.Y - p.Y; if (Math.Abs(dx) < 30 && Math.Abs(dy) < 20) break; await line.Say(M("move", ("x", Math.Clamp(dx / 2, -300, 300)), ("y", Math.Clamp(dy / 2, -300, 300)))); await Task.Delay(40); }
            await line.Say(M("button", ("b", "left"), ("down", true))); await line.Say(M("button", ("b", "left"), ("down", false))); check("and clicks", await until(() => clicks == 1, 2000)); w.Close();

            async Task<bool> Did(JsonObject m) { await line.Say(m); while (true) { var r = await line.Message(default); if (Line.Text(r, "t") == "did") return Line.Flag(r, "well"); } }
            check("text for the clipboard arrives", await Did(M("copy", ("s", "from the phone"))) && Clipboard.GetText() == "from the phone"); check("only web pages are opened", !await Did(M("open", ("s", "file:///C:/Windows/System32/calc.exe"))) && !await Did(M("open", ("s", "calc.exe"))) && !await Did(M("do", ("w", "format"))));

            await line.Say(M("volume", ("v", 37))); bool has = app.Info.Volume != null; check(has ? "the volume follows" : "there is no sound on this PC", !has || await until(() => app.Info.Volume == 37, 3000));

            // ---- this screen on the phone. A window of a known colour is found in the picture, and touched there.
            var (eye, _) = await Enter(id, key, "screen"); await eye.Say(M("look", ("screen", 0), ("wide", 1000))); var main = Display.All().First(x => x.Primary).Bounds; async Task<(JsonObject m, System.Windows.Media.Imaging.BitmapSource b)> Frame() { var m = await eye.Message(default); int n = (int)Line.Number(m, "bytes"); var all = new MemoryStream(); while (all.Length < n) all.Write((await eye.Read(default)).Value.data); await eye.Say(M("next")); if (n == 0) return (m, null); all.Position = 0; return (m, new System.Windows.Media.Imaging.JpegBitmapDecoder(all, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0]); }
            JsonObject fm; System.Windows.Media.Imaging.BitmapSource fb; do (fm, fb) = await Frame(); while (fb == null || Line.Number(fm, "w") > 1000); check($"the phone sees the screen ({fb.PixelWidth}x{fb.PixelHeight} of {main.Width}x{main.Height})", Math.Abs((double)fb.PixelWidth / fb.PixelHeight - (double)main.Width / main.Height) < .01); await Task.Delay(300); check("the PC says so: " + app.Moment.Text, app.Moment.Text?.Contains("Sees this screen") == true);
            var red = new Window { Title = "PillDock test red", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, Left = 400, Top = 420, Width = 200, Height = 120, Background = System.Windows.Media.Brushes.Red }; int touched = 0; red.MouseLeftButtonUp += (s, e) => touched++; red.Show(); await Task.Delay(100); var corner = red.PointToScreen(new Point(100, 60)); double scaled = (double)Line.Number(fm, "w") / main.Width; bool seen = false; long small = long.MaxValue; var clock = System.Diagnostics.Stopwatch.StartNew(); int pictures = 0;
            while (!seen && clock.ElapsedMilliseconds < 6000) { var (m, b) = await Frame(); if (b == null) continue; pictures++; int px = (int)(corner.X * scaled) - (int)Line.Number(m, "x"), py = (int)(corner.Y * scaled) - (int)Line.Number(m, "y"); if (px < 0 || py < 0 || px >= b.PixelWidth || py >= b.PixelHeight) continue; var one = new byte[4]; new System.Windows.Media.Imaging.FormatConvertedBitmap(b, System.Windows.Media.PixelFormats.Bgr32, null, 0).CopyPixels(new Int32Rect(px, py, 1, 1), one, 4, 0); seen = one[2] > 200 && one[1] < 70 && one[0] < 70; if (seen) small = (long)b.PixelWidth * b.PixelHeight; }
            check($"a new window is in the picture, in its place, after {clock.ElapsedMilliseconds} ms", seen); check($"and only what changed is sent ({small} of {Line.Number(fm, "w") * Line.Number(fm, "h")})", small < Line.Number(fm, "w") * Line.Number(fm, "h") / 2);
            await line.Say(M("point", ("screen", 0), ("x", (int)Math.Round(corner.X / (main.Width - 1) * 65535)), ("y", (int)Math.Round(corner.Y / (main.Height - 1) * 65535)))); check("touching it puts the pointer there", await until(() => { Native.GetCursorPos(out var p); return Math.Abs(p.X - corner.X) <= 1 && Math.Abs(p.Y - corner.Y) <= 1; }, 2000)); await line.Say(M("button", ("b", "left"), ("down", true))); await line.Say(M("button", ("b", "left"), ("down", false))); check("and clicks it", await until(() => touched == 1, 2000)); red.Close(); eye.Dispose();

            // ---- the phone's screen here
            var (mirror, _) = await Enter(id, key, "show"); var visual = new System.Windows.Media.DrawingVisual(); using (var dc = visual.RenderOpen()) dc.DrawRectangle(new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Colors.Teal, System.Windows.Media.Colors.Orange, 60), null, new Rect(0, 0, 400, 860)); var rt = new System.Windows.Media.Imaging.RenderTargetBitmap(400, 860, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); rt.Render(visual); var enc = new System.Windows.Media.Imaging.JpegBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rt)); var jpeg = new MemoryStream(); enc.Save(jpeg);
            async Task<string> Picture() { await mirror.Say(M("frame", ("bytes", jpeg.Length))); var all = jpeg.ToArray(); for (int i = 0; i < all.Length; i += Line.Piece) await mirror.Send(all.AsMemory(i, Math.Min(Line.Piece, all.Length - i))); return Line.Text(await mirror.Message(default), "t"); }
            check("the phone's screen gets a window here", await Picture() == "next" && MirrorWindow.Last?.Window != null && MirrorWindow.Last.Shows == (400, 860)); await Task.Delay(700); shot("phone-mirror", screen); MirrorWindow.Last.Window.Close(); check("closing that ends it on the phone", await Picture() == "no"); mirror.Dispose();

            // ---- settings. Each is read, and a few of PillDock's own are changed; nothing of Windows is.
            async Task<JsonObject> Settings(JsonObject m) { await line.Say(m); while (true) { var r = await line.Message(default); if (Line.Text(r, "t") == "settings") return r; } } var pages = (await Settings(M("settings")))["pages"].AsArray(); var rows = pages.SelectMany(p => p["cards"].AsArray()).SelectMany(c => c["rows"].AsArray()).Select(r => r.AsObject()).ToList();
            check($"{rows.Count} settings in {pages.Count} pages, each with a name of its own", pages.Count == 2 && rows.Count > 55 && rows.Select(r => (string)r["id"]).Distinct().Count() == rows.Count); check("every slider is within its ends, every choice has a name", rows.Where(r => (string)r["kind"] == "slide").All(r => (double)r["value"] >= (double)r["min"] && (double)r["value"] <= (double)r["max"]) && rows.Where(r => (string)r["kind"] == "choice").All(r => (int)r["value"] >= 0 && (int)r["value"] < r["names"].AsArray().Count));
            check("Windows is told as it is", (bool)rows.First(r => (string)r["id"] == "dark")["value"] == Shine.Dark && (double)rows.First(r => (string)r["id"] == "pointer")["value"] == Knobs.PointerSpeed); bool was = app.Settings.Magnify; double icon = app.Settings.IconSize; var shape = app.Settings.Shape;
            await Settings(M("set", ("id", "pill.Magnify"), ("value", !was))); await Settings(M("set", ("id", "pill.IconSize"), ("value", 41))); await Settings(M("set", ("id", "pill.Shape"), ("value", 1))); check("switch, slider and choice change PillDock", app.Settings.Magnify != was && app.Settings.IconSize == 41 && app.Settings.Shape == DockShape.Soft); app.Settings.Magnify = was; app.Settings.IconSize = icon; app.Settings.Shape = shape;
            check("nonsense changes nothing", !Line.Flag(await Settings(M("set", ("id", "pill.Pins"), ("value", 1))), "well") && !Line.Flag(await Settings(M("set", ("id", "pill.IconSize"), ("value", "x"))), "well") && app.Settings.IconSize == icon);

            string name = "PillDock test " + Guid.NewGuid().ToString("N")[..6] + ".bin", there = Path.Combine(Files.Places.Own().First(p => p.name == "Downloads").path, name); var bytes = new byte[3_000_001]; new Random(4).NextBytes(bytes);
            var (send, _) = await Enter(id, key, "send"); await send.Say(M("file", ("name", name), ("size", bytes.Length))); await send.Message(default); for (int i = 0; i < bytes.Length; i += Line.Piece) await send.Send(bytes.AsMemory(i, Math.Min(Line.Piece, bytes.Length - i))); await send.Say(M("end")); var saved = await send.Message(default);
            check("a file from the phone is in Downloads", Line.Text(saved, "t") == "saved" && File.Exists(there) && File.ReadAllBytes(there).AsSpan().SequenceEqual(bytes)); await Task.Delay(500); shot("phone-file", screen); check("and the PC shows it: " + app.Moment.Text, app.Moment.Text?.Contains(name) == true); send.Dispose();
            Phones.SendForTest(id, there); JsonObject offer; do offer = await line.Message(default); while (Line.Text(offer, "t") != "offer"); var (get, _) = await Enter(id, key, "get"); await get.Say(M("get", ("id", Line.Text(offer, "id")))); var head = await get.Message(default); var got = new MemoryStream(); while (await get.Read(default) is var (m, data) && data != null) got.Write(data); await get.Say(M("saved"));
            check("and one goes to the phone", Line.Text(head, "name") == name && got.ToArray().AsSpan().SequenceEqual(bytes) && await until(() => Phones.Waiting(id) == 0, 2000)); get.Dispose(); File.Delete(there);

            Phones.Forget(id); bool cut = false; try { while (true) await line.Message(default); } catch (Exception ex) when (ex is IOException || ex is OperationCanceledException || ex is ObjectDisposedException) { cut = true; } check("a phone that is removed is cut off", cut); line.Dispose(); var (no, why) = await Enter(id, key, "control"); no.Dispose(); check("and stays out", why == "no");
            app.Settings.PhoneRemote = false; bool still = true; for (int i = 0; i < 30 && still; i++) { await Task.Delay(100); still = await Listening(); } check("switched off, nobody listens any more", !still);
        }
    }
}
