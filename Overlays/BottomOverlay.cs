using System;
using System.Collections.Generic;
using System.Windows.Controls;

namespace PillDock.Overlays
{
    // What rises from the bottom of the screen, whichever taskbar is there: Start, Search, emoji and what was copied.
    abstract class BottomOverlay : PillOverlay
    {
        protected BottomOverlay(string title, Settings s, Display d, MenuHost menus) : base(title, s, d, menus) { }
        protected override int Edge => 1;
        protected abstract float PanelGap { get; } // between the taskbar and what rises from it

        public void OpenStart() => Launcher("start");

        // Start and Search rise from the dock, clear of magnified icons.
        protected void Launcher(string name)
        {
            float gap = PanelGap;
            double room = (PillOnScreen.Top - gap - Display.Bounds.Top) / Scale - 16;
            // The phone stands beside Start where the display is wide enough for both.
            var phone = name == "start" && Display.Bounds.Width / Scale > LauncherPanel.Wide + PhoneSide.Wide + 40 ? LinkedPhone.Read() : null;
            TogglePanel(name, () => new LauncherPanel(S, name == "search", Math.Min(680, room), () => Panel.Dark, () => Panel.Close(false), phone, w => Panel.Widen(w)), LauncherPanel.Wide + (phone != null && S.ShowPhone ? PhoneSide.Wide : 0), gap);
        }

        // Emoji and what was copied rise from the dock too. What is chosen goes to where the cursor was.
        public void OpenPick(string kind, Clips clips)
        {
            float gap = PanelGap; TogglePanel(kind, () => new PickPanel(kind, clips, S, async what => { var back = Panel.Before; Panel.Close(true); for (int i = 0; i < 40 && Native.GetForegroundWindow() != back; i++) await System.Threading.Tasks.Task.Delay(20); await System.Threading.Tasks.Task.Delay(90); if (what is string s) Native.Type(s); else if (what is Clips.One o && clips.Put(o)) { await System.Threading.Tasks.Task.Delay(30); Native.Paste(); } }), PickPanel.Wide, gap);
        }
    }

    // Stands where the Windows taskbar is while that one wears our glass. It shows nothing itself; it is only the place our Start rises from.
    sealed class StandOverlay : BottomOverlay
    {
        public StandOverlay(Settings s, Display d, MenuHost menus) : base("PillDock stand", s, d, menus) { Glass.Visual.IsVisible = false; Apply(); }
        float High => Px(S.DockHeight); float Icon => Px(Math.Min(S.IconSize, S.DockHeight - 14)); // the taskbar follows the same settings as our dock
        protected override float PanelGap => Math.Max(Px(12), S.Magnify ? Icon * 1.6f + (High - Icon) / 2 - High + Px(8) : 0);
        protected override void Layout() { var b = Display.Bounds; int w = (int)Px(20), h = (int)(High + Px(S.DockMargin)); Window.SetBounds((b.Left + b.Right - w) / 2, b.Bottom - h, w, h); Pill = new RECT(0, 0, w, (int)High); }
        protected override void ConfigureHide() => Hide.Configure(true, 1, 1);
        protected override RECT TriggerArea() => default;
        protected override RECT KeepArea() => default;
        protected override bool Hit(POINT p) => false;
        protected override void Repaint() { }
        protected override void Hover(POINT? at) { }
        protected override void Press(bool down) { }
        protected override void Click(int button) { }
        protected override ContextMenu Menu() => null;
        protected override POINT MenuSpot() => default;
        public override List<POINT> TestCenters() => new List<POINT>();
    }
}
