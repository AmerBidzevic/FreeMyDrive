using System.Collections;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Media;
using Point = System.Windows.Point;
using Brush = System.Windows.Media.Brush;

namespace FreeMyDrive.Analyzer;

public sealed class PieChartControl : FrameworkElement
{
    public static readonly DependencyProperty SlicesProperty = DependencyProperty.Register(
        nameof(Slices),
        typeof(IEnumerable),
        typeof(PieChartControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnSlicesChanged));

    public IEnumerable? Slices
    {
        get => (IEnumerable?)GetValue(SlicesProperty);
        set => SetValue(SlicesProperty, value);
    }

    private static void OnSlicesChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs e)
    {
        var chart = (PieChartControl)dependencyObject;

        if (e.OldValue is INotifyCollectionChanged oldCollection)
        {
            oldCollection.CollectionChanged -= chart.Slices_CollectionChanged;
        }

        if (e.NewValue is INotifyCollectionChanged newCollection)
        {
            newCollection.CollectionChanged += chart.Slices_CollectionChanged;
        }

        chart.InvalidateVisual();
    }

    private void Slices_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        var slices = Slices?.Cast<TypeSummary>().Where(s => s.SizeBytes > 0).ToList() ?? [];
        var total = slices.Sum(s => s.SizeBytes);
        var center = new Point(ActualWidth * 0.34, ActualHeight * 0.48);
        var radius = Math.Max(36, Math.Min(ActualWidth * 0.27, ActualHeight * 0.36));
        var legendX = ActualWidth * 0.62;
        var legendY = Math.Max(10, ActualHeight * 0.14);

        if (total <= 0)
        {
            dc.DrawEllipse(Brushes.Transparent, new Pen(new SolidColorBrush(Color.FromRgb(209, 213, 219)), 2), center, radius, radius);
            DrawText(dc, "No scan yet", center.X - 34, center.Y - 9, 13, Brushes.Gray, FontWeights.SemiBold);
            return;
        }

        var start = -90.0;
        foreach (var slice in slices)
        {
            var angle = 360.0 * slice.SizeBytes / total;
            DrawSlice(dc, center, radius, start, angle, slice.Brush);
            start += angle;
        }

        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(246, 247, 249)), null, center, radius * 0.54, radius * 0.54);
        DrawText(dc, "Total", center.X - 18, center.Y - 18, 12, new SolidColorBrush(Color.FromRgb(107, 114, 128)), FontWeights.Normal);
        DrawText(dc, ByteSize.Format(total), center.X - 34, center.Y + 1, 14, new SolidColorBrush(Color.FromRgb(17, 24, 39)), FontWeights.Bold);

        for (var i = 0; i < slices.Count; i++)
        {
            var y = legendY + i * 28;
            dc.DrawRoundedRectangle(slices[i].Brush, null, new Rect(legendX, y + 4, 12, 12), 3, 3);
            DrawText(dc, slices[i].Label, legendX + 20, y, 12, new SolidColorBrush(Color.FromRgb(17, 24, 39)), FontWeights.SemiBold);
            DrawText(dc, ByteSize.Format(slices[i].SizeBytes), legendX + 20, y + 13, 11, new SolidColorBrush(Color.FromRgb(107, 114, 128)), FontWeights.Normal);
        }
    }

    private static void DrawSlice(DrawingContext dc, Point center, double radius, double startAngle, double sweepAngle, Brush brush)
    {
        if (sweepAngle >= 359.9)
        {
            dc.DrawEllipse(brush, null, center, radius, radius);
            return;
        }

        var start = PointOnCircle(center, radius, startAngle);
        var end = PointOnCircle(center, radius, startAngle + sweepAngle);
        var largeArc = sweepAngle > 180;
        var figure = new PathFigure { StartPoint = center, IsClosed = true };
        figure.Segments.Add(new LineSegment(start, true));
        figure.Segments.Add(new ArcSegment(end, new Size(radius, radius), 0, largeArc, SweepDirection.Clockwise, true));
        figure.Segments.Add(new LineSegment(center, true));

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        dc.DrawGeometry(brush, null, geometry);
    }

    private static Point PointOnCircle(Point center, double radius, double angleDegrees)
    {
        var radians = Math.PI * angleDegrees / 180.0;
        return new Point(center.X + radius * Math.Cos(radians), center.Y + radius * Math.Sin(radians));
    }

    private static void DrawText(DrawingContext dc, string text, double x, double y, double size, Brush brush, FontWeight weight)
    {
        var formatted = new FormattedText(
            text,
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal),
            size,
            brush,
            VisualTreeHelper.GetDpi(Application.Current.MainWindow).PixelsPerDip);

        dc.DrawText(formatted, new Point(x, y));
    }
}
