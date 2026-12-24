using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace PillDock.Overlays
{
    // Right-click menus in the same visual family as the pills.
    sealed class MenuHost
    {
        public static ContextMenu Current; // the open or last menu, for the self-test

        public static MenuItem Item(string text, Action run, string glyph = null)
        {
            var m = new MenuItem { Header = text.Length > 60 ? text.Substring(0, 59) + "…" : text, Tag = glyph };
            m.Click += (s, e) => run(); return m;
        }

        public static void Dress(ContextMenu menu, bool dark)
        {
            var look = (ResourceDictionary)Application.LoadComponent(new Uri("/PillDock;component/Overlays/Menus.xaml", UriKind.Relative));
            menu.Resources.MergedDictionaries.Add(look);
            Color Tone(byte a, byte v) => Color.FromArgb(a, v, v, v);
            menu.Resources["MenuBack"] = new SolidColorBrush(dark ? Color.FromArgb(244, 34, 36, 43) : Color.FromArgb(248, 248, 249, 252));
            menu.Resources["MenuInk"] = new SolidColorBrush(dark ? Tone(255, 245) : Tone(255, 24));
            menu.Resources["MenuHover"] = new SolidColorBrush(dark ? Tone(34, 255) : Tone(20, 0));
            menu.Resources["MenuEdge"] = new SolidColorBrush(dark ? Tone(46, 255) : Tone(28, 0));
            menu.Style = (Style)look["GlassMenu"];
        }

        // "at" is the middle of the pill edge the menu grows from, in DIPs; it opens upwards or downwards from there.
        public void Open(ContextMenu menu, bool dark, Point at, bool upwards, Action closed)
        {
            Dress(menu, dark);

            // Clicking elsewhere only closes a menu that belongs to the foreground window, so borrow the focus
            // while it is open and hand it straight back.
            var before = Native.GetForegroundWindow(); IntPtr mine = IntPtr.Zero;
            menu.Opened += (s, e) => { if (PresentationSource.FromVisual(menu) is HwndSource h) { mine = h.Handle; Native.SetForegroundWindow(mine); } };
            menu.Closed += (s, e) => { if (Native.GetForegroundWindow() == mine && Native.IsWindow(before)) Native.SetForegroundWindow(before); closed(); };
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Absolute; menu.HorizontalOffset = at.X; menu.VerticalOffset = at.Y;
            // The size is only known once it is loaded, which is still before it is first drawn.
            menu.Loaded += (s, e) => { menu.HorizontalOffset = at.X - menu.ActualWidth / 2; menu.VerticalOffset = upwards ? at.Y - menu.ActualHeight : at.Y; };
            menu.IsOpen = true; Current = menu;
        }
    }
}
