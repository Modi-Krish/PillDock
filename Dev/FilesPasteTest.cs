using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PillDock.Files;

namespace PillDock.Dev
{
    // Where things land. In a full list the pointer is always over some folder, and still the open folder must be reachable by menu, key and dropping.
    static partial class FilesTest
    {
        static async Task Paste(FilesWindow w)
        {
            string home = Path.Combine(w.Folder, "paste"), open = Path.Combine(home, "open"), from = Path.Combine(home, "from"); if (Directory.Exists(home)) Directory.Delete(home, true); Directory.CreateDirectory(from); for (int i = 10; i < 50; i++) Directory.CreateDirectory(Path.Combine(open, $"Folder {i}"));
            string New(string name) { var p = Path.Combine(from, name); File.WriteAllText(p, name); return p; } DataObject Data(bool cut, params string[] files) { var c = new StringCollection(); c.AddRange(files); var d = new DataObject(); d.SetFileDropList(c); d.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5))); return d; }
            w.View.Shapes(Files.Shape.List); w.View.Go(open); await Until(() => w.Folder == open && w.Count == 40, 4000); w.List.UpdateLayout(); var v = w.View; var l = w.List; const string Row = "Folder 14";
            // Pasting shows what came, and that moves the list, so the row is looked for anew each time.
            Point On(Func<double, double> x) { l.ScrollIntoView(Item(w, Row)); l.UpdateLayout(); var box = (ListBoxItem)l.ItemContainerGenerator.ContainerFromItem(Item(w, Row)); return box.TranslatePoint(new Point(x(box.ActualWidth), 17), l); } Point Name() => On(_ => 60); Point Empty() => On(wide => wide * .45); Point Date() => On(wide => wide - 330);
            var room = FilesWindow.Find<ScrollContentPresenter>(l); Check(l.Items.Count * 34 > room.ActualHeight, "the folders fill the whole list, no free place is left below them");
            List<string> Ask(Point p) { v.Choose(l.InputHitTest(p), el => l.TranslatePoint(p, (UIElement)el)); return v.MakeMenu().Items.OfType<MenuItem>().Select(Say).ToList(); } static string Say(MenuItem m) => m.Header is string s ? s : FilesWindow.Find<TextBlock>(m.Header as DependencyObject)?.Text ?? System.Windows.Automation.AutomationProperties.GetName(m);
            void Click(string start) => v.MakeMenu().Items.OfType<MenuItem>().First(m => Say(m).StartsWith(start)).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); bool In(string folder, string f) => File.Exists(Path.Combine(folder, f)); string row = Path.Combine(open, Row);

            // ---- the menu
            FilesWindow.Sample = Data(false, New("one.txt")); l.UnselectAll();
            var menu = Ask(Empty()); Check(l.SelectedItems.Count == 0 && menu.Contains("Paste") && menu.Contains("New folder"), "the menu on the empty part of a row is the one of the open folder: " + string.Join(", ", menu.Take(3))); Click("Paste"); await Until(() => In(open, "one.txt"), 4000); Check(In(open, "one.txt") && !In(row, "one.txt"), "and Paste puts it there"); await Until(() => w.Count == 41, 3000);
            l.UnselectAll(); menu = Ask(Date()); Check(l.SelectedItems.Count == 0 && menu.Contains("Paste"), "the same over the date");
            l.UnselectAll(); menu = Ask(Name()); Check((l.SelectedItem as FileItem)?.Name == Row && menu.Contains("Paste here") && menu.Contains($"Paste into “{Row}”"), "on the name of a folder there are both: " + string.Join(", ", menu.Where(m => m.StartsWith("Paste"))));
            FilesWindow.Sample = Data(false, New("two.txt")); Click("Paste here"); await Until(() => In(open, "two.txt"), 4000); Check(In(open, "two.txt") && !In(row, "two.txt"), "Paste here puts it into the open folder"); await Until(() => w.Count == 42, 3000);
            l.SelectedItem = Item(w, Row); FilesWindow.Sample = Data(false, New("three.txt")); Click("Paste into"); await Until(() => In(row, "three.txt"), 4000); Check(In(row, "three.txt") && !In(open, "three.txt"), "Paste into puts it into that folder");
            l.SelectedItem = Item(w, Row); menu = Ask(Empty()); Check((l.SelectedItem as FileItem)?.Name == Row && menu.Contains("Rename"), "a row that was chosen before stays chosen");
            l.SelectedItem = Item(w, "one.txt"); menu = v.MakeMenu().Items.OfType<MenuItem>().Select(Say).ToList(); Check(menu.Contains("Paste here") && !menu.Any(m => m.StartsWith("Paste into")), "on a file there is only Paste here");

            // ---- the key, with a folder chosen
            l.SelectedItem = Item(w, Row); FilesWindow.Sample = Data(true, New("four.txt")); v.Press(Key.V, ModifierKeys.Control); await Until(() => In(open, "four.txt"), 4000); Check(In(open, "four.txt") && !In(row, "four.txt") && !In(from, "four.txt"), "Ctrl+V moves what was cut into the open folder, although another one is chosen"); FilesWindow.Sample = null; await Until(() => w.Count == 43, 3000);

            // ---- dropping
            void Drop(Point p, string file)
            {
                l.UpdateLayout(); var hit = (UIElement)l.InputHitTest(p); foreach (var what in new[] { DragDrop.DragOverEvent, DragDrop.DropEvent }) { var e = (DragEventArgs)typeof(DragEventArgs).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single().Invoke(new object[] { Data(false, file), DragDropKeyStates.LeftMouseButton, DragDropEffects.Copy | DragDropEffects.Move, hit, l.TranslatePoint(p, hit) }); e.RoutedEvent = what; hit.RaiseEvent(e); }
            }

            Drop(Empty(), New("five.txt")); await Until(() => In(open, "five.txt"), 4000); Check(In(open, "five.txt") && !In(row, "five.txt"), "dropped on the empty part of a row it lands in the open folder"); await Until(() => w.Count == 44, 3000);
            Drop(Name(), New("six.txt")); await Until(() => In(row, "six.txt"), 4000); Check(In(row, "six.txt") && !In(open, "six.txt"), "dropped on the name it lands in that folder");
            Drop(Empty(), Path.Combine(open, "five.txt")); await Until(() => In(row, "five.txt"), 4000); Check(In(row, "five.txt") && !In(open, "five.txt"), "what is in the open folder already goes into the row's folder, wherever it is dropped on it"); await Until(() => w.Count == 43, 3000);

            // ---- the pictures have free places between them, there everything stays as it was
            v.Shapes(Files.Shape.Pictures); await Task.Delay(500); l.UpdateLayout(); l.UnselectAll(); var tile = (ListBoxItem)l.ItemContainerGenerator.ContainerFromIndex(1); var c0 = tile.TranslatePoint(new Point(70, 50), l); FilesWindow.Sample = Data(false, New("seven.txt")); menu = Ask(c0); Check(l.SelectedItems.Count == 1 && menu.Contains("Paste here") && menu.Any(m => m.StartsWith("Paste into")), "a picture tile has both as well"); FilesWindow.Sample = null; v.Shapes(Files.Shape.List);
            v.Go(Path.GetDirectoryName(home)); await Until(() => w.Folder == Path.GetDirectoryName(home), 3000); await Task.Delay(300); Directory.Delete(home, true);
        }

        // The V key. The watcher is asked directly, so nobody's keyboard is touched and nothing is listened to.
        internal static void PlainV(Action<bool, string> check)
        {
            var told = new List<string>(); var k = (WinKey)RuntimeHelpers.GetUninitializedObject(typeof(WinKey)); const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic; typeof(WinKey).GetField("pressed", Any).SetValue(k, new Action<string>(told.Add)); k.Start = k.Emoji = k.Copied = k.Switch = true;
            var heard = typeof(WinKey).GetMethod("Heard", Any); var kind = heard.GetParameters()[2].ParameterType.GetElementType(); var real = WinKey.Holds; var held = new HashSet<uint>(); WinKey.Holds = held.Contains;
            bool Taken(uint vk, bool press, uint flags = 0) { var one = Activator.CreateInstance(kind); kind.GetField("Vk", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).SetValue(one, vk); kind.GetField("Flags", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).SetValue(one, flags); bool t = (IntPtr)heard.Invoke(k, new object[] { 0, (IntPtr)(press ? 0x100 : 0x101), one }) != IntPtr.Zero; if (!t) { if (press) held.Add(vk); else held.Remove(vk); } return t; }
            try
            {
                check(!Taken(0x56, true) && !Taken(0x56, false) && told.Count == 0, "V alone is typed");
                Taken(0x5B, true); check(Taken(0x56, true) && told.SequenceEqual(new[] { "clips" }) && Taken(0x56, false), "Win+V opens what was copied"); told.Clear();
                held.Clear(); check(!Taken(0x56, true) && !Taken(0x56, false) && told.Count == 0, "the Windows key was let go where nobody could hear it: V is typed again" + (told.Count > 0 ? ", but it told " + told[0] : ""));
                Taken(0x5B, true); Taken(0x4C, true); held.Clear(); bool all = true; foreach (uint vk in new uint[] { 0x56, 0xBE, 0xBA, 0x56 }) all &= !Taken(vk, true) && !Taken(vk, false); check(all && told.Count == 0, "after Win+L and signing in, V, dot and semicolon are typed");
                Taken(0x5B, true); check(Taken(0x56, true) && told.SequenceEqual(new[] { "clips" }), "and Win+V still works after that"); Taken(0x56, false); held.Clear(); Taken(0x41, true); Taken(0x41, false); told.Clear();
                held.Add(0x12); Taken(0xA4, true); check(Taken(9, true, 0x20) && told.SequenceEqual(new[] { "next" }), "Alt+Tab goes on"); told.Clear(); held.Clear(); check(!Taken(0x25, true) && told.SequenceEqual(new[] { "cancel" }), "Alt was let go unheard: the switcher goes away and the arrow key works");
            }
            finally { WinKey.Holds = real; }
        }
    }
}
