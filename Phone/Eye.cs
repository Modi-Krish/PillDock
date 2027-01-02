using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PillDock.Phone
{
    // Takes pictures of a screen, smaller if the phone can't show all of it, and finds out what has changed since the last one.
    sealed unsafe class Eye : IEye
    {
        [StructLayout(LayoutKind.Sequential)] struct HEADER { public int Size, Width, Height; public ushort Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important; public int Mask; }
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h); [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc); [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc); [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref HEADER h, uint use, out IntPtr bits, IntPtr section, uint at); [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode); [DllImport("gdi32.dll")] static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr old);
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, int fw, int fh, uint how); [DllImport("gdi32.dll")] static extern bool GdiFlush();

        readonly Func<List<Display>> screens; IntPtr dc, picture, old, bits; int w, h; byte[] last;
        public Eye(Func<List<Display>> screens) { this.screens = screens; }

        // Null when Windows shows nothing just now, as on the lock screen or while it asks for an administrator.
        public Shot Look(int screen, int wide, bool all)
        {
            var list = screens(); if (list.Count == 0) return null; var b = list[Math.Clamp(screen, 0, list.Count - 1)].Bounds; double k = Math.Min(1, (double)wide / b.Width); int nw = Math.Max(2, (int)(b.Width * k) & ~1), nh = Math.Max(2, (int)(b.Height * k) & ~1); var from = GetDC(IntPtr.Zero); if (from == IntPtr.Zero) return null;
            try
            {
                if (nw != w || nh != h) { Free(); var i = new HEADER { Size = 40, Width = nw, Height = -nh, Planes = 1, Bits = 32 }; dc = CreateCompatibleDC(from); picture = CreateDIBSection(from, ref i, 0, out bits, IntPtr.Zero, 0); if (dc == IntPtr.Zero || picture == IntPtr.Zero) { Free(); return null; } old = SelectObject(dc, picture); w = nw; h = nh; last = new byte[w * h * 4]; all = true; }
                SetStretchBltMode(dc, 4); SetBrushOrgEx(dc, 0, 0, IntPtr.Zero); if (!StretchBlt(dc, 0, 0, w, h, from, b.Left, b.Top, b.Width, b.Height, 0xCC0020)) return null; GdiFlush();
            }
            finally { ReleaseDC(IntPtr.Zero, from); }
            Native.GetCursorPos(out var p); var s = new Shot { Wide = w, High = h, PointerX = b.Contains(p) ? (int)((p.X - b.Left) * k) : -1, PointerY = b.Contains(p) ? (int)((p.Y - b.Top) * k) : -1 };

            int row = w * 4, top = 0, bottom = h - 1, left = 0, right = w - 1; var now = new ReadOnlySpan<byte>((void*)bits, row * h); var was = last.AsSpan();
            if (!all)
            {
                while (top < h && now.Slice(top * row, row).SequenceEqual(was.Slice(top * row, row))) top++; if (top == h) return s; while (bottom > top && now.Slice(bottom * row, row).SequenceEqual(was.Slice(bottom * row, row))) bottom--;
                left = w; right = 0; for (int y = top; y <= bottom; y++) { var a = MemoryMarshal.Cast<byte, int>(now.Slice(y * row, row)); var o = MemoryMarshal.Cast<byte, int>((ReadOnlySpan<byte>)was.Slice(y * row, row)); int first = a.CommonPrefixLength(o); if (first == w) continue; left = Math.Min(left, first); int end = w - 1; while (end > right && a[end] == o[end]) end--; right = Math.Max(right, end); }
                // JPEG works in squares of 16, and looks best where those meet.
                left &= ~15; top &= ~15; right = Math.Min(w - 1, right | 15); bottom = Math.Min(h - 1, bottom | 15);
            }
            now.CopyTo(was); s.X = left; s.Y = top; s.W = right - left + 1; s.H = bottom - top + 1;
            var source = BitmapSource.Create(s.W, s.H, 96, 96, PixelFormats.Bgr32, null, bits + top * row + left * 4, (s.H - 1) * row + s.W * 4, row); var e = new JpegBitmapEncoder { QualityLevel = (long)s.W * s.H > 400_000 ? 62 : 78 }; e.Frames.Add(BitmapFrame.Create(source)); var m = new MemoryStream(); e.Save(m); s.Jpeg = m.ToArray(); return s;
        }
        void Free() { if (old != IntPtr.Zero) SelectObject(dc, old); if (picture != IntPtr.Zero) DeleteObject(picture); if (dc != IntPtr.Zero) DeleteDC(dc); old = picture = dc = bits = IntPtr.Zero; w = h = 0; }
        public void Dispose() => Free();
    }
}
