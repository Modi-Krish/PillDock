using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace PillDock.Overlays
{
    // The linked phone beside Start: how it is doing, four ways into it, and what happened on it last.
    sealed class PhoneSide : Border
    {
        public const double Wide = 252;
        readonly Func<bool> dark; readonly Action done; readonly DispatcherTimer again = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) }; FileSystemWatcher watch; int tries;
        public PhoneCard Card { get; private set; } public int Buttons { get; private set; } public bool InkIsLight { get; private set; }

        public PhoneSide(PhoneCard card, Func<bool> dark, Action done)
        {
            this.dark = dark; this.done = done; Width = Wide - 18; CornerRadius = new CornerRadius(22); Margin = new Thickness(0, 18, 18, 18); Padding = new Thickness(10, 18, 10, 12); this.Colour(BackgroundProperty, "Tile"); Show(card);
            again.Tick += (s, e) => { again.Stop(); var fresh = LinkedPhone.Read(); if (fresh != null) { tries = 0; Show(fresh); } else if (++tries < 4) again.Start(); };
            // Phone Link rewrites its file whenever something changes, so the battery and the latest items stay true while Start is open.
            Loaded += (s, e) =>
            {
                try { watch = new FileSystemWatcher(Path.GetDirectoryName(LinkedPhone.Source), Path.GetFileName(LinkedPhone.Source)); void Stir(object o, FileSystemEventArgs a) => Dispatcher.BeginInvoke(new Action(() => { again.Stop(); again.Start(); })); watch.Changed += Stir; watch.Created += Stir; watch.Renamed += Stir; watch.EnableRaisingEvents = true; }
                catch (Exception ex) when (ex is ArgumentException || ex is IOException) { Log.Error("phone", ex); }
            };
            Unloaded += (s, e) => { again.Stop(); watch?.Dispose(); watch = null; };
        }

        void Open(string link) { done(); Parts.Open(link); }

        void Show(PhoneCard c)
        {
            Card = c; Buttons = 0; InkIsLight = dark(); var ink = dark() ? Color.FromRgb(250, 250, 250) : Color.FromRgb(20, 20, 20); var all = new DockPanel { LastChildFill = true };
            Image Pic(byte[] p, double side, Color? tint) { var i = new Image { Source = LinkedPhone.Draw(p, tint), Width = side, Height = side }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); return i; }

            var top = new StackPanel();
            if (LinkedPhone.Draw(c.Screen) is ImageSource screen)
            {
                var phone = new Grid { Width = 40, Height = 70 }; phone.Children.Add(new Border { CornerRadius = new CornerRadius(4), Margin = new Thickness(2.5, 3, 2.5, 3), Background = new ImageBrush(screen) { Stretch = Stretch.UniformToFill } }); if (LinkedPhone.Draw(c.Frame) is ImageSource frame) phone.Children.Add(new Image { Source = frame, Stretch = Stretch.Fill });
                var b = Parts.Button("Row", phone, "Open phone screen", () => Open(c.Link ?? "ms-phone:")); b.ToolTip = "Open phone screen"; b.Padding = new Thickness(12, 6, 12, 6); b.HorizontalAlignment = HorizontalAlignment.Center; top.Children.Add(b); Buttons++;
            }
            var name = Parts.Text(c.Name, 13.5, true); name.HorizontalAlignment = HorizontalAlignment.Center; name.Margin = new Thickness(6, 8, 6, 6); name.ToolTip = c.Name; top.Children.Add(name);
            var marks = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Height = 20 }; foreach (var (p, tip) in c.Marks) { var i = Pic(p, 16, ink); i.ToolTip = tip; i.Margin = new Thickness(6, 0, 6, 0); System.Windows.Automation.AutomationProperties.SetName(i, tip ?? ""); marks.Children.Add(i); }
            if (c.Battery != null) { var t = Parts.Text(c.Battery, 12); t.ToolTip = c.BatteryTip; t.Margin = new Thickness(-1, 0, 4, 1); marks.Children.Add(t); } top.Children.Add(marks);
            // Phone Link only updates this while it runs, so old news is marked as such.
            if (DateTime.Now - c.Updated > TimeSpan.FromMinutes(30)) { var old = Parts.Text("Last heard " + char.ToLower(Catalog.When(c.Updated)[0]) + Catalog.When(c.Updated).Substring(1), 11, false, "Quiet"); old.HorizontalAlignment = HorizontalAlignment.Center; old.Margin = new Thickness(0, 6, 0, 0); top.Children.Add(old); }
            var ways = new StackPanel { Margin = new Thickness(0, 14, 0, 0) }; foreach (var f in c.Features.Take(6)) ways.Children.Add(Line(Pic(f.Picture, 17, ink), f, 40)); top.Children.Add(ways); DockPanel.SetDock(top, Dock.Top); all.Children.Add(top);

            if (c.Recent.Count > 0)
            {
                var last = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom }; var head = Parts.Text(c.RecentTitle ?? "Recent", 13, true); head.Margin = new Thickness(10, 10, 0, 6); last.Children.Add(head);
                foreach (var r in c.Recent.Take(3)) last.Children.Add(Line(new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(9), Background = LinkedPhone.Draw(r.Picture) is ImageSource p ? new ImageBrush(p) { Stretch = Stretch.UniformToFill } : Brushes.Transparent }, r, 52)); all.Children.Add(new ScrollViewer { Content = last, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, VerticalContentAlignment = VerticalAlignment.Bottom });
            }
            else all.Children.Add(new Border());
            Child = all;
        }

        Button Line(FrameworkElement picture, PhoneItem i, double height)
        {
            var words = new StackPanel { Margin = new Thickness(12, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(Parts.Text(i.Title, 12.5)); if (i.Detail != null) words.Children.Add(Parts.Text(i.Detail, 11.5, false, "Quiet"));
            var d = new DockPanel(); DockPanel.SetDock(picture, Dock.Left); d.Children.Add(picture); d.Children.Add(words); var b = Parts.Button("Row", d, i.Title + (i.Detail == null ? "" : ", " + i.Detail), () => Open(i.Link)); b.Height = height; b.Padding = new Thickness(11, 0, 8, 0); b.ToolTip = i.Tip; Buttons++; return b;
        }
    }
}
