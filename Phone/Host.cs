using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace PillDock.Phone
{
    // What a phone can do here. Kept apart from the network, so that can be tried without moving anybody's mouse.
    interface IHands
    {
        void Move(int x, int y); void Button(string which, bool down); void Wheel(int x, int y);
        void Type(string text); void Key(string name, IReadOnlyCollection<string> with); bool Do(string what); bool Copy(string text); bool Open(string link);
        void Point(int screen, double x, double y); // a place on a screen, in parts of its size
        int Screens { get; } bool Shares { get; } IEye Open(); IMirror Mirror(string phone);
        JsonArray Settings(); bool Set(string id, JsonNode value);
        void Volume(int percent); JsonObject Now(); // what the phone shows: volume, muted, and the song if there is one
    }

    // A look at one of the screens. Only what has changed since the last one is drawn; Jpeg is null when nothing has. The pointer is given for the whole picture.
    sealed class Shot { public int Wide, High, X, Y, W, H, PointerX, PointerY; public byte[] Jpeg; }
    interface IEye : IDisposable { Shot Look(int screen, int wide, bool all); }
    // The phone's own screen, shown here. Draw says false once somebody has closed it.
    interface IMirror : IDisposable { bool Draw(byte[] jpeg); }

    // A file waiting for a phone to fetch it.
    sealed class Offer { public string Id, Phone, Path, Name; public long Size; }

    // Listens for paired phones on the local network. Runs only while it is switched on in the settings.
    sealed class Host : IDisposable
    {
        readonly Trust trust; readonly IHands hands; readonly Func<string> inbox; readonly string name; readonly int port; readonly CancellationTokenSource stop = new CancellationTokenSource();
        readonly object gate = new object(); readonly Dictionary<Line, Paired> here = new Dictionary<Line, Paired>(); readonly List<Offer> offers = new List<Offer>(); TcpListener tcp; UdpClient udp; int strangers;
        const int MostStrangers = 8;
        public event Action<string> Came, Went; public event Action<string, string> Received, Delivered; public event Action<string, bool> Watched; public event Action<Exception> Trouble;
        public bool Locked { get; private set; }

        public Host(Trust trust, IHands hands, Func<string> inbox, string name, int port = Line.Port) { this.trust = trust; this.hands = hands; this.inbox = inbox; this.name = name; this.port = port; }

        public void Start()
        {
            tcp = new TcpListener(IPAddress.Any, port); tcp.Start(); _ = Accept();
            try { udp = new UdpClient(new IPEndPoint(IPAddress.Any, port)); _ = Answer(); } catch (SocketException ex) { Trouble?.Invoke(ex); } // the address can still be typed in
        }
        public void Dispose() { stop.Cancel(); tcp?.Stop(); udp?.Dispose(); List<Line> all; lock (gate) all = here.Keys.ToList(); foreach (var l in all) l.Dispose(); }

        // Only ever somebody near: the home network, a hotspot, or a private network of one's own.
        internal static bool Near(IPAddress a)
        {
            if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4(); if (IPAddress.IsLoopback(a)) return true; if (a.AddressFamily != AddressFamily.InterNetwork) return a.IsIPv6LinkLocal || a.IsIPv6UniqueLocal;
            var b = a.GetAddressBytes(); return b[0] == 10 || b[0] == 172 && b[1] is >= 16 and < 32 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254 || b[0] == 100 && b[1] is >= 64 and < 128;
        }
        // Where a phone can reach this PC, the real network first.
        public static List<string> Addresses() => NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback).Select(n => n.GetIPProperties()).OrderByDescending(p => p.GatewayAddresses.Count > 0)
            .SelectMany(p => p.UnicastAddresses).Select(u => u.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork && Near(a) && !a.ToString().StartsWith("169.254.")).Select(a => a.ToString()).Distinct().ToList();

        // ---- being found

        // A phone asks around who is there. Strangers only get an answer while a code is shown; a phone that knows us names us.
        async Task Answer()
        {
            while (!stop.IsCancellationRequested)
                try
                {
                    var r = await udp.ReceiveAsync(stop.Token); if (r.Buffer.Length > 512 || !Near(r.RemoteEndPoint.Address)) continue;
                    if (JsonNode.Parse(r.Buffer) is not JsonObject m || Line.Number(m, "pilldock") != 1) continue; if (!trust.Pairing && Line.Text(m, "print") != trust.Print) continue;
                    await udp.SendAsync(JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["pilldock"] = 1, ["name"] = name, ["port"] = port, ["print"] = trust.Print }), r.RemoteEndPoint, stop.Token);
                }
                catch (Exception ex) when (ex is JsonException || ex is SocketException || ex is InvalidOperationException && ex is not ObjectDisposedException) { } // not for us, or that phone has gone
                catch (Exception ex) when (ex is OperationCanceledException || ex is ObjectDisposedException) { return; }
        }

        // ---- connections

        async Task Accept()
        {
            while (!stop.IsCancellationRequested)
                try { var c = await tcp.AcceptTcpClientAsync(stop.Token); if (!Near(((IPEndPoint)c.Client.RemoteEndPoint).Address) || Interlocked.Increment(ref strangers) > MostStrangers && Free()) { c.Dispose(); continue; } c.NoDelay = true; var s = c.GetStream(); _ = Task.Run(() => Serve(s, c)); }
                catch (Exception ex) when (ex is OperationCanceledException || ex is ObjectDisposedException) { return; }
                catch (SocketException ex) { if (stop.IsCancellationRequested) return; Trouble?.Invoke(ex); await Task.Delay(500); }
        }
        bool Free() { Interlocked.Decrement(ref strangers); return true; }
        // Somebody who came another way, by Bluetooth. Everything after that is the same.
        public void Welcome(Stream s, IDisposable of) { if (stop.IsCancellationRequested || Interlocked.Increment(ref strangers) > MostStrangers && Free()) { of.Dispose(); return; } _ = Task.Run(() => Serve(s, of)); }
        public string Radio; // the Bluetooth address of this PC, for phones to remember. Null without Bluetooth

        async Task Serve(Stream s, IDisposable c)
        {
            bool stranger = true; void Met() { if (stranger) { stranger = false; Interlocked.Decrement(ref strangers); } }
            try
            {
                using (c)
                {
                    using var tls = new SslStream(s);
                    using (var limit = CancellationTokenSource.CreateLinkedTokenSource(stop.Token)) { limit.CancelAfter(10000); await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = trust.Certificate }, limit.Token); }
                    using var line = new Line(tls); var m = await line.Message(stop.Token); string what = Line.Text(m, "t");
                    if (what == "pair") { await Pair(line, m); return; }
                    var who = what == "hello" ? trust.Known(Line.Text(m, "id"), Line.Text(m, "key")) : null; if (who == null) { await No(line, "unknown"); return; }
                    Met(); line.Room = int.MaxValue; var hello = State(); hello["t"] = "ok"; hello["name"] = name; if (Radio != null) hello["bt"] = Radio; await line.Say(hello, stop.Token);
                    lock (gate) here[line] = null; // so that forgetting the phone or switching off ends this too
                    try { switch (Line.Text(m, "for")) { case "send": await Take(line, who); break; case "get": await Give(line, who); break; case "screen": await Show(line, who); break; case "show": await Mirror(line, who); break; default: await Listen(line, who); break; } } finally { lock (gate) here.Remove(line); }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is AuthenticationException || ex is OperationCanceledException || ex is ObjectDisposedException || ex is InvalidDataException || ex is JsonException || ex is SocketException || ex is InvalidOperationException) { } // gone, or not one of ours
            catch (Exception ex) { Trouble?.Invoke(ex); }
            finally { Met(); }
        }
        static Task No(Line line, string why) => line.Say(new JsonObject { ["t"] = "no", ["why"] = why });

        async Task Pair(Line line, JsonObject m)
        {
            bool open = trust.Pairing; if (trust.Pair(Line.Text(m, "name"), Line.Text(m, "proof")) is not var (phone, key, proof)) { await No(line, open ? "code" : "closed"); return; }
            await line.Say(new JsonObject { ["t"] = "paired", ["proof"] = proof, ["id"] = phone.Id, ["key"] = key, ["name"] = name, ["bt"] = Radio ?? "" }, stop.Token);
        }

        // ---- mouse, keyboard and the rest

        async Task Listen(Line line, Paired who)
        {
            bool first; lock (gate) { first = !here.Values.Any(p => p?.Id == who.Id); here[line] = who; } line.Patience = TimeSpan.FromSeconds(20); var held = new HashSet<string>(); if (first) Came?.Invoke(who.Name);
            try
            {
                List<Offer> waiting; lock (gate) waiting = offers.Where(o => o.Phone == who.Id).ToList(); foreach (var o in waiting) await Tell(line, o);
                while (await line.Read(stop.Token) is var (m, _)) { if (m == null) throw new InvalidDataException("no file was expected"); await Heard(line, m, held); }
            }
            finally
            {
                foreach (var b in held) hands.Button(b, false); // never leave a button down because the phone went out of reach
                bool last; lock (gate) { here.Remove(line); last = !here.Values.Any(p => p?.Id == who.Id); } if (last) Went?.Invoke(who.Name);
            }
        }

        async Task Heard(Line line, JsonObject m, HashSet<string> held)
        {
            switch (Line.Text(m, "t"))
            {
                case "move": hands.Move(Small("x", 4000), Small("y", 4000)); break;
                case "wheel": hands.Wheel(Small("x", 4800), Small("y", 4800)); break;
                case "button": if (Line.Text(m, "b") is "left" or "right" or "middle") { string b = Line.Text(m, "b"); bool down = Line.Flag(m, "down"); if (down ? held.Add(b) : held.Remove(b)) hands.Button(b, down); } break;
                case "text": if (Line.Text(m, "s") is { Length: > 0 and <= 10000 } s) hands.Type(s); break;
                case "key": if (Line.Text(m, "k") is { Length: > 0 and <= 12 } k) hands.Key(k, (m["with"] as JsonArray)?.OfType<JsonValue>().Select(v => v.TryGetValue(out string w) ? w : "").Take(4).ToList() ?? new List<string>()); break;
                case "do": await Did(hands.Do(Line.Text(m, "w") ?? "")); break;
                case "copy": await Did(Line.Text(m, "s") is { Length: > 0 } c && hands.Copy(c)); break;
                case "open": await Did(Line.Text(m, "s") is { Length: > 0 and <= 4000 } l && hands.Open(l)); break;
                case "point": hands.Point((int)Line.Number(m, "screen"), Part("x"), Part("y")); break;
                case "settings": await line.Say(new JsonObject { ["t"] = "settings", ["pages"] = hands.Settings() }, stop.Token); break;
                case "set": { bool well = Line.Text(m, "id") is string i && hands.Set(i, m["value"]?.DeepClone()); await line.Say(new JsonObject { ["t"] = "settings", ["pages"] = hands.Settings(), ["well"] = well }, stop.Token); break; }
                case "volume": hands.Volume((int)Math.Clamp(Line.Number(m, "v"), 0, 100)); break;
                case "ping": await line.Say(new JsonObject { ["t"] = "pong" }, stop.Token); break;
            }
            double Part(string n) => Math.Clamp(Line.Number(m, n) / 65535.0, 0, 1);
            int Small(string n, int most) => (int)Math.Clamp(Line.Number(m, n), -most, most);
            Task Did(bool well) => line.Say(new JsonObject { ["t"] = "did", ["what"] = Line.Text(m, "w") ?? Line.Text(m, "t"), ["well"] = well }, stop.Token);
        }

        JsonObject State() { var s = hands.Now(); s["t"] = "state"; s["locked"] = Locked; return s; }
        public void TellLocked(bool on) { Locked = on; TellState(); }
        // Called for every little change on the PC; only what a phone would see of it is passed on.
        string told; public void TellState() { var all = Listening(); if (all.Count == 0) { told = null; return; } var s = State(); string now = s.ToJsonString(); if (now == told) return; told = now; foreach (var l in all) _ = Quietly(l.Say(JsonNode.Parse(now).AsObject())); }
        List<Line> Listening(string phone = null) { lock (gate) return here.Where(h => h.Value != null && (phone == null || h.Value.Id == phone)).Select(h => h.Key).ToList(); }
        public bool IsHere(string phone) => Listening(phone).Count > 0;
        static async Task Quietly(Task t) { try { await t; } catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException || ex is OperationCanceledException || ex is InvalidOperationException) { } }

        // A phone that is no longer wanted is cut off at once. Connections of others come back by themselves.
        public void Forget(string phone) { trust.Forget(phone); List<Line> all; lock (gate) { offers.RemoveAll(o => o.Phone == phone); all = here.Keys.ToList(); } foreach (var l in all) l.Dispose(); }

        // ---- this screen on the phone

        // A picture is only made when the phone has taken the ones before, so a slow network makes them fewer but never late.
        async Task Show(Line line, Paired who)
        {
            if (!hands.Shares) { await No(line, "off"); return; }
            line.Patience = TimeSpan.FromSeconds(20); int screen = 0, wide = 1280; bool all = true; using var room = new SemaphoreSlim(2, 64); using var over = CancellationTokenSource.CreateLinkedTokenSource(stop.Token); using var eye = hands.Open(); Watched?.Invoke(who.Name, true);
            async Task Hear()
            {
                try
                {
                    while (await line.Read(over.Token) is var (m, _))
                    {
                        if (m == null) throw new InvalidDataException("no file was expected");
                        switch (Line.Text(m, "t")) { case "next": if (room.CurrentCount < 2) room.Release(); break; case "look": screen = (int)Math.Clamp(Line.Number(m, "screen"), 0, 15); wide = (int)Math.Clamp(Line.Number(m, "wide", 1280), 320, 2560); all = true; break; }
                    }
                }
                finally { over.Cancel(); }
            }
            var hearing = Hear(); long said = Environment.TickCount64; int px = -1, py = -1;
            try
            {
                while (!over.IsCancellationRequested && hands.Shares)
                {
                    long began = Environment.TickCount64; await room.WaitAsync(over.Token); bool anew = all; all = false; int n = screen; var s = Locked ? null : await Task.Run(() => eye.Look(n, wide, anew), over.Token);
                    if (s == null && anew) all = true; bool news = s != null && (s.Jpeg != null || s.PointerX != px || s.PointerY != py);
                    if (!news && Environment.TickCount64 - said < 3000) { room.Release(); await Task.Delay(Locked ? 400 : 50, over.Token); continue; }
                    var m = new JsonObject { ["t"] = "frame", ["bytes"] = s?.Jpeg?.Length ?? 0, ["screens"] = hands.Screens, ["screen"] = n }; if (s != null) { m["w"] = s.Wide; m["h"] = s.High; m["x"] = s.X; m["y"] = s.Y; m["px"] = px = s.PointerX; m["py"] = py = s.PointerY; }
                    await line.Say(m, over.Token); for (int i = 0; i < (s?.Jpeg?.Length ?? 0); i += Line.Piece) await line.Send(s.Jpeg.AsMemory(i, Math.Min(Line.Piece, s.Jpeg.Length - i)), over.Token); said = Environment.TickCount64;
                    int left = (int)(40 - (Environment.TickCount64 - began)); if (left > 0) await Task.Delay(left, over.Token); // 25 a second are plenty
                }
                if (!over.IsCancellationRequested) await No(line, "off");
            }
            finally { over.Cancel(); Watched?.Invoke(who.Name, false); try { await hearing; } catch (Exception ex) when (ex is IOException || ex is OperationCanceledException || ex is ObjectDisposedException || ex is InvalidDataException || ex is JsonException || ex is InvalidOperationException) { } }
        }

        // ---- the phone's screen here

        async Task Mirror(Line line, Paired who)
        {
            if (!hands.Shares) { await No(line, "off"); return; }
            line.Patience = TimeSpan.FromSeconds(30); using var mirror = hands.Mirror(who.Name);
            while (await line.Read(stop.Token) is var (m, _))
            {
                if (m == null || Line.Text(m, "t") != "frame") throw new InvalidDataException("a picture was expected"); long size = Line.Number(m, "bytes"); if (size is < 0 or > 8 << 20) throw new InvalidDataException("too large");
                var all = new byte[size]; int got = 0; while (got < size) { var r = await line.Read(stop.Token); if (r?.data == null || got + r.Value.data.Length > size) throw new InvalidDataException("cut off"); r.Value.data.CopyTo(all, got); got += r.Value.data.Length; }
                if (!await Task.Run(() => mirror.Draw(all))) { await No(line, "closed"); return; } await line.Say(new JsonObject { ["t"] = "next" }, stop.Token);
            }
        }

        // ---- files from the phone

        async Task Take(Line line, Paired who)
        {
            line.Patience = TimeSpan.FromSeconds(60);
            while (await line.Read(stop.Token) is var (m, _))
            {
                if (m == null || Line.Text(m, "t") != "file") throw new InvalidDataException("a file was expected");
                string folder = inbox(), file = null; long size = Line.Number(m, "size", -1); string part = Path.Combine(folder, "PillDock-" + Guid.NewGuid().ToString("N")[..8] + ".part");
                try
                {
                    Directory.CreateDirectory(folder); if (size > 0 && Free(folder) < size + (64 << 20)) { await No(line, "full"); continue; }
                    long got = 0; await using (var f = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 17))
                    {
                        await line.Say(new JsonObject { ["t"] = "go" }, stop.Token);
                        while (true)
                        {
                            var r = await line.Read(stop.Token) ?? throw new EndOfStreamException(); if (r.data != null) { await f.WriteAsync(r.data, stop.Token); got += r.data.Length; continue; }
                            if (Line.Text(r.message, "t") != "end") throw new InvalidDataException("cut off"); break;
                        }
                    }
                    if (size >= 0 && got != size) { await No(line, "incomplete"); continue; }
                    file = Settle(part, folder, Clean(Line.Text(m, "name"))); await line.Say(new JsonObject { ["t"] = "saved", ["name"] = Path.GetFileName(file) }, stop.Token); Received?.Invoke(who.Name, file);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException && file == null && File.Exists(part) && ex is not EndOfStreamException) { Trouble?.Invoke(ex); await No(line, "disk"); return; }
                finally { try { if (File.Exists(part)) File.Delete(part); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Trouble?.Invoke(ex); } }
            }
        }

        static long Free(string folder) { try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))).AvailableFreeSpace; } catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException) { return long.MaxValue; } } // a folder on the network doesn't say

        // A name from elsewhere must never lead out of the folder, nor mean something special to Windows.
        internal static string Clean(string name)
        {
            name = (name ?? "").Replace('\\', '/'); name = name[(name.LastIndexOf('/') + 1)..];
            name = new string(name.Select(c => c < 32 || c == 127 || "<>:\"|?*".Contains(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format ? '_' : c).ToArray()).Trim().TrimEnd('.', ' ');
            if (name.Length > 150) { string end = Path.GetExtension(name); if (end.Length > 20) end = ""; name = name[..(150 - end.Length)].TrimEnd('.', ' ') + end; }
            string bare = name.Split('.')[0].TrimEnd().ToUpperInvariant(); bool special = bare is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" || bare.Length == 4 && (bare.StartsWith("COM") || bare.StartsWith("LPT")) && !char.IsLetter(bare[3]);
            return name.Length == 0 ? "File from phone" : special || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) ? "_" + name : name;
        }
        // Gives the finished file its name. What is already there stays, and the new one gets a number.
        static string Settle(string part, string folder, string name)
        {
            string stem = Path.GetFileNameWithoutExtension(name), end = Path.GetExtension(name);
            for (int i = 1; ; i++) { string to = Path.Combine(folder, i == 1 ? name : $"{stem} ({i}){end}"); if (File.Exists(to) || Directory.Exists(to)) continue; try { File.Move(part, to); return to; } catch (IOException) when (File.Exists(to) && i < 10000) { } }
        }

        // ---- files to the phone

        // A phone whose app isn't open gets it the next time it connects.
        public void Send(string phone, IEnumerable<string> files)
        {
            foreach (var f in files.Where(File.Exists)) { var o = new Offer { Id = Guid.NewGuid().ToString("N"), Phone = phone, Path = f, Name = Path.GetFileName(f), Size = new FileInfo(f).Length }; lock (gate) offers.Add(o); foreach (var l in Listening(phone)) _ = Quietly(Tell(l, o)); }
        }
        public int Waiting(string phone) { lock (gate) return offers.Count(o => o.Phone == phone); }
        static Task Tell(Line line, Offer o) => line.Say(new JsonObject { ["t"] = "offer", ["id"] = o.Id, ["name"] = o.Name, ["size"] = o.Size });

        async Task Give(Line line, Paired who)
        {
            line.Patience = TimeSpan.FromSeconds(60);
            while (await line.Read(stop.Token) is var (m, _))
            {
                string id = m == null ? null : Line.Text(m, "id"); Offer o; lock (gate) o = offers.FirstOrDefault(x => x.Id == id && x.Phone == who.Id); if (o == null) { await No(line, "gone"); continue; } FileStream f;
                try { f = new FileStream(o.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 17); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Drop(); Trouble?.Invoke(ex); await No(line, "gone"); continue; }
                await using (f)
                {
                    await line.Say(new JsonObject { ["t"] = "file", ["name"] = o.Name, ["size"] = f.Length }, stop.Token); var b = new byte[Line.Piece]; int n;
                    while ((n = await f.ReadAsync(b, stop.Token)) > 0) await line.Send(b.AsMemory(0, n), stop.Token);
                }
                await line.Say(new JsonObject { ["t"] = "end" }, stop.Token); if (Line.Text(await line.Message(stop.Token), "t") == "saved") { Drop(); Delivered?.Invoke(who.Name, o.Name); }
                void Drop() { lock (gate) offers.Remove(o); }
            }
        }
    }
}
