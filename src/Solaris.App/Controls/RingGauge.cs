using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Solaris.App.Controls;

/// Indicador circular de 0 a 100%. Muda de dourado para laranja e vermelho conforme o valor.
public sealed class RingGauge : FrameworkElement
{
    static readonly Brush TrackBrush;
    static readonly Brush InnerRingBrush;
    static readonly Brush TextBrush;
    static readonly Brush SubTextBrush;
    static readonly Brush TipCoreBrush;
    static readonly Typeface ValueTypeface;
    static readonly Typeface SubTypeface;

    static RingGauge()
    {
        TrackBrush = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
        TrackBrush.Freeze();
        InnerRingBrush = new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF));
        InnerRingBrush.Freeze();
        TextBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0xF2, 0xEC));
        TextBrush.Freeze();
        SubTextBrush = new SolidColorBrush(Color.FromRgb(0x8A, 0x86, 0x7E));
        SubTextBrush.Freeze();
        TipCoreBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xF4, 0xD9));
        TipCoreBrush.Freeze();
        ValueTypeface = new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        SubTypeface = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    }

    public static readonly DependencyProperty LabelBrushProperty = DependencyProperty.Register(
        "LabelBrush", typeof(Brush), typeof(RingGauge),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
        "Track", typeof(Brush), typeof(RingGauge),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public RingGauge()
    {
        SetResourceReference(AccentColorProperty, "GoldColor");
        SetResourceReference(LabelBrushProperty, "Text");
        SetResourceReference(TrackProperty, "GaugeTrack");
    }

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(RingGauge),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SubLabelProperty = DependencyProperty.Register(
        nameof(SubLabel), typeof(string), typeof(RingGauge),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentColorProperty = DependencyProperty.Register(
        nameof(AccentColor), typeof(Color?), typeof(RingGauge),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public string? SubLabel
    {
        get => (string?)GetValue(SubLabelProperty);
        set => SetValue(SubLabelProperty, value);
    }

    public Color? AccentColor
    {
        get => (Color?)GetValue(AccentColorProperty);
        set => SetValue(AccentColorProperty, value);
    }

    bool _hasValue;

    public void Show(double? value)
    {
        _hasValue = value.HasValue;
        double to = Math.Clamp(value ?? 0, 0, 100);
        if (Fx.Enabled && IsVisible)
            BeginAnimation(ValueProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(580))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        else
        {
            BeginAnimation(ValueProperty, null);
            SetValue(ValueProperty, to);
        }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 24) return;

        double v = Math.Clamp((double)GetValue(ValueProperty), 0, 100);
        double t = Math.Clamp(size * 0.08, 6, 10.5);
        double r = size / 2 - t - 2;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);

        var color = v >= 90 ? Color.FromRgb(0xFF, 0x4D, 0x3D)
                  : v >= 75 ? Color.FromRgb(0xFF, 0x7A, 0x1A)
                  : AccentColor ?? Color.FromRgb(0xF5, 0xB9, 0x42);

        // Trilha de fundo e anel interno de instrumento
        dc.DrawEllipse(null, new Pen((Brush?)GetValue(TrackProperty) ?? TrackBrush, t), c, r, r);

        if (_hasValue && v > 0.4)
        {
            double angle = Math.Min(v, 99.9) / 100 * 2 * Math.PI;
            var from = new Point(c.X, c.Y - r);
            var to = new Point(c.X + r * Math.Sin(angle), c.Y - r * Math.Cos(angle));
            var arc = new StreamGeometry();
            using (var g = arc.Open())
            {
                g.BeginFigure(from, false, false);
                g.ArcTo(to, new Size(r, r), 0, angle > Math.PI, SweepDirection.Clockwise, true, false);
            }
            Pen P(byte a, double width) => new(new SolidColorBrush(Color.FromArgb(a, color.R, color.G, color.B)), width)
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

            dc.DrawGeometry(null, P(0x22, t + 9), arc);
            dc.DrawGeometry(null, P(0xFF, t), arc);
            dc.DrawEllipse(TipCoreBrush, null, to, t * 0.24, t * 0.24);
        }

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        string? sub = SubLabel;
        bool hasSub = !string.IsNullOrWhiteSpace(sub);

        var text = new FormattedText(
            _hasValue ? $"{v:0}%" : "--",
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            ValueTypeface,
            size * (hasSub ? 0.21 : 0.23),
            (Brush?)GetValue(LabelBrushProperty) ?? TextBrush,
            dpi);

        if (hasSub)
        {
            var subText = new FormattedText(
                sub!,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                SubTypeface,
                Math.Max(9.5, size * 0.075),
                (Brush)TryFindResource("Muted") ?? SubTextBrush,
                dpi);
            double totalH = text.Height + subText.Height - 2;
            dc.DrawText(text, new Point(c.X - text.Width / 2, c.Y - totalH / 2 - 2));
            dc.DrawText(subText, new Point(c.X - subText.Width / 2, c.Y - totalH / 2 + text.Height - 3));
        }
        else
        {
            dc.DrawText(text, new Point(c.X - text.Width / 2, c.Y - text.Height / 2));
        }
    }
}
