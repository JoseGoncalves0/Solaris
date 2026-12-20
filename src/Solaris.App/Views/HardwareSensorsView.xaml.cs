using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Solaris.Hardware;

namespace Solaris.App.Views;

public partial class HardwareSensorsView : UserControl
{
    sealed record HistoryRow(string Time, string Cpu, string Gpu, string Load);
    readonly List<HistoryRow> _history = new();
    HardwareSnapshot? _last;
    double _cpuLimit = 85, _gpuLimit = 85;
    bool _limitsValid = true;

    public HardwareSensorsView() => InitializeComponent();

    public void SetRange(int seconds)
    {
        CpuTempChart.SetSeconds(seconds);
        GpuTempChart.SetSeconds(seconds);
        GpuLoadChart.SetSeconds(seconds);
    }

    static string Format(SensorReading? s) => s == null ? "Indisponível" : $"{s.Value:0.#} {s.Unit}";

    public void Update(HardwareSnapshot snapshot)
    {
        _last = snapshot;
        var sensors = snapshot.Sensors;
        var cpu = SensorSelection.Find(sensors, TelemetryGroup.Cpu, TelemetryKind.Temperature, "Package", "Tctl/Tdie", "Tdie");
        var gpu = SensorSelection.Find(sensors, TelemetryGroup.Gpu, TelemetryKind.Temperature, "GPU Core", "GPU Temperature");
        var initialLoad = SensorSelection.FindNamed(sensors, TelemetryGroup.Gpu, TelemetryKind.Load, "GPU Core", "GPU Load", "Uso GPU", "D3D 3D");
        string? gpuId = gpu?.HardwareId ?? initialLoad?.HardwareId;
        var gpuSensors = gpuId == null ? Array.Empty<SensorReading>() : sensors.Where(s => s.HardwareId == gpuId).ToArray();
        var load = SensorSelection.FindNamed(gpuSensors, TelemetryGroup.Gpu, TelemetryKind.Load, "GPU Core", "GPU Load", "Uso GPU", "D3D 3D");
        var clockGpu = SensorSelection.FindNamed(gpuSensors, TelemetryGroup.Gpu, TelemetryKind.Clock, "GPU Core", "Graphics", "gráfico");
        var powerGpu = SensorSelection.Find(gpuSensors, TelemetryGroup.Gpu, TelemetryKind.Power, "Package", "GPU");
        var powerCpu = SensorSelection.Find(sensors, TelemetryGroup.Cpu, TelemetryKind.Power, "Package");
        var cpuClocks = sensors.Where(s => s.Group == TelemetryGroup.Cpu && s.Kind == TelemetryKind.Clock &&
            s.Name.Contains("Core", StringComparison.OrdinalIgnoreCase)).ToArray();
        string cpuClock = cpuClocks.Length == 0 ? "Indisponível" : $"{cpuClocks.Average(s => s.Value):0} MHz";
        double? free = gpuId == null ? null : SensorSelection.AvailableMemoryMb(sensors, gpuId);
        var used = gpuSensors.FirstOrDefault(s => s.Kind is TelemetryKind.Data or TelemetryKind.SmallData &&
            s.Name.Contains("used", StringComparison.OrdinalIgnoreCase) || s.Name == "Memória GPU usada");
        CpuTemp.Text = Format(cpu);
        GpuTemp.Text = Format(gpu);
        GpuLoad.Text = Format(load);
        VramFree.Text = free is double mb ? $"{mb:0} MB" : "Indisponível";
        CpuTemp.ToolTip = cpu == null ? null : $"{cpu.HardwareName} · {cpu.Name}";
        GpuTemp.ToolTip = gpu == null ? null : $"{gpu.HardwareName} · {gpu.Name}";
        ClockPower.Text = $"CPU · clock médio dos núcleos {cpuClock} · energia {Format(powerCpu)}\n" +
            $"GPU · clock {Format(clockGpu)} · energia {Format(powerGpu)} · VRAM usada {Format(used)}";
        SensorStatus.Text = snapshot.Note ?? (sensors.Count == 0
            ? "Nenhum sensor avançado disponível neste ambiente."
            : $"Última leitura às {snapshot.Timestamp:HH:mm:ss} · {sensors.Count} sensores disponíveis");
        UpdateAlerts(cpu, gpu);
        Push(CpuTempChart, cpu?.Value);
        Push(GpuTempChart, gpu?.Value);
        Push(GpuLoadChart, load?.Value);
        SensorGrid.ItemsSource = sensors.OrderBy(s => s.Group).ThenBy(s => s.HardwareName).ThenBy(s => s.Name).ToArray();
        _history.Insert(0, new(snapshot.Timestamp.ToString("HH:mm:ss"), Format(cpu), Format(gpu), Format(load)));
        if (_history.Count > 150) _history.RemoveAt(_history.Count - 1);
        HistoryGrid.ItemsSource = null;
        HistoryGrid.ItemsSource = _history;
    }

    static void Push(Controls.LineChart chart, double? value)
    {
        if (value == null) chart.Clear();
        else
        {
            if (value > chart.Maximum) chart.Maximum = Math.Ceiling(value.Value / 20) * 20;
            chart.Push(value);
        }
    }

    void UpdateAlerts(SensorReading? cpu, SensorReading? gpu)
    {
        bool cpuHot = cpu?.Value >= _cpuLimit;
        bool gpuHot = gpu?.Value >= _gpuLimit;
        CpuTemp.Foreground = (System.Windows.Media.Brush)FindResource(cpuHot ? "Orange" : "Gold");
        GpuTemp.Foreground = (System.Windows.Media.Brush)FindResource(gpuHot ? "Orange" : "Gold");
        if (LimitStatus != null)
            LimitStatus.Text = !_limitsValid ? "Informe limites entre 30 e 120 °C. Os últimos valores válidos continuam ativos." : cpuHot || gpuHot
                ? "Alerta de temperatura: " + string.Join(" · ", new[] { cpuHot ? "CPU" : null, gpuHot ? "GPU" : null }.Where(s => s != null))
                : "Limites visuais aplicados nesta sessão.";
    }

    void OnLimitChanged(object sender, TextChangedEventArgs e)
    {
        if (CpuLimit == null || GpuLimit == null || LimitStatus == null) return;
        bool Valid(string s, out double n) => double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out n) &&
            double.IsFinite(n) && n >= 30 && n <= 120;
        if (!Valid(CpuLimit.Text, out double cpu) || !Valid(GpuLimit.Text, out double gpu))
        {
            _limitsValid = false;
            LimitStatus.Text = "Informe limites entre 30 e 120 °C. Os últimos valores válidos continuam ativos.";
            return;
        }
        _limitsValid = true;
        _cpuLimit = cpu;
        _gpuLimit = gpu;
        if (_last == null) LimitStatus.Text = "Limites visuais aplicados nesta sessão.";
        else UpdateAlerts(
            SensorSelection.Find(_last.Sensors, TelemetryGroup.Cpu, TelemetryKind.Temperature, "Package", "Tctl/Tdie", "Tdie"),
            SensorSelection.Find(_last.Sensors, TelemetryGroup.Gpu, TelemetryKind.Temperature, "GPU Core", "GPU Temperature"));
    }
}
