using System.Windows;
using System.Windows.Controls;

namespace Solaris.App.Controls;

/// <summary>Arranges cards in equal columns, reducing their number as space narrows.</summary>
public sealed class AdaptivePanel : Panel
{
    public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(
        nameof(MinItemWidth), typeof(double), typeof(AdaptivePanel),
        new FrameworkPropertyMetadata(260d, FrameworkPropertyMetadataOptions.AffectsMeasure),
        value => value is double d && double.IsFinite(d) && d > 0);
    public static readonly DependencyProperty MaxColumnsProperty = DependencyProperty.Register(
        nameof(MaxColumns), typeof(int), typeof(AdaptivePanel),
        new FrameworkPropertyMetadata(3, FrameworkPropertyMetadataOptions.AffectsMeasure),
        value => value is int n && n > 0);

    public double MinItemWidth { get => (double)GetValue(MinItemWidthProperty); set => SetValue(MinItemWidthProperty, value); }
    public int MaxColumns { get => (int)GetValue(MaxColumnsProperty); set => SetValue(MaxColumnsProperty, value); }

    int Columns(double width) => Math.Max(1, Math.Min(MaxColumns,
        double.IsFinite(width) ? (int)Math.Min(MaxColumns, Math.Floor(width / MinItemWidth)) : MaxColumns));

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsFinite(available.Width) ? available.Width : MinItemWidth * MaxColumns;
        int columns = Columns(width);
        double cellWidth = width / columns;
        double height = 0, rowHeight = 0;
        int index = 0;
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            child.Measure(new Size(cellWidth, double.PositiveInfinity));
            rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
            if (++index % columns == 0) { height += rowHeight; rowHeight = 0; }
        }
        return new Size(width, height + rowHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int columns = Columns(finalSize.Width);
        double width = finalSize.Width / columns, y = 0;
        var row = new List<UIElement>();
        void ArrangeRow()
        {
            double height = row.Max(c => c.DesiredSize.Height);
            for (int i = 0; i < row.Count; i++) row[i].Arrange(new Rect(i * width, y, width, height));
            y += height;
            row.Clear();
        }
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            row.Add(child);
            if (row.Count == columns) ArrangeRow();
        }
        if (row.Count > 0) ArrangeRow();
        return finalSize;
    }
}
