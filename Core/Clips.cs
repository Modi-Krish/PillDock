using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace PillDock
{
    // What was copied lately. Only while the user has switched it on, only in memory, and never what a program marks as private, such as a password
    // manager. It is gone when PillDock ends.
    sealed class Clips : IDisposable
    {
        [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr h); [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr h);
        public sealed class One { public string Text; public byte[] Picture; public BitmapSource Small; public string[] Files; public DateTime At; }
        public const int Most = 25; const int LongText = 200_000, LargePicture = 12 << 20; readonly IntPtr window; bool on;
        public List<One> All { get; } = new List<One>(); public event Action Changed;
        public Clips(IntPtr window) { this.window = window; }

        public bool On { get => on; set { if (on == value) return; on = value; if (on) AddClipboardFormatListener(window); else { RemoveClipboardFormatListener(window); All.Clear(); } Changed?.Invoke(); } }

        // Another program may still have the clipboard open; then it is tried again a moment later.
        public async void Heard()
        {
            if (!on) return;
            for (int i = 0; i < 6; i++) try { if (Read(Clipboard.GetDataObject()) is One o) Add(o); return; } catch (Exception ex) when (ex is COMException || ex is OutOfMemoryException || ex is NotSupportedException) { await System.Threading.Tasks.Task.Delay(60); }
        }
        internal static bool Private(IDataObject d)
        {
            if (d.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") || d.GetDataPresent("Clipboard Viewer Ignore")) return true; return d.GetDataPresent("CanIncludeInClipboardHistory") && d.GetData("CanIncludeInClipboardHistory") is MemoryStream m && m.Length >= 4 && m.ReadByte() == 0;
        }
        internal static One Read(IDataObject d)
        {
            if (d == null || Private(d)) return null; if (d.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) return new One { Files = files, At = DateTime.Now };
            if (d.GetDataPresent(DataFormats.UnicodeText) && d.GetData(DataFormats.UnicodeText) is string { Length: > 0 and <= LongText } text) return string.IsNullOrWhiteSpace(text) ? null : new One { Text = text, At = DateTime.Now };
            if (d.GetDataPresent(DataFormats.Bitmap) && d.GetData(DataFormats.Bitmap, true) is BitmapSource pic) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(pic)); using var s = new MemoryStream(); e.Save(s); if (s.Length > LargePicture) return null; double k = Math.Min(1, 260.0 / Math.Max(pic.PixelWidth, pic.PixelHeight)); var small = new CachedBitmap(new TransformedBitmap(pic, new System.Windows.Media.ScaleTransform(k, k)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); small.Freeze(); return new One { Picture = s.ToArray(), Small = small, At = DateTime.Now }; }
            return null;
        }
        internal void Add(One o)
        {
            // The same thing again only moves to the top.
            All.RemoveAll(x => o.Text != null && x.Text == o.Text || o.Files != null && x.Files != null && x.Files.SequenceEqual(o.Files) || o.Picture != null && x.Picture != null && x.Picture.AsSpan().SequenceEqual(o.Picture)); All.Insert(0, o); while (All.Count > Most || All.Sum(x => (long)(x.Picture?.Length ?? 0)) > 60L << 20 && All.Count > 1) All.RemoveAt(All.Count - 1); Changed?.Invoke();
        }
        public void Remove(One o) { All.Remove(o); Changed?.Invoke(); } public void Clear() { All.Clear(); Changed?.Invoke(); }

        // Puts it back on the clipboard, ready to be pasted.
        public bool Put(One o)
        {
            try
            {
                if (o.Text != null) Clipboard.SetDataObject(new DataObject(DataFormats.UnicodeText, o.Text), true); else if (o.Files != null) { var f = new System.Collections.Specialized.StringCollection(); f.AddRange(o.Files); var d = new DataObject(); d.SetFileDropList(f); Clipboard.SetDataObject(d, true); }
                else { using var s = new MemoryStream(o.Picture); var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = s; b.EndInit(); Clipboard.SetDataObject(new DataObject(DataFormats.Bitmap, b), true); } All.Remove(o); All.Insert(0, o); return true;
            }
            catch (COMException ex) { Log.Error("clipboard", ex); return false; }
        }
        public void Dispose() => On = false;
    }
}
