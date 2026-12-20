using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Solaris.App.Controls;
using Solaris.Hardware;
using Solaris.App.Services;
using Solaris.Optimizations;
using System.Linq;
using System.IO;

namespace Solaris.App.Views;

public partial class DashboardView : UserControl
{
    readonly Action _openOptimizer;
    readonly Action _openMonitoring;
    int _highCpuSeconds;

    public DashboardView(SystemInfo info, Action openOptimizer, Action openMonitoring)
    {
        _openOptimizer = openOptimizer;
        _openMonitoring = openMonitoring;
        InitializeComponent();

        int h = DateTime.Now.Hour;
        string salutation = h < 12 ? "BOM DIA" : h < 18 ? "BOA TARDE" : "BOA NOITE";
        Greeting.Text = $"{salutation}, {Environment.UserName.ToUpperInvariant()}";

        PcName.Text = info.ComputerName;
        PcBadge.Text = info.OsArch;
        OsName.Text = $"{info.OsName}  ·  {info.OsBuild}";
        CpuName.Text = info.CpuName;
        Gpu.Text = info.Gpus;

        CoresSummary.Text = $"{info.Cores} núcleos / {info.Threads} threads";
        ClockSummary.Text = info.CpuBaseClock;
        BoardSummary.Text = FormatBoard(info.BoardMaker, info.BoardModel);
        BiosSummary.Text = $"{info.BiosVersion} · {info.OsArch}";

        RamChart.SetResourceReference(LineChart.StrokeProperty, "GoldColor");

        bool first = true;
        Loaded += (_, _) =>
        {
            if (!first) return;
            first = false;
            int i = 0;
            foreach (UIElement child in Root.Children) Fx.FadeIn(child, 85 * i++, 380);
        };
    }

    static string FormatBoard(string maker, string model)
    {
        bool hasMaker = !string.IsNullOrWhiteSpace(maker) && maker != SystemInfo.NA;
        bool hasModel = !string.IsNullOrWhiteSpace(model) && model != SystemInfo.NA;
        if (hasMaker && hasModel) return $"{maker} {model}";
        return hasMaker ? maker : hasModel ? model : SystemInfo.NA;
    }

    void OnOptimize(object sender, RoutedEventArgs e) => _openOptimizer();
    void OnMonitoring(object sender, RoutedEventArgs e) => _openMonitoring();

    public void UpdateTelemetry(HardwareSnapshot snapshot)
    {
        string Format(SensorReading? value) => value == null ? "Indisponível" : $"{value.Value:0.#} {value.Unit}";
        var cpu = SensorSelection.Find(snapshot.Sensors, TelemetryGroup.Cpu, TelemetryKind.Temperature, "Package", "Tctl/Tdie", "Tdie");
        var gpu = SensorSelection.Find(snapshot.Sensors, TelemetryGroup.Gpu, TelemetryKind.Temperature, "GPU Core", "GPU Temperature");
        var load = SensorSelection.FindNamed(snapshot.Sensors, TelemetryGroup.Gpu, TelemetryKind.Load, "GPU Core", "GPU Load", "Uso GPU", "D3D 3D");
        string? id = gpu?.HardwareId ?? load?.HardwareId;
        double? free = id == null ? null : SensorSelection.AvailableMemoryMb(snapshot.Sensors, id);
        CpuTempValue.Text = Format(cpu);
        GpuTempValue.Text = Format(gpu);
        GpuLoadValue.Text = Format(load);
        VramValue.Text = free is double mb ? $"VRAM disponível · {mb:0} MB" : "VRAM disponível · Indisponível";
    }

    public void RefreshHighlights()
    {
        BenchmarkSnapshot? last;
        try { last = BenchmarkService.LoadSnapshots(AppPaths.Data).FirstOrDefault(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LatestBenchmark.Text = "Histórico de benchmarks indisponível.";
            return;
        }
        if (last == null) { LatestBenchmark.Text = "Nenhum benchmark salvo."; return; }
        string detail = last.MemoryDetail is { } memory ? $"Latência RAM {memory.LatencyNs:0.0} ns" :
            last.DiskDetail is { } disk ? $"Leitura {disk.ReadMBps:0.0} MB/s" : $"CPU {last.CpuComputeScoreMs:0.0} ms";
        LatestBenchmark.Text = $"{last.Label} · {last.Timestamp:dd/MM/yyyy HH:mm} · {detail}";
    }

    public void Update(Sample s)
    {
        UptimeHeader.Text = s.Uptime.Days > 0
            ? $"{s.Uptime.Days}d {s.Uptime.Hours:00}h {s.Uptime.Minutes:00}m"
            : $"{s.Uptime.Hours:00}h {s.Uptime.Minutes:00}m {s.Uptime.Seconds:00}s";

        CpuRing.Show(s.CpuPercent);
        CpuBar.Show(s.CpuPercent);
        CpuChart.Push(s.CpuPercent);
        CpuBadge.Text = s.CpuPercent is double cp ? $"{cp:0}%" : "--%";

        RamRing.Show(s.RamPercent);
        RamBar.Show(s.RamPercent);
        RamChart.Push(s.RamPercent);
        RamBadge.Text = s.RamUsedGb is double ru ? $"{ru:0.0} GB" : "-- GB";
        RamDetail.Text = s.RamTotalGb is double t ? $"{s.RamUsedGb:0.0} GB em uso de {t:0.0} GB" : SystemInfo.NA;

        DiskLabel.Text = $"DISCO ({s.DiskName.TrimEnd('\\')})";
        double? freePct = null;
        if (s.DiskFreeGb is double f && s.DiskTotalGb is double total && total > 0)
        {
            freePct = 100 * f / total;
            double usedPct = 100 - freePct.Value;
            double usedGb = total - f;
            DiskDetail.Text = $"{f:0} GB livres de {total:0} GB";
            DiskUsedText.Text = $"{usedGb:0} GB";
            DiskFreeText.Text = $"{f:0} GB";
            DiskBadge.Text = $"{freePct:0}% livre";
            DiskRing.Show(usedPct);
            DiskBar.Show(usedPct);
        }
        else
        {
            DiskDetail.Text = SystemInfo.NA;
            DiskUsedText.Text = "--";
            DiskFreeText.Text = "--";
            DiskBadge.Text = "--%";
            DiskRing.Show(null);
            DiskBar.Show(null);
        }

        _highCpuSeconds = s.CpuPercent > 90 ? _highCpuSeconds + 1 : 0;
        var warnings = new List<string>();
        if (_highCpuSeconds >= 30) warnings.Add("CPU acima de 90% há mais de 30 s");
        if (s.RamPercent > 90) warnings.Add("memória RAM quase cheia");
        if (freePct < 10) warnings.Add("pouco espaço no disco do sistema");

        string key, text, pill;
        if (warnings.Count > 0)
        {
            key = "Orange";
            pill = "ATENÇÃO";
            text = "Atenção: " + string.Join(" · ", warnings);
        }
        else if (s.CpuPercent is null || s.RamPercent is null || freePct is null)
        {
            key = "Muted";
            pill = "PARCIAL";
            text = "Dados incompletos para avaliar o sistema";
        }
        else
        {
            key = "Ok";
            pill = "ESTÁVEL";
            text = "Sistema estável — nenhum alerta de CPU, RAM ou disco";
        }

        Status.Text = text;
        StatusPillText.Text = pill;
        var brush = (Brush)FindResource(key);
        Dot.Fill = Halo.Fill = StatusPillText.Foreground = brush;
    }
}
