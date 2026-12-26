using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace PillDock.Files
{
    // Lays pictures out in even cells and only makes the ones that can be seen.
    sealed class TilePanel : VirtualizingPanel, IScrollInfo
    {
        public const double Wide = 148, Tall = 152; Size view; double top; int across = 1;
        public static readonly DependencyProperty WideProperty = DependencyProperty.Register(nameof(CellWide), typeof(double), typeof(TilePanel), new PropertyMetadata(Wide)), TallProperty = DependencyProperty.Register(nameof(CellTall), typeof(double), typeof(TilePanel), new PropertyMetadata(Tall));
        public double CellWide { get => (double)GetValue(WideProperty); set => SetValue(WideProperty, value); } public double CellTall { get => (double)GetValue(TallProperty); set => SetValue(TallProperty, value); }
        int Count => ItemsControl.GetItemsOwner(this)?.Items.Count ?? 0;
        public int Across => across;
        double Full => Math.Ceiling(Count / (double)across) * CellTall;

        protected override Size MeasureOverride(Size room)
        {
            if (double.IsInfinity(room.Height)) room.Height = 800; if (double.IsInfinity(room.Width)) room.Width = 800;
            view = room; across = Math.Max(1, (int)(room.Width / CellWide)); top = Math.Clamp(top, 0, Math.Max(0, Full - view.Height)); ScrollOwner?.InvalidateScrollInfo();
            int count = Count, first = Math.Min(count, (int)(top / CellTall) * across), last = Math.Min(count - 1, ((int)((top + view.Height) / CellTall) + 1) * across - 1); var have = InternalChildren; var maker = ItemContainerGenerator;
            for (int i = have.Count - 1; i >= 0; i--) { var at = new GeneratorPosition(i, 0); int n = maker.IndexFromGeneratorPosition(at); if (n < first || n > last) { maker.Remove(at, 1); RemoveInternalChildRange(i, 1); } }
            if (count == 0 || last < first) return room;
            var start = maker.GeneratorPositionFromIndex(first); int spot = start.Offset == 0 ? start.Index : start.Index + 1;
            using (maker.StartAt(start, GeneratorDirection.Forward, true))
                for (int i = first; i <= last; i++, spot++)
                {
                    var c = (UIElement)maker.GenerateNext(out bool fresh); if (fresh) { if (spot >= have.Count) AddInternalChild(c); else InsertInternalChild(spot, c); maker.PrepareItemContainer(c); } c.Measure(new Size(CellWide, CellTall));
                }
            return room;
        }
        protected override Size ArrangeOverride(Size size)
        {
            double side = Math.Max(0, (size.Width - across * CellWide) / 2);
            for (int i = 0; i < InternalChildren.Count; i++) { int n = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0)); InternalChildren[i].Arrange(new Rect(side + n % across * CellWide, n / across * CellTall - top, CellWide, CellTall)); }
            return size;
        }
        protected override void OnItemsChanged(object s, ItemsChangedEventArgs e) { if (e.Action is System.Collections.Specialized.NotifyCollectionChangedAction.Reset) RemoveInternalChildRange(0, InternalChildren.Count); else if (e.Action is System.Collections.Specialized.NotifyCollectionChangedAction.Remove or System.Collections.Specialized.NotifyCollectionChangedAction.Replace) RemoveInternalChildRange(e.Position.Index, e.ItemUICount); base.OnItemsChanged(s, e); InvalidateMeasure(); }
        protected override void BringIndexIntoView(int i) { double y = i / across * CellTall; if (y < top) SetVerticalOffset(y); else if (y + CellTall > top + view.Height) SetVerticalOffset(y + CellTall - view.Height); }

        public bool CanHorizontallyScroll { get; set; } public bool CanVerticallyScroll { get; set; } public ScrollViewer ScrollOwner { get; set; }
        public double ExtentWidth => view.Width; public double ExtentHeight => Full; public double ViewportWidth => view.Width; public double ViewportHeight => view.Height; public double HorizontalOffset => 0; public double VerticalOffset => top;
        public void SetVerticalOffset(double y) { y = Math.Clamp(y, 0, Math.Max(0, Full - view.Height)); if (y == top) return; top = y; ScrollOwner?.InvalidateScrollInfo(); InvalidateMeasure(); }
        public void SetHorizontalOffset(double x) { }
        public Rect MakeVisible(Visual v, Rect r) { for (int i = 0; i < InternalChildren.Count; i++) if (InternalChildren[i] == v || InternalChildren[i].IsAncestorOf(v)) { BringIndexIntoView(ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0))); break; } return r; }
        public void LineUp() => SetVerticalOffset(top - 48); public void LineDown() => SetVerticalOffset(top + 48); public void PageUp() => SetVerticalOffset(top - view.Height); public void PageDown() => SetVerticalOffset(top + view.Height); public void MouseWheelUp() => SetVerticalOffset(top - 96); public void MouseWheelDown() => SetVerticalOffset(top + 96);
        public void LineLeft() { } public void LineRight() { } public void PageLeft() { } public void PageRight() { } public void MouseWheelLeft() { } public void MouseWheelRight() { }
    }
}
