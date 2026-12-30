using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PillDock.Glass;

namespace PillDock.Overlays
{
    // New notifications, dropping down from the top in glass. They never take the focus, wait while the pointer rests on them, and leave when Windows lets
    // go of the notification, which is after the time chosen in Windows' own settings.
    sealed class NoticePopup : IDisposable
    {
        public const double Wide = 376; const int Most = 3;
        sealed class Card { public string Key; public Toast Toast; public Notice Notice; public Border Face; public Grid Logo; public Panel Buttons; public bool Over, Left; public DispatcherTimer End; }

        readonly Settings settings; readonly SystemInfo info; readonly Func<Display, (RECT? pill, RECT? panel, bool notices)> above; GlassPanel glass; StackPanel stack; readonly List<Card> cards = new List<Card>(); Display display; bool gone;
        public bool IsOpen => glass?.IsOpen == true; public RECT Area => IsOpen ? glass.Area : default; public Display On => IsOpen ? display : null; public event Action Changed;
        // For the self-test.
        public int Count => cards.Count; public FrameworkElement Shown(int i) => cards[i].Face; public List<Button> Buttons(int i) => cards[i].Buttons?.Children.OfType<Button>().ToList() ?? new List<Button>(); public bool Pictured(int i) => cards[i].Logo.Children[0] is Image; public Button Cross(int i) => ((Grid)cards[i].Face.Child).Children.OfType<Button>().Last();

        public NoticePopup(Settings settings, SystemInfo info, Func<Display, (RECT?, RECT?, bool)> above) { this.settings = settings; this.info = info; this.above = above; }

        // False leaves it to Windows.
        public bool Show(Toast t)
        {
            if (gone) return false; var d = Display.All().FirstOrDefault(x => x.Primary); if (d == null || Native.FullScreenOn(d)) return false;
            info.CountNotices(); if (above(d).notices) return true; // the list of notifications is open and shows it already
            if (cards.Any(c => c.Key == t.Key)) return true; display = d; var card = new Card { Key = t.Key, Toast = t }; bool dark = IsOpen ? glass.Dark : Decide(d);
            if (glass == null) glass = new GlassPanel(true); if (!IsOpen) { stack = new StackPanel { Margin = new Thickness(10) }; cards.Clear(); glass.Dark = dark; }
            Draw(card); cards.Insert(0, card); stack.Children.Insert(0, card.Face); while (cards.Count > Most) Drop(cards[^1], false);
            Place(); Changed?.Invoke(); Picture(card); if (t.Key == null) Wait(card, 6000); return true;
        }

        bool Decide(Display d)
        {
            if (settings.Theme != GlassTheme.Adaptive) return settings.Theme == GlassTheme.Dark; var (x, y) = Spot(d); int w = (int)(Wide * d.Scale); int l = settings.StatusPlace == PillPlace.Right ? x - w : x - w / 2; return PillOverlay.Brightness(new RECT(l, y, l + w, y + (int)(90 * d.Scale))) < .5;
        }
        // Below the pill if that is there, beside an open panel, or else where the pill would be.
        (int x, int y) Spot(Display d)
        {
            var (pill, panel, _) = above(d); double k = d.Scale; var b = d.Bounds; bool right = settings.StatusPlace == PillPlace.Right; int w = (int)(Wide * k), gap = (int)(10 * k);
            int x = right ? b.Right - (int)(settings.StatusRight * k) : (b.Left + b.Right) / 2, y = pill is RECT p ? p.Bottom + gap : b.Top + (int)(settings.StatusTop * k);
            if (panel is RECT q) { if (right) x = q.Left - gap; else x = q.Right + gap + w <= b.Right ? q.Right + gap + w / 2 : q.Left - gap - w / 2; }
            return (x, y);
        }
        public void Place()
        {
            if (cards.Count == 0 || display == null) return; var (x, y) = Spot(display); var look = new GlassLook { Transparency = settings.Transparency * .72, Blur = Math.Max(settings.Blur, 40), Shadow = settings.Shadow, Border = settings.Border, Dark = glass.Dark };
            if (IsOpen) glass.MoveTo(x, y); else glass.Show("popup", stack, look, display, x, y, false, settings.StatusPlace != PillPlace.Right, Wide);
        }

