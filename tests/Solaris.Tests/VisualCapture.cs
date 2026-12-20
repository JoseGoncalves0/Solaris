using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Solaris.App.Controls;
using Solaris.App.Services;
using Solaris.App.Views;
using Solaris.Hardware;

static class VisualCapture
{
    public static void Run(string output)
    {
        Directory.CreateDirectory(output);
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new Solaris.App.App();
                app.InitializeComponent();
                Fx.Enabled = false;
                ThemeService.Apply(AccentPreferences.DefaultHex, false);
                var window = new Solaris.App.MainWindow();
                var info = SystemInfo.Read();
                var dashboard = new DashboardView(info, () => { }, () => { });
                var monitoring = new MonitoringView();
                ((TextBlock)dashboard.FindName("Greeting")).Text = "VISÃO GERAL";
                ((TextBlock)dashboard.FindName("PcName")).Text = "Computador local";
                ((UIElement)window.FindName("Splash")).Visibility = Visibility.Collapsed;
                ((UIElement)window.FindName("Indicator")).Visibility = Visibility.Collapsed;
                var host = (ContentControl)window.FindName("Host");
                var root = (Border)window.FindName("RootFrame");
                var section = (TextBlock)window.FindName("HeaderSection");
                var headerStats = (TextBlock)window.FindName("HeaderStats");
                var reader = new MetricsReader();
                for (int i = 0; i < 12; i++)
                {
                    var sample = reader.Read();
                    dashboard.Update(sample);
                    monitoring.Update(sample);
                    headerStats.Text = $"CPU {sample.CpuPercent:0}%  ·  RAM {sample.RamPercent:0}%";
                    if (i < 11) Thread.Sleep(1000);
                }
                void Capture(UserControl page, string navName, string title, string filename)
                {
                    ((RadioButton)window.FindName(navName)).IsChecked = true;
                    section.Text = title;
                    host.Content = page;
                    root.Measure(new Size(1440, 900));
                    root.Arrange(new Rect(0, 0, 1440, 900));
                    root.UpdateLayout();
                    var bitmap = new RenderTargetBitmap(1440, 900, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(root);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var stream = File.Create(Path.Combine(output, filename));
                    encoder.Save(stream);
                }
                Capture(dashboard, "NavDashboard", "Dashboard", "dashboard.png");
                Capture(monitoring, "NavMonitoring", "Monitoramento", "monitoring.png");
                Capture(new BenchmarkView(info, window), "NavBenchmark", "Benchmark", "benchmark.png");
                app.Shutdown();
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TimeSpan.FromMinutes(2))) throw new TimeoutException("Capturas excederam o prazo.");
        if (failure != null) throw new InvalidOperationException("Falha ao renderizar capturas.", failure);
    }
}
