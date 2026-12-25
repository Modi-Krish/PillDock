using System;
using System.Windows.Threading;

namespace PillDock
{
    // Decides when one pill shows and hides. Each pill has its own, so they never affect each other.
    // Showing needs a short rest in a thin trigger strip; hiding needs the pointer to leave a much larger
    // area for the whole delay. That gap between the two is what rules out flicker.
    sealed class AutoHide
    {
        readonly DispatcherTimer dwell = new DispatcherTimer(DispatcherPriority.Input), leave = new DispatcherTimer(DispatcherPriority.Input);
        readonly Func<RECT> trigger, keep;
        readonly Func<bool> blocked;
        POINT pointer; bool enabled = true, held, away;

        public bool Shown { get; private set; } public bool Automatic => enabled;
        public event Action<bool> Changed;

        public AutoHide(Func<RECT> trigger, Func<RECT> keep, Func<bool> blocked)
        {
            this.trigger = trigger; this.keep = keep; this.blocked = blocked;
            dwell.Tick += (s, e) => { dwell.Stop(); if (trigger().Contains(pointer) && !ButtonDown() && !blocked()) Set(true); };
            leave.Tick += (s, e) => { leave.Stop(); if (!held && enabled && !keep().Contains(pointer)) Set(false); };
        }

        public void Configure(bool autoHide, double revealMs, double hideMs)
        {
            enabled = autoHide;
            dwell.Interval = TimeSpan.FromMilliseconds(Math.Max(1, revealMs)); leave.Interval = TimeSpan.FromMilliseconds(Math.Max(1, hideMs));
            Reconsider();
        }

        // Keeps the pill open while a menu or the settings window needs it.
        public void Hold(bool on) { if (held != on) { held = on; Reconsider(); } }

        // Checks again after something other than the pointer changed.
        public void Reconsider()
        {
            if (blocked()) { dwell.Stop(); leave.Stop(); Set(false); return; }
            if (!enabled || held) { leave.Stop(); Set(true); }
            else if (Shown && !keep().Contains(pointer)) leave.Start();
        }

        public void PointerMoved(POINT p)
        {
            pointer = p;
            if (!enabled || held) return;
            if (!Shown)
            {
                // Pressing a button means the user is aiming at something else, such as a close button.
                bool near = trigger().Contains(p); if (!near) away = false;
                if (!near || away || ButtonDown()) dwell.Stop();
                else if (!dwell.IsEnabled) dwell.Start();
            }
            else if (keep().Contains(p)) leave.Stop();
            else if (!leave.IsEnabled) leave.Start();
        }

        // Gets out of the way at once, and stays away until the pointer has left the trigger strip.
        public void Dismiss() { if (enabled && !held) { leave.Stop(); away = true; Set(false); } }

        public void Stop() { dwell.Stop(); leave.Stop(); }
        void Set(bool shown) { if (Shown != shown) { Shown = shown; Changed?.Invoke(shown); } }
        static bool ButtonDown() => Native.GetAsyncKeyState(1) < 0 || Native.GetAsyncKeyState(2) < 0;
    }
}
