using System;
using System.Diagnostics;
using System.Windows.Threading;

namespace PillDock
{
    // Decides when one pill shows and hides. Each pill has its own, so they never affect each other.
    // Showing needs the pointer to be pushed against the edge of the screen, or a short rest in a thin strip there; hiding needs it to leave a much
    // larger area for the whole delay. That gap between the two is what rules out flicker.
    sealed class AutoHide
    {
        readonly DispatcherTimer dwell = new DispatcherTimer(DispatcherPriority.Normal), leave = new DispatcherTimer(DispatcherPriority.Normal);
        readonly Func<RECT> trigger, keep;
        readonly Func<bool> blocked;
        POINT pointer; bool enabled = true, held, away; double rest, hard, pressed; long since, last;

        public bool Shown { get; private set; } public bool Automatic => enabled;
        public event Action<bool> Changed;

        public AutoHide(Func<RECT> trigger, Func<RECT> keep, Func<bool> blocked)
        {
            this.trigger = trigger; this.keep = keep; this.blocked = blocked;
            dwell.Tick += (s, e) => { dwell.Stop(); if (trigger().Contains(pointer) && !away && !ButtonDown() && !blocked()) Set(true); };
            leave.Tick += (s, e) => { leave.Stop(); if (!held && enabled && !keep().Contains(pointer)) Set(false); };
        }

        // "push" is how far the mouse has to go on against the edge to show it without any wait; 0 means only waiting counts.
        public void Configure(bool autoHide, double revealMs, double hideMs, double push = 0)
        {
            enabled = autoHide; rest = revealMs; hard = push;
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

        // "push" is how far the mouse was moved on towards the edge while the edge held the pointer.
        public void PointerMoved(POINT p, int push = 0)
        {
            pointer = p;
            if (!enabled || held) return;
            if (!Shown)
            {
                // Pressing a button means the user is aiming at something else, such as a close button.
                bool near = trigger().Contains(p); if (!near) away = false;
                if (!near || away || ButtonDown()) { dwell.Stop(); since = 0; pressed = 0; return; }
                long now = Stopwatch.GetTimestamp(); if (since == 0) since = now;
                if (last == 0 || Ms(now - last) > 200) pressed = 0; if (push > 0) { pressed += push; last = now; } // little by little doesn't add up
                if (rest <= 0 || hard > 0 && pressed >= hard || Ms(now - since) >= rest) { dwell.Stop(); if (!blocked()) Set(true); }
                else if (!dwell.IsEnabled) dwell.Start();
            }
            else if (keep().Contains(p)) leave.Stop();
            else if (!leave.IsEnabled) leave.Start();
        }
        static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        // Gets out of the way at once, and stays away until the pointer has left the trigger strip.
        public void Dismiss() { if (enabled && !held) { leave.Stop(); away = true; Set(false); } }

        public void Stop() { dwell.Stop(); leave.Stop(); }
        void Set(bool shown) { if (Shown == shown) return; if (shown && since != 0) Log.Trace($"shown {Ms(Stopwatch.GetTimestamp() - since):0.0} ms after the pointer came to the edge, pushed {pressed:0}"); Shown = shown; since = 0; pressed = 0; Changed?.Invoke(shown); }
        static bool ButtonDown() => Native.GetAsyncKeyState(1) < 0 || Native.GetAsyncKeyState(2) < 0;
    }
}
