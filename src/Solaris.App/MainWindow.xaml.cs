using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Solaris.App.Controls;
using Solaris.App.Services;
using Solaris.App.Views;
using Solaris.Hardware;
using Solaris.Optimizations;

namespace Solaris.App;

public partial class MainWindow : Window
{
    readonly MetricsReader _reader = new();
    HardwareTelemetryMonitor? _telemetry;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3.2) };
    DashboardView? _dashboard;
    MonitoringView? _monitoring;
    HardwareView? _hardware;
    DriverCenterView? _driverCenter;
    BenchmarkView? _benchmark;
    OptimizationView? _optimization;
    ToolsView? _tools;
    SettingsView? _settings;
    TaskCompletionSource<bool>? _dialog;
    bool _askedRestorePoint;

    /// Verdadeiro enquanto uma otimização está em andamento (impede fechar no meio).
    public bool Busy { get; set; }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int dark = ThemeService.IsLight ? 0 : 1;
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
            int round = 2; // DWMWCP_ROUND no Windows 11 (ignorado no Windows 10)
            DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
        };
        StateChanged += (_, _) => UpdateWindowStateVisuals();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && DialogLayer.Visibility == Visibility.Visible && DialogCancel.Visibility == Visibility.Visible)
                CloseDialog(false);
        };
        _toastTimer.Tick += (_, _) => HideToast();
        Loaded += async (_, _) => await StartAsync();
        Closed += (_, _) =>
        {
            _timer.Stop();
            _toastTimer.Stop();
            _telemetry?.Dispose();
        };
    }

    void UpdateWindowStateVisuals()
    {
        bool max = WindowState == WindowState.Maximized;
        RootFrame.Margin = max ? new Thickness(7) : new Thickness(0);
        RootFrame.BorderThickness = max ? new Thickness(0) : new Thickness(1);
        MaxRestoreIcon.Text = max ? "\uE923" : "\uE922";
    }

    async Task StartAsync()
    {
        try
        {
            AppSettings.Load();
            if (Fx.Enabled) AnimateSplash();
            var minimum = Task.Delay(Fx.Enabled ? 1300 : 0);
            var info = await Task.Run(() => SystemInfo.Read());

            _dashboard = new DashboardView(info, () => NavOptimization.IsChecked = true, () => NavMonitoring.IsChecked = true);
            _monitoring = new MonitoringView();
            _telemetry = new HardwareTelemetryMonitor(NvidiaTelemetryAdapter.Read);
            _telemetry.Sampled += snapshot =>
            {
                if (!Dispatcher.HasShutdownStarted)
                    Dispatcher.BeginInvoke(() =>
                    {
                        _monitoring?.UpdateTelemetry(snapshot);
                        _dashboard?.UpdateTelemetry(snapshot);
                        _optimization?.UpdateProfileTelemetry(snapshot);
                    });
            };
            _telemetry.Start();
            _hardware = new HardwareView(info, this);
            _driverCenter = new DriverCenterView();
            _benchmark = new BenchmarkView(info, this);
            _optimization = new OptimizationView(this, info);
            _tools = new ToolsView(this);
            _settings = new SettingsView(this);

            _timer.Tick += (_, _) => Tick();
            Tick();
            _timer.Start();
            await minimum;

            NavDashboard.IsChecked = true;
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(Fx.Enabled ? 420 : 1));
            fade.Completed += async (_, _) =>
            {
                Splash.Visibility = Visibility.Collapsed;
                await PromptRestorePointAsync();
            };
            Splash.BeginAnimation(OpacityProperty, fade);
        }
        catch (Exception ex)
        {
            MessageBox.Show("O SOLARIS não conseguiu iniciar:\n\n" + ex, "SOLARIS");
            Close();
        }
    }

    async Task PromptRestorePointAsync()
    {
        if (_askedRestorePoint) return;
        _askedRestorePoint = true;

        var body = new StackPanel();
        var iconRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        var badge = new Border { Style = (Style)FindResource("IconBadge"), Width = 36, Height = 36, Margin = new Thickness(0, 0, 12, 0) };
        badge.Child = new TextBlock
        {
            Text = "\uE7A7",
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 16,
            Foreground = (Brush)FindResource("Gold"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        iconRow.Children.Add(badge);
        iconRow.Children.Add(new TextBlock
        {
            Text = "Proteção adicional antes de otimizar",
            FontSize = 14.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("Text"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        body.Children.Add(iconRow);

        body.Children.Add(new TextBlock
        {
            Text = "Deseja criar um ponto de restauração do Windows agora? Ele será salvo como:\n\n" +
                   $"SOLARIS - Antes das otimizações - {DateTime.Now:dd/MM/yyyy HH:mm}\n\n" +
                   "Isso adiciona uma camada extra de recuperação do sistema além dos backups individuais que o SOLARIS já cria para cada ajuste.",
            Style = (Style)FindResource("Body"),
        });

        // Troca temporariamente o texto do botão Cancelar para "Agora não"
        string prevCancel = DialogCancel.Content?.ToString() ?? "Cancelar";
        DialogCancel.Content = "Agora não";
        bool create = await ShowDialogAsync("Ponto de restauração do Windows", body, "Criar ponto de restauração", true);
        DialogCancel.Content = prevCancel;

        if (!create) return;

        var waitPanel = new StackPanel();
        waitPanel.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 6, Margin = new Thickness(0, 6, 0, 12) });
        waitPanel.Children.Add(new TextBlock
        {
            Text = "Verificando a Proteção do Sistema e criando o ponto de restauração no Windows...",
            Style = (Style)FindResource("Body"),
        });
        _ = ShowDialogAsync("Criando ponto de restauração", waitPanel, null, false);

        var engine = new Engine(Path.Combine(AppPaths.Data, "historico"));
        var result = await RestorePointService.CreateAsync(engine);
        CloseDialog(result.Success);

        var resultText = new TextBlock { Text = result.Message, Style = (Style)FindResource("Body") };
        await ShowDialogAsync(
            result.Success ? "Ponto de restauração criado" : "Ponto de restauração não criado",
            resultText, "Fechar", false);
    }

    void AnimateSplash()
    {
        var spin = new RotateTransform();
        SplashRays.RenderTransform = spin;
        spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 90, TimeSpan.FromSeconds(2.5)));
        var scale = new ScaleTransform();
        SplashGlow.RenderTransform = scale;
        var pulse = new DoubleAnimation(0.85, 1.12, TimeSpan.FromSeconds(1)) { AutoReverse = true, EasingFunction = new SineEase() };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
    }

    void Tick()
    {
        var s = _reader.Read();
        _dashboard?.Update(s);
        _monitoring?.Update(s);
        _hardware?.Update(s);

        string cpu = s.CpuPercent is double c ? $"{c:0}%" : "--";
        string ram = s.RamPercent is double r ? $"{r:0}%" : "--";
        HeaderStats.Text = $"CPU {cpu}  ·  RAM {ram}";
        SideUptime.Text = s.Uptime.Days > 0
            ? $"{s.Uptime.Days}d {s.Uptime.Hours}h"
            : $"{s.Uptime.Hours:00}:{s.Uptime.Minutes:00}";
    }

    void OnNavigate(object sender, RoutedEventArgs e)
    {
        UserControl? page =
            sender == NavOptimization ? _optimization :
            sender == NavMonitoring ? _monitoring :
            sender == NavHardware ? _hardware :
            sender == NavDriverCenter ? _driverCenter :
            sender == NavBenchmark ? _benchmark :
            sender == NavTools ? _tools :
            sender == NavSettings ? _settings : _dashboard;
        if (page == null) return;

        Host.Content = page;
        if (page == _dashboard) _dashboard?.RefreshHighlights();
        Scroller.ScrollToTop();
        Fx.PageEnter(page);

        var nav = (RadioButton)sender;
        HeaderSection.Text = nav.Content?.ToString() ?? "SOLARIS";
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => MoveIndicatorTo(nav));
    }

    void MoveIndicatorTo(RadioButton nav)
    {
        if (nav.ActualHeight <= 0) return;
        var topLeft = nav.TranslatePoint(new Point(0, 0), NavContainer);
        double targetY = topLeft.Y + (nav.ActualHeight - Indicator.ActualHeight) / 2.0;

        if (Fx.Enabled)
        {
            IndicatorMove.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(targetY, TimeSpan.FromMilliseconds(260))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
        else
        {
            IndicatorMove.BeginAnimation(TranslateTransform.YProperty, null);
            IndicatorMove.Y = targetY;
        }
    }

    public void PlayThemeTransition()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            int dark = ThemeService.IsLight ? 0 : 1;
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
        }
        if (Host.Content is FrameworkElement page) Fx.PageEnter(page, 160);
    }

    public void ShowToast(string message, bool isError = false)
    {
        _toastTimer.Stop();
        ToastText.Text = message;
        ToastIcon.Text = isError ? "!" : "✓";
        var brush = (Brush)FindResource(isError ? "Orange" : "Ok");
        ToastIcon.Foreground = brush;
        ToastBadge.Background = new SolidColorBrush(isError
            ? Color.FromArgb(0x28, 0xFF, 0x7A, 0x1A)
            : Color.FromArgb(0x24, 0x3D, 0xD6, 0x8C));
        ToastBox.BorderBrush = new SolidColorBrush(isError
            ? Color.FromArgb(0x66, 0xFF, 0x7A, 0x1A)
            : Color.FromArgb(0x55, 0x3D, 0xD6, 0x8C));

        ToastBox.Visibility = Visibility.Visible;
        if (Fx.Enabled)
        {
            ToastBox.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
            ToastMove.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(220))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
        else
        {
            ToastBox.Opacity = 1;
            ToastMove.Y = 0;
        }
        _toastTimer.Start();
    }

    void HideToast()
    {
        _toastTimer.Stop();
        if (!Fx.Enabled)
        {
            ToastBox.Visibility = Visibility.Collapsed;
            return;
        }
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) => ToastBox.Visibility = Visibility.Collapsed;
        ToastBox.BeginAnimation(OpacityProperty, fade);
    }

    /// Mostra um diálogo. okText null = sem botões (progresso em andamento).
    public Task<bool> ShowDialogAsync(string title, UIElement body, string? okText, bool canCancel)
    {
        _dialog?.TrySetResult(false);
        _dialog = new TaskCompletionSource<bool>();
        DialogTitle.Text = title;
        DialogBody.Content = body;
        DialogOk.Content = okText ?? "";
        DialogOk.Visibility = okText == null ? Visibility.Collapsed : Visibility.Visible;
        DialogCancel.Visibility = canCancel ? Visibility.Visible : Visibility.Collapsed;
        Shell.IsEnabled = false;
        DialogLayer.Visibility = Visibility.Visible;
        Fx.FadeIn(DialogLayer, 0, 180);
        return _dialog.Task;
    }

    public void CloseDialog(bool result = false)
    {
        DialogLayer.Visibility = Visibility.Collapsed;
        DialogBody.Content = null;
        Shell.IsEnabled = true;
        var d = _dialog;
        _dialog = null;
        d?.TrySetResult(result);
    }

    void OnDialogOk(object sender, RoutedEventArgs e) => CloseDialog(true);
    void OnDialogCancel(object sender, RoutedEventArgs e) => CloseDialog(false);
    void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void OnMaxRestore(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void OnClose(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (Busy)
        {
            e.Cancel = true;
            MessageBox.Show("Uma otimização está em andamento. Espere ela terminar para fechar o SOLARIS.", "SOLARIS");
        }
        base.OnClosing(e);
    }
}
