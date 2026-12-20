using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Solaris.App.Controls;
using Solaris.App.Services;
using Solaris.Hardware;
using Solaris.Optimizations;

namespace Solaris.App.Views;

public partial class BenchmarkView : UserControl
{
    readonly SystemInfo _info;
    readonly MainWindow _window;
    bool _running;
    CancellationTokenSource? _activeCancellation;

    public BenchmarkView(SystemInfo info, MainWindow window)
    {
        _info = info;
        _window = window;
        InitializeComponent();
        RefreshUI();

        bool first = true;
        Loaded += (_, _) =>
        {
            if (!first) return;
            first = false;
            int i = 0;
            foreach (UIElement child in Root.Children) Fx.FadeIn(child, 70 * i++, 300);
        };
    }

    async void OnMeasureBefore(object sender, RoutedEventArgs e) => await RunSnapshotAsync("Antes das otimizações");
    async void OnMeasureAfter(object sender, RoutedEventArgs e) => await RunSnapshotAsync("Depois das otimizações");

    async void OnMeasureMemory(object sender, RoutedEventArgs e) =>
        await RunMeasurementAsync(async ct => new BenchmarkSnapshot
        {
            Id = Guid.NewGuid().ToString("N")[..8], Label = "Benchmark de memória",
            Timestamp = DateTime.Now,
            MemoryDetail = await MemoryDiskBenchmark.RunMemoryAsync(progress: ReportProgress, cancellationToken: ct)
        });

    async void OnMeasureDisk(object sender, RoutedEventArgs e)
    {
        if (_running) return;
        var dialog = new OpenFolderDialog { Title = "Selecione a pasta para o arquivo temporário de 32 MiB", Multiselect = false };
        if (dialog.ShowDialog(_window) != true) return;
        await RunMeasurementAsync(async ct => new BenchmarkSnapshot
        {
            Id = Guid.NewGuid().ToString("N")[..8], Label = "Benchmark de disco",
            Timestamp = DateTime.Now,
            DiskDetail = await MemoryDiskBenchmark.RunDiskAsync(dialog.FolderName, progress: ReportProgress, cancellationToken: ct)
        });
    }

    void ReportProgress(string message) => Dispatcher.BeginInvoke(() => ProgressText.Text = message);
    void OnCancel(object sender, RoutedEventArgs e) => _activeCancellation?.Cancel();

    Task RunSnapshotAsync(string label) =>
        RunMeasurementAsync(ct => BenchmarkService.RunAsync(label, _info, ReportProgress, ct));

