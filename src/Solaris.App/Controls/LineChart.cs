using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Solaris.App.Controls;

/// Gráfico de 0 a 100% com histórico de até 5 minutos. Só desenha amostras reais.
public sealed class LineChart : FrameworkElement
{
    const int MaxSamples = 301;

    static readonly Pen GridPen;
    static readonly Pen AvgPen;
    static readonly Pen CrosshairPen;
    static readonly Brush AxisBrush;
    static readonly Brush TooltipBgBrush;
    static readonly Pen TooltipBorderPen;
    static readonly Brush TooltipTextBrush;
    static readonly Typeface LabelTypeface;

    static LineChart()
    {
        GridPen = new Pen(new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)), 1);
        GridPen.Freeze();
        AvgPen = new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0xF5, 0xB9, 0x42)), 1)
            { DashStyle = new DashStyle(new double[] { 4, 4 }, 0) };
        AvgPen.Freeze();
        CrosshairPen = new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)), 1);
        CrosshairPen.Freeze();
        AxisBrush = new SolidColorBrush(Color.FromArgb(0x70, 0x97, 0x93, 0x8A));
        AxisBrush.Freeze();
        TooltipBgBrush = new SolidColorBrush(Color.FromArgb(0xE8, 0x16, 0x16, 0x1E));
        TooltipBgBrush.Freeze();
        TooltipBorderPen = new Pen(new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0x7A, 0x1A)), 1);
        TooltipBorderPen.Freeze();
        TooltipTextBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0xF2, 0xEC));
        TooltipTextBrush.Freeze();
        LabelTypeface = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);
    }

    readonly List<double> _values = new();
    int _window = 61;
    Point? _hoverPos;

    public static readonly DependencyProperty SlideProperty = DependencyProperty.Register(
        nameof(Slide), typeof(double), typeof(LineChart),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Slide
    {
        get => (double)GetValue(SlideProperty);
        set => SetValue(SlideProperty, value);
    }

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Color), typeof(LineChart),
        new FrameworkPropertyMetadata(Color.FromRgb(0xFF, 0x7A, 0x1A), FrameworkPropertyMetadataOptions.AffectsRender));
    public Color Stroke { get => (Color)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public static readonly DependencyProperty GridBrushProperty = DependencyProperty.Register(
        "GridBrush", typeof(Brush), typeof(LineChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public bool ShowAxisLabels { get; set; }
    public bool ShowAverageLine { get; set; }
    public bool Interactive { get; set; }
    public double Maximum { get; set; } = 100;
    public string Unit { get; set; } = "%";
    public int SecondsPerSample { get; set; } = 1;

    public LineChart()
    {
        SetResourceReference(StrokeProperty, "AccentColor");
        SetResourceReference(GridBrushProperty, "ChartGrid");
        MouseMove += (_, e) =>
        {
            if (!Interactive) return;
            _hoverPos = e.GetPosition(this);
            InvalidateVisual();
        };
        MouseLeave += (_, _) =>
        {
            if (_hoverPos == null) return;
            _hoverPos = null;
            InvalidateVisual();
        };
    }

    public void SetSeconds(int seconds)
    {
        _window = Math.Clamp(seconds / Math.Max(1, SecondsPerSample), 10, MaxSamples - 1) + 1;
        InvalidateVisual();
    }

    public string Stats()
    {
        var v = _values.TakeLast(_window).ToList();
        return v.Count == 0 ? "" : $"mín {v.Min():0}{Unit}   ·   média {v.Average():0}{Unit}   ·   máx {v.Max():0}{Unit}";
    }

    public void Push(double? value)
    {
        if (value is not double x) return;
        if (!double.IsFinite(x)) return;
        _values.Add(Math.Clamp(x, 0, Math.Max(1, Maximum)));
        if (_values.Count > MaxSamples) _values.RemoveAt(0);
        if (Fx.Enabled && IsVisible)
            BeginAnimation(SlideProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(420))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        InvalidateVisual();
    }

    public void Clear()
    {
        _values.Clear();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        double leftPad = ShowAxisLabels ? 36 : 0;
        double chartW = Math.Max(10, w - leftPad);

        dc.PushClip(new RectangleGeometry(new Rect(0, -6, w, h + 12)));

        for (int i = 0; i <= 4; i++)
        {
            double y = h * i / 4;
            dc.DrawLine(GetValue(GridBrushProperty) is Brush grid ? new Pen(grid, 1) : GridPen, new Point(leftPad, y), new Point(w, y));
        }

        if (ShowAxisLabels)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            void DrawAxis(string text, double y, bool bottom = false)
            {
                var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, LabelTypeface, 10, AxisBrush, dpi);
                double drawY = bottom ? y - ft.Height : Math.Max(0, y - ft.Height / 2);
                dc.DrawText(ft, new Point(0, drawY));
            }
            DrawAxis($"{Maximum:0}{Unit}", 0);
            DrawAxis($"{Maximum / 2:0}{Unit}", h / 2);
            DrawAxis($"0{Unit}", h, bottom: true);
        }

        var v = _values.TakeLast(_window).ToList();
        if (v.Count >= 2)
        {
            double step = chartW / (_window - 1);
            double start = leftPad + chartW - step * (v.Count - 1) + step * (double)GetValue(SlideProperty);
            Point At(int i) => new(start + step * i, h - h * v[i] / Math.Max(1, Maximum));

            if (ShowAverageLine)
            {
                double avgY = h - h * v.Average() / Math.Max(1, Maximum);
                var avgPen = new Pen(new SolidColorBrush(Color.FromArgb(0x30, Stroke.R, Stroke.G, Stroke.B)), 1)
                    { DashStyle = new DashStyle(new double[] { 4, 4 }, 0) };
                dc.DrawLine(avgPen, new Point(leftPad, avgY), new Point(w, avgY));
            }

            void Curve(StreamGeometryContext g, bool stroked)
            {
                for (int i = 1; i < v.Count; i++)
                {
                    Point a = At(i - 1), b = At(i);
                    double mx = (a.X + b.X) / 2;
                    g.BezierTo(new Point(mx, a.Y), new Point(mx, b.Y), b, stroked, true);
                }
            }

            var line = new StreamGeometry();
            using (var g = line.Open()) { g.BeginFigure(At(0), false, false); Curve(g, true); }
            var area = new StreamGeometry();
            using (var g = area.Open())
            {
                g.BeginFigure(new Point(start, h), true, true);
                g.LineTo(At(0), false, false);
                Curve(g, false);
                g.LineTo(new Point(At(v.Count - 1).X, h), false, false);
            }

            var fill = new LinearGradientBrush(
                Color.FromArgb(0x52, Stroke.R, Stroke.G, Stroke.B),
                Color.FromArgb(0x00, Stroke.R, Stroke.G, Stroke.B), 90);

            dc.DrawGeometry(fill, null, area);
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0x28, Stroke.R, Stroke.G, Stroke.B)), 6), line);
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Stroke), 2), line);

            // Ponto atual pulsante sutil na extremidade direita
            Point last = At(v.Count - 1);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x40, Stroke.R, Stroke.G, Stroke.B)), null, last, 5.5, 5.5);
            dc.DrawEllipse(new SolidColorBrush(Stroke), null, last, 2.8, 2.8);

            // Crosshair interativo ao passar o mouse
            if (Interactive && _hoverPos is Point hp && hp.X >= leftPad && hp.X <= w)
            {
                int idx = (int)Math.Round((hp.X - start) / step);
                if (idx >= 0 && idx < v.Count)
                {
                    Point pt = At(idx);
                    dc.DrawLine(CrosshairPen, new Point(pt.X, 0), new Point(pt.X, h));
                    dc.DrawEllipse(TooltipTextBrush, new Pen(new SolidColorBrush(Stroke), 2), pt, 4, 4);

                    int secsAgo = (v.Count - 1 - idx) * Math.Max(1, SecondsPerSample);
                    string label = secsAgo == 0 ? $"{v[idx]:0.0}{Unit} · agora" : $"{v[idx]:0.0}{Unit} · -{secsAgo}s";
                    var ft = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                        LabelTypeface, 11, TooltipTextBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

                    double boxW = ft.Width + 16, boxH = ft.Height + 8;
                    if (w - boxW - 4 < leftPad + 4) { dc.Pop(); return; }
                    double boxX = Math.Clamp(pt.X - boxW / 2, leftPad + 4, w - boxW - 4);
                    double boxY = pt.Y - boxH - 10;
                    if (boxY < 2) boxY = Math.Min(h - boxH - 2, pt.Y + 12);

                    var border = new Pen(new SolidColorBrush(Color.FromArgb(0x88, Stroke.R, Stroke.G, Stroke.B)), 1);
                    dc.DrawRoundedRectangle(TooltipBgBrush, border, new Rect(boxX, boxY, boxW, boxH), 6, 6);
                    dc.DrawText(ft, new Point(boxX + 8, boxY + 4));
                }
            }
        }
        dc.Pop();
    }
}
