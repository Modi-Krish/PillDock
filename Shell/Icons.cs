using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PillDock
{
    // Loads high-resolution app icons on a background thread and evens out their sizes.
    static class Icons
    {
        [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bitmap); }
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr ctx, ref Guid handler, ref Guid iid, out IntPtr p); void GetParent(out IShellItem p);
            [PreserveSig] int GetDisplayName(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int Type, Width, Height, Stride; public ushort Planes, Bits; public IntPtr Data; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFO { public int Size, Width, Height; public ushort Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important, Colors; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object item);
        [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int size, out BITMAP b);
        [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFO info, uint usage);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);

        static readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        static readonly BlockingCollection<Action> work = new BlockingCollection<Action>();
        static Thread loader;

        // Calls back on this thread: at once if the icon is known, otherwise when it is loaded (null if there is none).
        public static void Get(string source, Action<BitmapSource> done, int side = 192)
        {
            string key = side + source; if (cache.TryGetValue(key, out var hit)) { done(hit); return; }
            Load(source, side, () => true, (icon, _) => { cache[key] = icon; done(icon); });
        }

        // Always loads, keeps nothing, and finds out something else on the same background thread.
        public static void Load<T>(string source, int side, Func<T> also, Action<BitmapSource, T> done)
        {
            if (loader == null)
            {
                loader = new Thread(() => { foreach (var job in work.GetConsumingEnumerable()) job(); }) { IsBackground = true, Name = "Icons" };
                loader.SetApartmentState(ApartmentState.STA); loader.Start();
            }
            var ui = Dispatcher.CurrentDispatcher;
            work.Add(() =>
            {
                BitmapSource icon = null; T more = default;
                try { more = also(); icon = Load(source, side); } catch (Exception ex) { Log.Error("icon " + source, ex); }
                ui.BeginInvoke(new Action(() => done(icon, more)));
            });
        }

        // A look into a file (a photo, the first page, a frame of a film), or null if there is none. Waits for the disk.
        public static BitmapSource Look(string path, int side)
        {
            var iid = typeof(IShellItemImageFactory).GUID; if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var item) != 0) return null;
            const int THUMBNAILONLY = 8, BIGGER = 1; int hr = ((IShellItemImageFactory)item).GetImage(new SIZE { W = side, H = side }, THUMBNAILONLY | BIGGER, out var bmp); Marshal.ReleaseComObject(item); if (hr != 0) return null;
            try
            {
                GetObject(bmp, Marshal.SizeOf<BITMAP>(), out var b); if (b.Width == 0) return null; var pixels = new byte[b.Width * b.Height * 4]; var info = new BITMAPINFO { Size = 40, Width = b.Width, Height = -b.Height, Planes = 1, Bits = 32 };
                var dc = GetDC(IntPtr.Zero); GetDIBits(dc, bmp, 0, (uint)b.Height, pixels, ref info, 0); ReleaseDC(IntPtr.Zero, dc); bool clear = true; for (int i = 3; i < pixels.Length && clear; i += 4) clear = pixels[i] == 0; if (clear) for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255; // no alpha at all means solid
                var s = BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Pbgra32, null, pixels, b.Width * 4); double k = Math.Min(1, (double)side / Math.Max(b.Width, b.Height)); if (k < .9) { s = new CachedBitmap(new TransformedBitmap(s, new ScaleTransform(k, k)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); } s.Freeze(); return s;
            }
            finally { DeleteObject(bmp); }
        }

        static BitmapSource Load(string source, int side)
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(source, IntPtr.Zero, ref iid, out var item) != 0) return null;
            const int ICONONLY = 4, BIGGER = 1;
            int hr = ((IShellItemImageFactory)item).GetImage(new SIZE { W = 256, H = 256 }, ICONONLY | BIGGER, out var bmp);
            Marshal.ReleaseComObject(item);
            if (hr != 0) return null;
            try
            {
                GetObject(bmp, Marshal.SizeOf<BITMAP>(), out var b);
                var pixels = new byte[b.Width * b.Height * 4];
                var info = new BITMAPINFO { Size = 40, Width = b.Width, Height = -b.Height, Planes = 1, Bits = 32 };
                var dc = GetDC(IntPtr.Zero); GetDIBits(dc, bmp, 0, (uint)b.Height, pixels, ref info, 0); ReleaseDC(IntPtr.Zero, dc);
                return Trim(pixels, b.Width, b.Height, side);
            }
            finally { DeleteObject(bmp); }
        }

        // Icons come with different amounts of empty border. Cropping to a square around the artwork makes them match.
        static BitmapSource Trim(byte[] px, int w, int h, int Out)
        {
            int l = w, t = h, r = -1, b = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (px[(y * w + x) * 4 + 3] > 24) { if (x < l) l = x; if (x > r) r = x; if (y < t) t = y; if (y > b) b = y; }
            // Premultiplied colours are never larger than their alpha. Icons that break this use plain alpha.
            bool plain = false; for (int i = 0; i < px.Length && !plain; i += 4) plain = Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) > px[i + 3] + 2;
            var full = BitmapSource.Create(w, h, 96, 96, plain ? PixelFormats.Bgra32 : PixelFormats.Pbgra32, null, px, w * 4);
            if (r < 0) return null;
            double side = Math.Max(r - l, b - t) + 1, cx = (l + r + 1) / 2.0, cy = (t + b + 1) / 2.0;
            var v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
            double k = Out / side;
            using (var dc = v.RenderOpen()) dc.DrawImage(full, new Rect((side / 2 - cx) * k, (side / 2 - cy) * k, w * k, h * k));
            var target = new RenderTargetBitmap(Out, Out, 96, 96, PixelFormats.Pbgra32); target.Render(v); var done = new byte[Out * Out * 4]; target.CopyPixels(done, Out * 4, 0);
            var plainIcon = BitmapSource.Create(Out, Out, 96, 96, PixelFormats.Pbgra32, null, done, Out * 4); plainIcon.Freeze(); return plainIcon;
        }

        public static string DisplayName(string source)
        {
            var iid = typeof(IShellItem).GUID;
            if (SHCreateItemFromParsingName(source, IntPtr.Zero, ref iid, out var item) != 0) return null;
            int hr = ((IShellItem)item).GetDisplayName(0, out var name); Marshal.ReleaseComObject(item);
            return hr == 0 && !string.IsNullOrWhiteSpace(name) ? name : null;
        }
    }
}
