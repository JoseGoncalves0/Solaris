using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using Solaris.App.Controls;
using Solaris.App.Services;

static class ThemeTests
{
    static double Contrast(Color a, Color b)
    {
        static double Luminance(Color c)
        {
            static double Channel(byte v)
            {
                double x = v / 255.0;
                return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        }
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    public static void Run(Action<bool, string> check)
    {
        string path = Path.GetTempFileName();
        try
        {
            AccentPreferences.Save(path, "#378bfa");
            check(AccentPreferences.Load(path) == "#378BFA", "cor persistida e recarregada");
            File.WriteAllText(path, "inválido");
            check(AccentPreferences.Load(path) == AccentPreferences.DefaultHex, "preferência inválida usa padrão");
            check(!AccentPreferences.TryNormalize("##123456", out _), "rejeita HEX inválido");
        }
        finally { File.Delete(path); }

        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new Application();
                ThemeService.Apply(AccentPreferences.DefaultHex);
                var chart = new LineChart();
                var bar = new AnimatedBar();
                var ring = new RingGauge();
                var label = new System.Windows.Controls.TextBlock();
                label.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Gold");
                var root = new System.Windows.Controls.StackPanel();
                root.Children.Add(chart);
                root.Children.Add(bar);
                root.Children.Add(ring);
                root.Children.Add(label);
                var window = new Window { Content = root, ShowInTaskbar = false, ShowActivated = false,
                    Opacity = 0, Width = 100, Height = 100, WindowStyle = WindowStyle.ToolWindow };
                app.Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        ThemeService.Apply(AccentPreferences.DefaultHex);
                        window.UpdateLayout();
                        var initial = chart.Stroke;
                        ThemeService.Apply("#378BFA");
                        check(chart.Stroke != initial && chart.Stroke == Color.FromRgb(0x37, 0x8B, 0xFA), "gráfico acompanha tema");
                        check(bar.AccentEnd == chart.Stroke, "barra acompanha tema");
                        check(ring.AccentColor == ThemeService.Gold, "indicador acompanha tema");
                        check(label.Foreground is SolidColorBrush b && b.Color == ThemeService.Gold, "recurso dinâmico acompanha tema");
                        ThemeService.Apply(AccentPreferences.DefaultHex);
                        check(chart.Stroke == initial, "restaura cor padrão");
                        ThemeService.ApplyMode(true);
                        check(ThemeService.IsLight && label.Foreground is SolidColorBrush light &&
                            light.Color == ThemeService.Gold, "tema claro atualiza recursos");
                        var lightText = ((SolidColorBrush)app.Resources["Text"]).Color;
                        var lightBackground = ((SolidColorBrush)app.Resources["Bg"]).Color;
                        check(Contrast(lightText, lightBackground) >= 4.5, "contraste do tema claro");
                        ThemeService.ApplyMode(false);
                        var darkText = ((SolidColorBrush)app.Resources["Text"]).Color;
                        var darkBackground = ((SolidColorBrush)app.Resources["Bg"]).Color;
                        check(!ThemeService.IsLight && Contrast(darkText, darkBackground) >= 4.5, "contraste do tema escuro");
                        var panel = new AdaptivePanel { MaxColumns = 3, MinItemWidth = 200 };
                        for (int i = 0; i < 3; i++) panel.Children.Add(new System.Windows.Controls.Border { Height = 40 });
                        panel.Measure(new Size(450, 200));
                        panel.Arrange(new Rect(0, 0, 450, 80));
                        check(panel.Children[2].RenderSize.Width == 225 && panel.DesiredSize.Height == 80,
                            "grade adapta para duas colunas");
                    }
                    catch (Exception ex) { error = ex; }
                    finally { app.Shutdown(); }
                }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                app.Run(window);
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(30))) throw new TimeoutException("Teste WPF excedeu o tempo limite.");
        if (error != null) throw new InvalidOperationException("Falha no teste WPF.", error);
    }
}
