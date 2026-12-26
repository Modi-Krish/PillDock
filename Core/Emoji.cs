using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PillDock
{
    // All emoji Windows can show in one character, with their names. Both the names and the coloured pictures come from Windows, so there is nothing to
    // download and new ones appear with Windows' own updates.
    static unsafe class Emoji
    {
        [DllImport("icu.dll", CallingConvention = CallingConvention.Cdecl)] static extern int u_charName(int c, int kind, byte[] name, int size, out int error);
        [DllImport("icu.dll", CallingConvention = CallingConvention.Cdecl)] static extern byte u_hasBinaryProperty(int c, int what);
        [DllImport("d2d1.dll")] static extern int D2D1CreateFactory(int kind, in Guid iid, IntPtr options, out IntPtr factory);
        [DllImport("dwrite.dll")] static extern int DWriteCreateFactory(int kind, in Guid iid, out IntPtr factory);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc); [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref HEADER h, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [StructLayout(LayoutKind.Sequential)] struct HEADER { public int Size, W, H; public short Planes, Bits; public int Compression, Image, X, Y, Used, Important, Colour; }
        [StructLayout(LayoutKind.Sequential)] struct TARGET { public int Kind, Format, Alpha; public float DpiX, DpiY; public int Usage, Level; }
        [StructLayout(LayoutKind.Sequential)] struct RECTF { public float L, T, R, B; } [StructLayout(LayoutKind.Sequential)] struct COLOUR { public float R, G, B, A; }

        public sealed class One : System.ComponentModel.INotifyPropertyChanged
        {
            public string Text { get; init; } public string Name { get; init; } public int Group { get; init; } ImageSource picture; bool asked;
            public ImageSource Picture { get { if (!asked) { asked = true; Draw(Text, p => { picture = p; PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Picture))); }); } return picture; } }
            public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged; public override string ToString() => Name;
        }
        public static readonly string[] Groups = { "Faces and people", "Nature", "Food", "Activities", "Travel", "Things", "Signs" }; static List<One> all;

        static int GroupOf(int c, string n)
        {
            bool Has(params string[] w) => w.Any(x => n.Contains(x)); bool In(int a, int b) => c >= a && c <= b;
            if (In(0x1F600, 0x1F64F) || In(0x1F910, 0x1F93A) || In(0x1F970, 0x1F97A) || In(0x1F9D0, 0x1F9DF) || In(0x1FAE0, 0x1FAEF) || In(0x1FAF0, 0x1FAF8) || In(0x1F440, 0x1F488) || In(0x1F48B, 0x1F48F) || In(0x1F491, 0x1F4AB) || In(0x1F9B4, 0x1F9BF) || In(0x1F466, 0x1F487) || In(0x270A, 0x270D) || c is 0x263A or 0x2639 or 0x261D or 0x2764 or 0x1F90D or 0x1F90E or 0x1F595 or 0x1F590 or 0x1F574 or 0x1F575 or 0x1F5A4 or 0x1F5E3 or 0x1FAC2 or 0x1F4AF) return 0;
            if (In(0x1F400, 0x1F43F) || In(0x1F980, 0x1F9AE) || In(0x1F330, 0x1F344) || In(0x1F300, 0x1F32C) || In(0x1F9A0, 0x1F9AD) || In(0x1FAB0, 0x1FABF) || In(0x1F54A, 0x1F54A) || In(0x1F577, 0x1F578) || In(0x2600, 0x2604) || c is 0x1F490 or 0x2618 or 0x26C4 or 0x26C5 or 0x26C8 or 0x2744 or 0x2B50 or 0x1F525 or 0x1F4A7 or 0x1FAA8 or 0x1FAA9 or 0x26A1) return 1;
            if (In(0x1F32D, 0x1F32F) || In(0x1F345, 0x1F37F) || In(0x1F950, 0x1F96F) || In(0x1F9C0, 0x1F9CB) || In(0x1FAD0, 0x1FADF) || c == 0x2615) return 2;
            if (In(0x1F380, 0x1F3CF) || In(0x1F3D0, 0x1F3D3) || In(0x1F3F8, 0x1F3FA) || In(0x1F93B, 0x1F94F) || In(0x1F3AF, 0x1F3B4) || c is 0x26BD or 0x26BE or 0x26F3 or 0x26F8 or 0x26F7 or 0x26F9 or 0x1F9E9 or 0x1F9F8 or 0x1FA80 or 0x1FA81) return 3;
            if (In(0x1F680, 0x1F6A4) || In(0x1F3D4, 0x1F3F0) || In(0x1F6B2, 0x1F6B2) || In(0x1F6D5, 0x1F6FF) || In(0x1F5FA, 0x1F5FF) || c is 0x2693 or 0x26EA or 0x26F2 or 0x26F5 or 0x26FA or 0x26FD or 0x2708 or 0x26F0 or 0x26F1 or 0x26F4 || Has("MOON", "SUN ")) return 4;
            if (In(0x1F4A0, 0x1F53D) && !Has("ARROW", "BUTTON", "SYMBOL", "TRIANGLE", "TWISTED", "UNDERAGE", "BRIGHTNESS") || In(0x1F9E0, 0x1F9FF) || In(0x1FA70, 0x1FAAF) || In(0x1F54B, 0x1F5F3) || c is 0x231A or 0x231B or 0x2328 or 0x2709 or 0x270F or 0x2712 or 0x2702 or 0x260E or 0x23F0 or 0x23F1 or 0x23F2 or 0x23F3 or 0x1F488 or 0x1F489 or 0x1F48A or 0x1F48D or 0x1F48E) return 5; return 6;
        }

        // Read once, on a background thread, in some hundredths of a second.
        public static List<One> All()
        {
            if (all != null) return all; var list = new List<One>(); var name = new byte[120]; const int EMOJI = 57, SHOWN = 58, SKIN = 59;
            foreach (var (from, to) in new[] { (0x203C, 0x3299), (0x1F004, 0x1FAFF) })
                for (int c = from; c <= to; c++)
                {
                    if (u_hasBinaryProperty(c, EMOJI) == 0 || u_hasBinaryProperty(c, SKIN) != 0 || c is >= 0x1F1E6 and <= 0x1F1FF) continue; int n = u_charName(c, 0, name, name.Length, out int error); if (n <= 0 || error > 0) continue; var s = Encoding.ASCII.GetString(name, 0, n);
                    list.Add(new One { Text = char.ConvertFromUtf32(c) + (u_hasBinaryProperty(c, SHOWN) == 0 ? "\uFE0F" : ""), Name = char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant(), Group = GroupOf(c, s) });
                }
            return all = list.Select((e, i) => (e, i)).OrderBy(x => x.e.Group).ThenBy(x => x.e.Group == 0 && x.e.Text.Length == 2 && char.ConvertToUtf32(x.e.Text, 0) is >= 0x1F600 and <= 0x1F64F ? 0 : 1).ThenBy(x => x.i).Select(x => x.e).ToList();
        }

        // What people type, for what the official names call something else.
        static readonly Dictionary<string, string> also = new Dictionary<string, string> { ["lol"] = "joy", ["laugh"] = "joy", ["haha"] = "joy", ["love"] = "heart", ["yes"] = "thumbs up", ["like"] = "thumbs up", ["no"] = "thumbs down", ["cool"] = "sunglasses", ["party"] = "party", ["sad"] = "crying", ["cry"] = "crying", ["angry"] = "angry", ["thanks"] = "folded hands", ["please"] = "folded hands", ["pray"] = "folded hands", ["ok"] = "ok", ["fire"] = "fire", ["100"] = "hundred", ["poop"] = "poo", ["happy"] = "smiling", ["smile"] = "smiling", ["kiss"] = "kiss", ["hug"] = "hug", ["think"] = "thinking", ["wow"] = "open mouth", ["car"] = "automobile", ["phone"] = "phone", ["beer"] = "beer", ["coffee"] = "hot beverage", ["check"] = "check mark", ["done"] = "check mark" };
        public static List<One> Find(string text)
        {
            var words = text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries); if (words.Length == 0) return All();
            bool Fits(One e, string w) { var n = e.Name.ToLowerInvariant(); return n.Contains(w) || also.TryGetValue(w, out var other) && n.Contains(other); } return All().Where(e => words.All(w => Fits(e, w))).OrderBy(e => e.Name.StartsWith(words[0], StringComparison.OrdinalIgnoreCase) ? 0 : 1).ToList();
        }

        // ---- pictures: WPF only knows letters of one colour, so Direct2D draws them, without the graphics card

        const int Side = 60; static readonly BlockingCollection<(string text, Action<BitmapSource> done, Dispatcher ui)> todo = new BlockingCollection<(string, Action<BitmapSource>, Dispatcher)>(); static readonly ConcurrentDictionary<string, BitmapSource> drawn = new ConcurrentDictionary<string, BitmapSource>(); static Thread painter; static IntPtr target, brush, format, dc, bits;
        public static void Draw(string text, Action<BitmapSource> done)
        {
            if (drawn.TryGetValue(text, out var had)) { done(had); return; } if (painter == null) { painter = new Thread(() => { foreach (var (t, d, ui) in todo.GetConsumingEnumerable()) { BitmapSource p = null; try { p = Paint(t); } catch (Exception ex) { Log.Error("emoji", ex); } if (p != null) drawn[t] = p; ui.BeginInvoke(DispatcherPriority.Background, new Action(() => d(p))); } }) { IsBackground = true, Name = "Emoji" }; painter.Start(); } todo.Add((text, done, Dispatcher.CurrentDispatcher));
        }
        public static void Forget() { drawn.Clear(); all = null; }
        static IntPtr Slot(IntPtr com, int i) => (*(IntPtr**)com)[i]; static void Ok(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
        static BitmapSource Paint(string text)
        {
            if (target == IntPtr.Zero)
            {
                Ok(D2D1CreateFactory(0, new Guid("06152247-6f50-465a-9245-118bfd3b6007"), IntPtr.Zero, out var d2d)); Ok(DWriteCreateFactory(0, new Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48"), out var write)); var h = new HEADER { Size = 40, W = Side, H = -Side, Planes = 1, Bits = 32 }; dc = CreateCompatibleDC(IntPtr.Zero); SelectObject(dc, CreateDIBSection(dc, ref h, 0, out bits, IntPtr.Zero, 0));
                var p = new TARGET { Kind = 1, Format = 87, Alpha = 1, DpiX = 96, DpiY = 96 }; IntPtr t, b, f; Ok(((delegate* unmanaged<IntPtr, TARGET*, IntPtr*, int>)Slot(d2d, 16))(d2d, &p, &t)); var black = new COLOUR { A = 1 }; Ok(((delegate* unmanaged<IntPtr, COLOUR*, void*, IntPtr*, int>)Slot(t, 8))(t, &black, null, &b));
                fixed (char* family = "Segoe UI Emoji") fixed (char* locale = "en-us") Ok(((delegate* unmanaged<IntPtr, char*, void*, int, int, int, float, char*, IntPtr*, int>)Slot(write, 15))(write, family, null, 400, 0, 5, 42f, locale, &f)); ((delegate* unmanaged<IntPtr, int, int>)Slot(f, 3))(f, 2); ((delegate* unmanaged<IntPtr, int, int>)Slot(f, 4))(f, 2); brush = b; format = f; target = t;
            }
            var area = new RECT(0, 0, Side, Side); Ok(((delegate* unmanaged<IntPtr, IntPtr, RECT*, int>)Slot(target, 57))(target, dc, &area)); ((delegate* unmanaged<IntPtr, void>)Slot(target, 48))(target); var none = new COLOUR(); ((delegate* unmanaged<IntPtr, COLOUR*, void>)Slot(target, 47))(target, &none); var box = new RECTF { L = -20, T = -20, R = Side + 20, B = Side + 20 };
            fixed (char* s = text) ((delegate* unmanaged<IntPtr, char*, uint, IntPtr, RECTF*, IntPtr, int, int, void>)Slot(target, 27))(target, s, (uint)text.Length, format, &box, brush, 4, 0); Ok(((delegate* unmanaged<IntPtr, void*, void*, int>)Slot(target, 49))(target, null, null));
            var pixels = new byte[Side * Side * 4]; Marshal.Copy(bits, pixels, 0, pixels.Length); var pic = BitmapSource.Create(Side, Side, 96, 96, PixelFormats.Pbgra32, null, pixels, Side * 4); pic.Freeze(); return pic;
        }
    }
}
