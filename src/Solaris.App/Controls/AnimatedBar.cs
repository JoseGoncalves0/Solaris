using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Solaris.App.Controls;

/// Barra de progresso horizontal suavizada com gradiente solar configurável.
public sealed class AnimatedBar : FrameworkElement
{
    static readonly Brush TrackBrush;

    static AnimatedBar()
    {
        TrackBrush = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
        TrackBrush.Freeze();
    }

    public AnimatedBar()
    {
        SetResourceReference(AccentStartProperty, "GoldColor");
        SetResourceReference(AccentEndProperty, "AccentColor");
    }

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(AnimatedBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentStartProperty = DependencyProperty.Register(
        nameof(AccentStart), typeof(Color), typeof(AnimatedBar),
        new FrameworkPropertyMetadata(Color.FromRgb(0xF5, 0xB9, 0x42), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentEndProperty = DependencyProperty.Register(
        nameof(AccentEnd), typeof(Color), typeof(AnimatedBar),
        new FrameworkPropertyMetadata(Color.FromRgb(0xFF, 0x7A, 0x1A), FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public Color AccentStart
    {
        get => (Color)GetValue(AccentStartProperty);
        set => SetValue(AccentStartProperty, value);
    }

    public Color AccentEnd
    {
        get => (Color)GetValue(AccentEndProperty);
        set => SetValue(AccentEndProperty, value);
    }

    public bool AutoWarningColors { get; set; }

    public void Show(double? percent)
    {
        double to = Math.Clamp(percent ?? 0, 0, 100);
        if (Fx.Enabled && IsVisible)
        {
            BeginAnimation(ValueProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(500))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }
        else
        {
            BeginAnimation(ValueProperty, null);
            SetValue(ValueProperty, to);
        }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        double r = h / 2;
        dc.DrawRoundedRectangle(TrackBrush, null, new Rect(0, 0, w, h), r, r);

        double v = Math.Clamp((double)GetValue(ValueProperty), 0, 100);
        if (v <= 0.2) return;

        double fillW = Math.Max(h, w * v / 100.0);
        Color start = AccentStart;
        Color end = AccentEnd;

        if (AutoWarningColors)
        {
            if (v >= 90)
            {
                start = Color.FromRgb(0xFF, 0x6B, 0x57);
                end = Color.FromRgb(0xFF, 0x3B, 0x30);
            }
            else if (v >= 75)
            {
                start = Color.FromRgb(0xFF, 0x9F, 0x43);
                end = Color.FromRgb(0xFF, 0x6A, 0x00);
            }
        }

        var fill = new LinearGradientBrush(start, end, 0);
        dc.DrawRoundedRectangle(fill, null, new Rect(0, 0, fillW, h), r, r);
    }
}
