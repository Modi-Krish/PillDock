using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows;

namespace PillDock.Phone
{
    // The phone's mouse and keyboard, as Windows sees them. The keys look like those of a real keyboard, so the Windows key opens our Start.
    sealed class Hands : IHands
    {
        readonly SystemInfo info; readonly Settings settings; public Hands(SystemInfo info, Settings settings) { this.info = info; this.settings = settings; wishes = new Wishes(settings, info); }
        public void Volume(int percent) => Application.Current?.Dispatcher.BeginInvoke(new Action(() => { info.SetVolume(percent); if (info.Muted && percent > 0) info.SetMuted(false); }));
        public JsonObject Now()
        {
            var o = new JsonObject { ["volume"] = info.Volume ?? -1, ["muted"] = info.Muted }; var t = info.Media.Current;
            if (t != null && !string.IsNullOrWhiteSpace(t.Title)) { o["song"] = Short(t.Title); o["by"] = Short(string.IsNullOrWhiteSpace(t.Artist) ? t.App : t.Artist); o["playing"] = t.Playing; } return o;
            static string Short(string s) => s == null ? "" : s.Length > 200 ? s[..200] : s;
        }

        [StructLayout(LayoutKind.Sequential)] struct INPUT { public int Type; public MOUSE Mouse; } // the longest of the three kinds
        [StructLayout(LayoutKind.Sequential)] struct MOUSE { public int X, Y; public int Data; public uint Flags, Time; public IntPtr Extra; }
        [DllImport("user32.dll")] static extern uint SendInput(uint count, INPUT[] inputs, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short VkKeyScan(char c);

        static void Mouse(uint flags, int x = 0, int y = 0, int data = 0) => SendInput(1, new[] { new INPUT { Mouse = new MOUSE { X = x, Y = y, Data = data, Flags = flags } } }, Marshal.SizeOf<INPUT>());
        public void Move(int x, int y) => Mouse(1, x, y);
        public int Screens => Display.All().Count; static List<Display> Lined() => Display.All().OrderByDescending(d => d.Primary).ThenBy(d => d.Bounds.Left).ToList();
        public void Point(int screen, double x, double y)
        {
            var all = Lined(); if (all.Count == 0) return; var b = all[Math.Clamp(screen, 0, all.Count - 1)].Bounds; int px = b.Left + (int)Math.Round(x * (b.Width - 1)), py = b.Top + (int)Math.Round(y * (b.Height - 1));
            int l = Native.GetSystemMetrics(76), t = Native.GetSystemMetrics(77), w = Native.GetSystemMetrics(78), h = Native.GetSystemMetrics(79); if (w < 2 || h < 2) return; // all screens together, which Windows counts in 65536 steps
            Mouse(0xC001, (int)Math.Ceiling((px - l) * 65536.0 / w), (int)Math.Ceiling((py - t) * 65536.0 / h));
        }
        public bool Shares => settings.PhoneScreen; public IEye Open() => new Eye(Lined); public IMirror Mirror(string phone) => new MirrorWindow(settings, phone);
        readonly Wishes wishes; public JsonArray Settings() => Application.Current?.Dispatcher.Invoke(wishes.Tell) ?? new JsonArray(); public bool Set(string id, JsonNode value) => Application.Current?.Dispatcher.Invoke(() => wishes.Do(id, value)) ?? false;
        public void Button(string which, bool down) => Mouse(which switch { "right" => down ? 8u : 0x10, "middle" => down ? 0x20u : 0x40, _ => down ? 2u : 4 });
        public void Wheel(int x, int y) { if (y != 0) Mouse(0x800, data: y); if (x != 0) Mouse(0x1000, data: x); }

        static readonly Dictionary<string, ushort> keys = new Dictionary<string, ushort>
        {
            ["enter"] = 0x0D, ["backspace"] = 8, ["tab"] = 9, ["esc"] = 0x1B, ["space"] = 0x20, ["pageup"] = 0x21, ["pagedown"] = 0x22, ["end"] = 0x23, ["home"] = 0x24, ["left"] = 0x25, ["up"] = 0x26, ["right"] = 0x27, ["down"] = 0x28, ["delete"] = 0x2E,
            ["ctrl"] = 0xA2, ["shift"] = 0xA0, ["alt"] = 0xA4, ["win"] = 0x5B,
        };
        static ushort Code(string name, out bool shift)
        {
            shift = false; if (keys.TryGetValue(name, out var k)) return k; if (name.Length > 1 && name[0] == 'f' && int.TryParse(name.AsSpan(1), out int f) && f is >= 1 and <= 12) return (ushort)(0x6F + f);
            if (name.Length != 1) return 0; short v = VkKeyScan(name[0]); if (v == -1 || (v >> 8 & 6) != 0) return 0; shift = (v >> 8 & 1) != 0; return (ushort)(v & 0xFF);
        }
        // The arrows and their neighbours share their codes with the number pad, unless they are marked as the others.
        static uint Kind(ushort k) => k is >= 0x21 and <= 0x28 or 0x2E or 0x5B ? 1u : 0;
        public void Key(string name, IReadOnlyCollection<string> with)
        {
            ushort k = Code(name, out bool shift); if (k == 0) return; var held = new[] { "ctrl", "alt", "shift", "win" }.Where(w => w != name && (with.Contains(w) || w == "shift" && shift)).Select(w => keys[w]).ToList();
            Native.ByHand(held.Select(h => (h, Kind(h))).Append((k, Kind(k))).Append((k, Kind(k) | 2)).Concat(Enumerable.Reverse(held).Select(h => (h, Kind(h) | 2))).ToArray());
        }
        public void Type(string text)
        {
            var lines = text.Replace("\r\n", "\n").Split('\n'); for (int i = 0; i < lines.Length; i++) { if (i > 0) Key("enter", Array.Empty<string>()); if (lines[i].Length > 0) Native.Type(lines[i]); }
        }

        public bool Do(string what)
        {
            switch (what)
            {
                case "lock": Account.Lock(); return true;
                case "sleep": Account.Sleep(); return true;
                case "restart": Account.Restart(); return true; case "shutdown": Account.TurnOff(); return true;
                case "playpause": return Press(0xB3); case "next": return Press(0xB0); case "previous": return Press(0xB1);
                case "mute": return Press(0xAD); case "softer": return Press(0xAE); case "louder": return Press(0xAF);
                default: return false;
            }
            static bool Press(ushort k) { Native.ByHand((k, 1), (k, 3)); return true; }
        }

        // The clipboard belongs to the thread with the windows.
        public bool Copy(string text) => Application.Current?.Dispatcher.Invoke(() => { try { Clipboard.SetDataObject(new DataObject(DataFormats.UnicodeText, text), true); return true; } catch (COMException) { return false; } }) ?? false; // some other program is at it
        // Only ever a page on the web: anything else could start a program.
        public bool Open(string link)
        {
            if (!Uri.TryCreate(link.Trim(), UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return false;
            try { Native.MayComeForward(); Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true })?.Dispose(); return true; } catch (System.ComponentModel.Win32Exception ex) { Log.Error("phone link", ex); return false; }
        }
    }
}
