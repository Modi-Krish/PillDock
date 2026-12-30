using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using PillDock.Glass;

namespace PillDock.Overlays
{
    // While a program with administrator rights is in front, such as the Task Manager, Windows doesn't tell ordinary programs about the mouse any more, unless
    // it is over one of their windows. Then, and only then, an unseen window lies where a pill waits for the pointer, or right behind the pill.
    sealed class Feeler : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct TRACK { public int Size, Flags; public IntPtr Window; public int Hover; }
        [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref TRACK t);
        const uint MOVE = 0x200, LEAVE = 0x2A3; readonly OverlayWindow window = new OverlayWindow("PillDock feeler"); readonly Action<POINT> felt; RECT at;

        public Feeler(Action<POINT> felt)
        {
            this.felt = felt; window.ClickThrough = false; window.Message = (m, w, l) => { if (!Mouse(window.Handle, m)) return false; Tell(); return true; }; gone.Tick += (s, e) => Tell();
        }
        // Once the pointer has left all of our windows nobody tells where it is, so a pill that should hide then has to ask.
        readonly DispatcherTimer gone = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) }; public bool Asking { set => gone.IsEnabled = value; }
        // Whether a message is about the pointer moving over a window or leaving it. Being told about the latter has to be asked for each time.
        public static bool Mouse(IntPtr window, uint message)
        {
            if (message == MOVE) { var t = new TRACK { Size = Marshal.SizeOf<TRACK>(), Flags = 2, Window = window }; TrackMouseEvent(ref t); return true; } return message == LEAVE;
        }
        bool said; void Tell() { if (Log.Tracing && !said) { said = true; Log.Trace("the feeler feels the pointer"); } if (Native.GetCursorPos(out var p)) felt(p); }

        // Right behind the pill while that is there, and else in front of everything: Windows and other programs move their own windows to the top now and then,
        // so "anew" does it again.
        public void Place(IntPtr pill, RECT r, bool anew)
        {
            if (window.Visible && r.Equals(at) && !anew) return; if (!r.Equals(at)) Log.Trace($"feeler at {r.Left},{r.Top} {r.Width}x{r.Height}"); at = r;
            if (r.Width <= 0) window.Hide(); else if (pill != IntPtr.Zero) window.Behind(pill, r.Left, r.Top, r.Width, r.Height); else { window.SetBounds(r.Left, r.Top, r.Width, r.Height); window.Show(); }
        }
        public void Rest() { gone.Stop(); window.Hide(); } // kept for the next time
        public void Dispose() { gone.Stop(); window.Dispose(); }
    }
}