    async Task RunMeasurementAsync(Func<CancellationToken, Task<BenchmarkSnapshot>> measure)
    {
        if (_running) return;
        _running = true;
        using var cancellation = new CancellationTokenSource();
        _activeCancellation = cancellation;
        bool windowClosed = false;
        void OnWindowClosed(object? sender, EventArgs e)
        {
            windowClosed = true;
            cancellation.Cancel();
        }
        _window.Closed += OnWindowClosed;
        BtnBefore.IsEnabled = BtnAfter.IsEnabled = BtnMemory.IsEnabled = BtnDisk.IsEnabled = false;
        ProgressCard.Visibility = Visibility.Visible;

        try
        {
            var snap = await measure(cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            BenchmarkService.SaveSnapshot(AppPaths.Data, snap);
            _window.ShowToast($"Medição '{snap.Label}' salva.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            if (!windowClosed) _window.ShowToast("Medição cancelada.");
        }
        catch (Exception ex)
        {
            if (!windowClosed) _window.ShowToast("Erro durante benchmark: " + ex.Message, isError: true);
        }
        finally
        {
            _window.Closed -= OnWindowClosed;
            _activeCancellation = null;
            _running = false;
            if (!windowClosed)
            {
                ProgressCard.Visibility = Visibility.Collapsed;
                BtnBefore.IsEnabled = BtnAfter.IsEnabled = BtnMemory.IsEnabled = BtnDisk.IsEnabled = true;
                RefreshUI();
            }
        }
    }

    void RefreshUI()
    {
        var snaps = BenchmarkService.LoadSnapshots(AppPaths.Data);
        var before = snaps.FirstOrDefault(s => s.Label.StartsWith("Antes", StringComparison.OrdinalIgnoreCase));
        var after = snaps.FirstOrDefault(s => s.Label.StartsWith("Depois", StringComparison.OrdinalIgnoreCase));

        CompareRows.Children.Clear();
        if (before == null && after == null)
        {
            CompareSubtitle.Text = "Nenhuma medição registrada ainda";
            CompareRows.Children.Add(new TextBlock
            {
                Text = "Clique em 'Medir ANTES' antes de aplicar otimizações e em 'Medir DEPOIS' após aplicá-las para comparar os números reais.",
                Style = (Style)FindResource("Body"),
            });
        }
        else
        {
            CompareSubtitle.Text = before != null && after != null
                ? $"Antes ({before.Timestamp:dd/MM HH:mm}) vs Depois ({after.Timestamp:dd/MM HH:mm})"
                : "Medição única registrada (faça a segunda para comparar)";

            AddCompareRow("Uso médio de CPU (amostragem real)",
                FormatOpt(before?.CpuAvgPercent, "%"),
                FormatOpt(after?.CpuAvgPercent, "%"),
                Delta(before?.CpuAvgPercent, after?.CpuAvgPercent, "%", lowerIsBetter: true));

            AddCompareRow("Teste de processamento CPU (menor = melhor)",
                before != null ? $"{before.CpuComputeScoreMs:0.0} ms" : "--",
                after != null ? $"{after.CpuComputeScoreMs:0.0} ms" : "--",
                Delta(before?.CpuComputeScoreMs, after?.CpuComputeScoreMs, " ms", lowerIsBetter: true));

            AddCompareRow("Memória RAM utilizada",
                before?.RamUsedGb is double bu ? $"{bu:0.00} GB ({before.RamPercent:0}%)" : "--",
                after?.RamUsedGb is double au ? $"{au:0.00} GB ({after.RamPercent:0}%)" : "--",
                Delta(before?.RamUsedGb, after?.RamUsedGb, " GB", lowerIsBetter: true));

            AddCompareRow("Taxa de transferência de RAM (maior = melhor)",
                before != null ? $"{before.RamBandwidthMBps:0} MB/s" : "--",
                after != null ? $"{after.RamBandwidthMBps:0} MB/s" : "--",
                Delta(before?.RamBandwidthMBps, after?.RamBandwidthMBps, " MB/s", lowerIsBetter: false));

            AddCompareRow("GPU (carga / temperatura / clock)",
                FormatGpu(before),
                FormatGpu(after),
                "—");

            AddCompareRow("Tempo de inicialização do Windows",
                before != null ? (before.BootDurationSeconds is double bb ? $"{bb:0.0} s" : "Não disponível") : "--",
                after != null ? (after.BootDurationSeconds is double ab ? $"{ab:0.0} s" : "Não disponível") : "--",
                Delta(before?.BootDurationSeconds, after?.BootDurationSeconds, " s", lowerIsBetter: true));

            AddCompareRow("Latência média de rede (1.1.1.1)",
                FormatOpt(before?.NetworkPingAvgMs, " ms"),
                FormatOpt(after?.NetworkPingAvgMs, " ms"),
                Delta(before?.NetworkPingAvgMs, after?.NetworkPingAvgMs, " ms", lowerIsBetter: true));

            AddCompareRow("Jitter de rede",
                FormatOpt(before?.NetworkJitterMs, " ms"),
                FormatOpt(after?.NetworkJitterMs, " ms"),
                Delta(before?.NetworkJitterMs, after?.NetworkJitterMs, " ms", lowerIsBetter: true));
        }

        HistoryList.Children.Clear();
        if (snaps.Count == 0)
        {
            HistoryList.Children.Add(new TextBlock { Text = "Sem histórico de medições.", Style = (Style)FindResource("Label") });
            return;
        }
        foreach (var s in snaps.Take(10))
        {
            var box = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 0, 0, 8) };
            var dock = new DockPanel();
            var right = new TextBlock
            {
                Text = s.Timestamp.ToString("dd/MM/yyyy HH:mm:ss"),
                FontSize = 11.5,
                Foreground = (Brush)FindResource("Muted"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(right, Dock.Right);
            dock.Children.Add(right);

            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = s.Label, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Text") });
            left.Children.Add(new TextBlock
            {
                Text = FormatHistory(s),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)FindResource("TextSecondary"),
                Margin = new Thickness(0, 3, 0, 0),
            });
            dock.Children.Add(left);
            box.Child = dock;
            HistoryList.Children.Add(box);
        }
    }

    static string FormatHistory(BenchmarkSnapshot s) => (s.MemoryDetail, s.DiskDetail) switch
    {
        (not null, _) => $"Latência: {s.MemoryDetail.LatencyNs:0.0} ns · Leitura: {s.MemoryDetail.ReadGBps:0.00} GB/s · Cópia: {s.MemoryDetail.CopyGBps:0.00} GB/s",
        (_, not null) => $"Leitura: {s.DiskDetail.ReadMBps:0.0} MB/s · Escrita: {s.DiskDetail.WriteMBps:0.0} MB/s · {s.DiskDetail.RandomReadIops:0} IOPS · {s.DiskDetail.RandomReadLatencyUs:0} µs",
        _ => $"CPU: {FormatOpt(s.CpuAvgPercent, "%")} ({s.CpuComputeScoreMs:0} ms) · RAM: {FormatOpt(s.RamUsedGb, " GB")} ({s.RamBandwidthMBps:0} MB/s) · Ping: {FormatOpt(s.NetworkPingAvgMs, " ms")}"
    };

    static string FormatOpt(double? val, string unit) => val is double v ? $"{v:0.#}{unit}" : "Não disponível";

    static string FormatGpu(BenchmarkSnapshot? s)
    {
        if (s == null) return "--";
        if (s.GpuLoad == null && s.GpuTemp == null && s.GpuClock == null) return "Não disponível";
        return $"{s.GpuLoad ?? "--"} · {s.GpuTemp ?? "--"} · {s.GpuClock ?? "--"}";
    }

    (string Text, string ColorKey) Delta(double? before, double? after, string unit, bool lowerIsBetter)
    {
        if (before is not double b || after is not double a) return ("—", "Muted");
        double diff = a - b;
        if (Math.Abs(diff) < 0.05) return ("Sem alteração", "Muted");
        string sign = diff > 0 ? "+" : "";
        bool improved = lowerIsBetter ? diff < 0 : diff > 0;
        return ($"{sign}{diff:0.#}{unit}", improved ? "Ok" : "Orange");
    }

    void AddCompareRow(string metric, string beforeVal, string afterVal, string deltaText) =>
        AddCompareRow(metric, beforeVal, afterVal, (deltaText, "Muted"));

    void AddCompareRow(string metric, string beforeVal, string afterVal, (string Text, string ColorKey) delta)
    {
        var box = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 0, 0, 8) };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.2, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var m = new TextBlock { Text = metric, FontSize = 13, Foreground = (Brush)FindResource("Text"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var b = new TextBlock { Text = "Antes: " + beforeVal, FontSize = 12.5, Foreground = (Brush)FindResource("TextSecondary"), VerticalAlignment = VerticalAlignment.Center };
        var a = new TextBlock { Text = "Depois: " + afterVal, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Text"), VerticalAlignment = VerticalAlignment.Center };
        var d = new TextBlock { Text = delta.Text, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource(delta.ColorKey), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

        Grid.SetColumn(b, 1);
        Grid.SetColumn(a, 2);
        Grid.SetColumn(d, 3);
        grid.Children.Add(m);
        grid.Children.Add(b);
        grid.Children.Add(a);
        grid.Children.Add(d);
        box.Child = grid;
        CompareRows.Children.Add(box);
    }
}
