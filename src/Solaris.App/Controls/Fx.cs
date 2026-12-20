using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Solaris.App.Controls;

/// Animações compartilhadas. Desligáveis em Configurações.
public static class Fx
{
    public static bool Enabled { get; set; } = true;

    public static readonly DependencyProperty LiftProperty = DependencyProperty.RegisterAttached(
        "Lift", typeof(bool), typeof(Fx), new PropertyMetadata(false, OnLift));
    public static void SetLift(DependencyObject o, bool v) => o.SetValue(LiftProperty, v);
    public static bool GetLift(DependencyObject o) => (bool)o.GetValue(LiftProperty);

    static void OnLift(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not FrameworkElement el || e.NewValue is not true) return;
        el.MouseEnter += (_, _) => Move(el, -1);
        el.MouseLeave += (_, _) => Move(el, 0);
    }

    static void Move(FrameworkElement el, double y)
    {
        if (!Enabled)
        {
            if (el.RenderTransform is TranslateTransform existing && !existing.IsFrozen)
                existing.Y = 0;
            return;
        }
        if (el.RenderTransform is not TranslateTransform t || t.IsFrozen)
            el.RenderTransform = t = new TranslateTransform();
        t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, TimeSpan.FromMilliseconds(180))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    public static void FadeIn(UIElement el, int delayMs = 0, int ms = 320)
    {
        el.BeginAnimation(UIElement.OpacityProperty, null);
        el.Opacity = 1;
        if (!Enabled) return;
        var a = new DoubleAnimationUsingKeyFrames();
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        delayMs = Math.Clamp(delayMs, 0, 240);
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delayMs))));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delayMs + ms)),
            new CubicEase { EasingMode = EasingMode.EaseOut }));
        a.FillBehavior = FillBehavior.Stop;
        el.BeginAnimation(UIElement.OpacityProperty, a);
    }

    /// Transição suave de entrada de página (fade + leve deslocamento vertical).
    public static void PageEnter(FrameworkElement el, int ms = 200)
    {
        el.BeginAnimation(UIElement.OpacityProperty, null);
        el.Opacity = 1;
        if (!Enabled)
        {
            if (el.RenderTransform is TranslateTransform reset && !reset.IsFrozen)
            {
                reset.BeginAnimation(TranslateTransform.YProperty, null);
                reset.Y = 0;
            }
            return;
        }

        if (el.RenderTransform is not TranslateTransform t || t.IsFrozen)
            el.RenderTransform = t = new TranslateTransform();

        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };
        var slide = new DoubleAnimation(5, 0, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };
        el.BeginAnimation(UIElement.OpacityProperty, fade);
        t.BeginAnimation(TranslateTransform.YProperty, slide);
    }
}
