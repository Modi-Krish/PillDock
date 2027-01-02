using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PillDock.Files;
using PillDock.Glass;
using PillDock.Overlays;

namespace PillDock.Phone
{
    // The screen of the phone, in a window of glass shaped like it. Closing the window ends it on the phone as well.
    sealed class MirrorWindow : IMirror
    {
        internal static MirrorWindow Last; // for the self-test
        readonly Dispatcher ui = Application.Current.Dispatcher; readonly Settings settings; readonly string phone; GlassWindow window; Ground ground; Image picture; volatile bool shut; int w, h; const double Bar = 46, Edge = 12;
        internal GlassWindow Window => window; internal (int w, int h) Shows => (w, h);
        public MirrorWindow(Settings settings, string phone) { this.settings = settings; this.phone = phone; Last = this; }

        public bool Draw(byte[] jpeg)
        {
            if (shut) return false; BitmapSource b; try { b = new JpegBitmapDecoder(new MemoryStream(jpeg), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0]; b.Freeze(); } catch (Exception ex) when (ex is NotSupportedException || ex is FileFormatException || ex is IOException || ex is ArgumentException) { return !shut; }
            ui.Invoke(() => { if (shut) return; if (window == null) Open(b.PixelWidth, b.PixelHeight); else if (b.PixelWidth > b.PixelHeight != w > h) Turn(b.PixelWidth, b.PixelHeight); w = b.PixelWidth; h = b.PixelHeight; picture.Source = b; }); return !shut;
        }

        // As high as most of the screen for an upright phone, as wide as half of it for one on its side.
        static RECT Room(int w, int h) { double high = w > h ? 480 : 760, wide = (high - Bar - Edge) * w / h + 2 * Edge; return Ground.Middle(wide, high); }
        void Turn(int nw, int nh) { var r = Room(nw, nh); var a = window.Area; if (!window.Full) window.Place(a.Left + (a.Width - r.Width) / 2, a.Top, r.Width, r.Height); }
        void Open(int nw, int nh)
        {
            var place = Room(nw, nh); ground = new Ground(settings, place); Brush barely = new SolidColorBrush(Color.FromArgb(1, 128, 128, 128)); var root = new Border { Background = barely, CornerRadius = new CornerRadius(22), UseLayoutRounding = true }; FilesWindow.Dress(root, ground.Dark);
            window = new GlassWindow(phone, root, ground.Glass) { Smallest = new Size(240, 260) }; Button Round(string glyph, string name, Action click) { var b = Parts.Button("Round", glyph, name, click); b.FontSize = 12; b.ToolTip = name; b.Focusable = false; return b; }
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }; buttons.Children.Add(Round("\uE922", "Maximise", window.ToggleFull)); buttons.Children.Add(Round("\uE8BB", "Close", window.Close)); var name = Parts.Text(phone, 13.5, true); name.Margin = new Thickness(20, 0, 6, 0);
            var bar = GlassWindow.Drags(new DockPanel { Height = Bar, Background = barely }); DockPanel.SetDock(buttons, Dock.Right); bar.Children.Add(buttons); bar.Children.Add(name); picture = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(Edge, 0, Edge, Edge) }; RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality); System.Windows.Automation.AutomationProperties.SetName(picture, "Screen of " + phone);
            var all = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); all.Children.Add(bar); all.Children.Add(picture); root.Child = all; ground.Under(window); ground.Turned += () => { if (!shut) FilesWindow.Dress(root, ground.Dark); }; window.Closed += () => { shut = true; ground.Dispose(); }; window.Place(place.Left, place.Top, place.Width, place.Height); window.Show(false);
        }
        public void Dispose() => ui.BeginInvoke(new Action(() => { if (!shut && window != null) window.Close(); shut = true; }));
    }
}
