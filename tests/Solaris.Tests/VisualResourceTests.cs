using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Solaris.App.Services;
using Solaris.App.Views;
using Solaris.Hardware;

static class VisualResourceTests
{
    public static void Run(Action<bool, string> check)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                // Initialize resources without starting the application or its background services.
                var app = new Solaris.App.App();
                app.InitializeComponent();

                ThemeService.Apply(AccentPreferences.DefaultHex, false);
                var window = new Solaris.App.MainWindow();
                var info = new SystemInfo();
                var pages = new System.Windows.Controls.UserControl[]
                {
                    new DashboardView(info, () => { }, () => { }),
                    new MonitoringView(),
                    new HardwareView(info, window),
                    new DriverCenterView(),
                    new BenchmarkView(info, window),
                    new ToolsView(window),
                    new SettingsView(window)
                };
                foreach (bool light in new[] { false, true })
                {
                    ThemeService.ApplyMode(light);
                    foreach (var page in pages)
                    {
                        page.Measure(new Size(900, double.PositiveInfinity));
                        page.Arrange(new Rect(0, 0, 900, page.DesiredSize.Height));
                        check(double.IsFinite(page.DesiredSize.Height),
                            $"{page.GetType().Name} organiza no tema {(light ? "claro" : "escuro")}");
                    }
                }
                app.Shutdown();
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(30))) throw new TimeoutException("Teste visual excedeu o prazo.");
        if (failure != null) throw new InvalidOperationException("Falha ao carregar recursos visuais.", failure);
    }
}
