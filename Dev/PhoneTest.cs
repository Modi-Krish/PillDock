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