        void Draw(Card c)
        {
            var t = c.Toast; var text = new StackPanel { Margin = new Thickness(12, 0, 24, 0), VerticalAlignment = VerticalAlignment.Center }; if (!string.IsNullOrEmpty(t.App)) text.Children.Add(Parts.Text(t.App, 11.5, false, "Quiet"));
            var title = Parts.Text(string.IsNullOrEmpty(t.Title) ? "New notification" : t.Title, 13.5, true); title.Margin = new Thickness(0, 1, 0, 0); text.Children.Add(title);
            if (!string.IsNullOrEmpty(t.Body)) { var body = Parts.Text(t.Body, 12.5); body.TextWrapping = TextWrapping.Wrap; body.MaxHeight = 70; body.Margin = new Thickness(0, 1, 0, 0); text.Children.Add(body); }
            var letter = Parts.Text((t.App ?? "?").Substring(0, 1).ToUpper(), 16, true); letter.HorizontalAlignment = HorizontalAlignment.Center; c.Logo = new Grid { Width = 38, Height = 38, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0) }; c.Logo.Children.Add(new Border { CornerRadius = new CornerRadius(11), Child = letter }.Colour(Border.BackgroundProperty, "Track"));
            var row = new DockPanel(); DockPanel.SetDock(c.Logo, Dock.Left); row.Children.Add(c.Logo); row.Children.Add(text);
            var open = Parts.Button("Row", row, $"{t.App}: {t.Title}", () => { Do(c, t.Open, true); }); open.Padding = new Thickness(10, 9, 10, 10); Shape.SetCorner(open, new CornerRadius(18));
            var all = new StackPanel(); all.Children.Add(open);
            // The code out of a message comes first: one click, and it is ready to be pasted.
            var presses = t.Buttons.ToList(); if (Codes.In(t.Title, t.Body) is string code) presses.Insert(0, ("Copy " + Codes.Nice(code), () => Codes.Copy(code)));
            if (presses.Count > 0)
            {
                var bar = new System.Windows.Controls.Primitives.UniformGrid { Rows = presses.Count > 3 ? 0 : 1, Columns = presses.Count > 3 ? 2 : 0, Margin = new Thickness(6, 2, 6, 6) }; c.Buttons = bar;
                foreach (var (name, press) in presses) { var b = Parts.Button("Text", Parts.Text(name, 12.5), name, () => Do(c, press, false)); b.Margin = new Thickness(3); b.Padding = new Thickness(10, 7, 10, 8); bar.Children.Add(b); }
                all.Children.Add(bar);
            }
            var x = Parts.Button("Round", "\uE711", "Close", () => { t.Away?.Invoke(); Drop(c, true); }); x.Width = x.Height = 24; x.FontSize = 10; x.HorizontalAlignment = HorizontalAlignment.Right; x.VerticalAlignment = VerticalAlignment.Top; x.Margin = new Thickness(0, 6, 5, 0);
            var both = new Grid(); both.Children.Add(all); both.Children.Add(x); c.Face = new Border { Child = both, Background = Brushes.Transparent };
            c.Face.MouseEnter += (s, e) => { c.Over = true; c.End?.Stop(); }; c.Face.MouseLeave += (s, e) => { c.Over = false; if (c.Left) Wait(c, 900); else if (c.Key == null) Wait(c, 2500); };
        }

        // The program's own picture comes from the list of notifications, if Windows lets us read that.
        async void Picture(Card c)
        {
            try
            {
                for (int i = 0; i < 2 && c.Notice == null; i++) { if (i > 0) await System.Threading.Tasks.Task.Delay(200); c.Notice = await info.FindNotice(c.Toast.Title, c.Toast.Body); }
                if (c.Notice?.Logo is ImageSource logo) { Put(c, logo); return; }
            }
            catch (Exception ex) { Log.Error("notification", ex); }
            // Ordinary desktop programs often have none there, but they do in Start.
            string app = c.Notice?.AppId ?? Catalog.Apps.FirstOrDefault(a => string.Equals(a.Name, c.Toast.App, StringComparison.OrdinalIgnoreCase))?.Id; if (app != null) Icons.Get(app.StartsWith("shell:") ? app : @"shell:AppsFolder\" + app, icon => { if (icon != null) Put(c, icon); });
        }
        void Put(Card c, ImageSource logo)
        {
            if (!cards.Contains(c)) return; c.Logo.Children.Clear(); var picture = new Image { Source = logo, Width = 36, Height = 36 }; RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality); c.Logo.Children.Add(picture); picture.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.2, 1, TimeSpan.FromMilliseconds(140)));
        }

        void Do(Card c, Action what, bool opening)
        {
            // Once Windows has let go of it, the program itself is all that can still be opened.
            if (!c.Left) what?.Invoke(); else if (opening) Parts.OpenSender(c.Notice?.AppId); Drop(c, true);
        }
        void Wait(Card c, int ms) { c.End?.Stop(); c.End = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; c.End.Tick += (s, e) => { c.End.Stop(); if (!c.Over) Drop(c, true); }; c.End.Start(); }

        // Windows is done with it: so are we, unless somebody is just reading it.
        public void Went(string key)
        {
            var c = cards.FirstOrDefault(x => x.Key == key); if (c == null) return; c.Left = true; if (c.Buttons != null) c.Buttons.IsEnabled = false; if (!c.Over) Drop(c, true);
        }

        void Drop(Card c, bool fade)
        {
            if (!cards.Remove(c)) return; c.End?.Stop(); c.Face.IsHitTestVisible = false; if (cards.Count == 0) { glass.Close(false); Changed?.Invoke(); return; }
            if (!fade) { stack.Children.Remove(c.Face); return; }
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(130)); a.Completed += (s, e) => stack.Children.Remove(c.Face); c.Face.BeginAnimation(UIElement.OpacityProperty, a);
        }
        public void Clear() { foreach (var c in cards.ToList()) Drop(c, false); }
        // Given back when it hasn't been needed for a while.
        public void Tidy() { if (glass != null && glass.Showing == null) { glass.Dispose(); glass = null; stack = null; } }
        public void Dispose() { if (gone) return; gone = true; foreach (var c in cards) c.End?.Stop(); cards.Clear(); glass?.Dispose(); }
    }
}
