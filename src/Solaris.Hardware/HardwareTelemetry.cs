using LibreHardwareMonitor.Hardware;

namespace Solaris.Hardware;

public enum TelemetryGroup { Cpu, Gpu, Storage, Mainboard, Other }
public enum TelemetryKind { Temperature, Load, Clock, Power, Fan, Data, SmallData, Level, Throughput }

public sealed record SensorReading(
    string HardwareId, string HardwareName, TelemetryGroup Group,
    string Name, TelemetryKind Kind, double Value, string Unit);

public sealed record HardwareSnapshot(DateTimeOffset Timestamp, IReadOnlyList<SensorReading> Sensors, string? Note);

/// Coleta sensores fora da thread da interface. A disponibilidade depende do hardware e das permissões existentes.
public sealed class HardwareTelemetryMonitor : IDisposable
{
    readonly CancellationTokenSource _stop = new();
    readonly Func<IReadOnlyList<SensorReading>>? _gpuFallback;
    Task? _worker;
    bool _disposed;

    public event Action<HardwareSnapshot>? Sampled;

    public HardwareTelemetryMonitor(Func<IReadOnlyList<SensorReading>>? gpuFallback = null)
        => _gpuFallback = gpuFallback;

    public void Start()
    {
        if (_worker != null || _disposed) return;
        _worker = Task.Run(CollectAsync);
    }

    async Task CollectAsync()
    {
        var computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsStorageEnabled = true,
            IsMotherboardEnabled = true
        };
        bool opened = false;
        string? note = null;
        try
        {
            try { computer.Open(); opened = true; }
            catch (Exception ex) { note = "LibreHardwareMonitor indisponível: " + ex.Message; }
            while (!_stop.IsCancellationRequested)
            {
                var readings = new List<SensorReading>();
                if (opened)
                {
                    foreach (var hardware in computer.Hardware)
                        ReadHardware(hardware, readings);
                }
                ReadVolumes(readings);
                if (!readings.Any(s => s.Group == TelemetryGroup.Gpu &&
                    s.Kind is TelemetryKind.Temperature or TelemetryKind.Load) && _gpuFallback != null)
                {
                    try { readings.AddRange(_gpuFallback()); }
                    catch (Exception) { note ??= "Consulta alternativa de GPU indisponível."; }
                }
                Sampled?.Invoke(new HardwareSnapshot(DateTimeOffset.Now, readings.ToArray(), note));
                try { await Task.Delay(TimeSpan.FromSeconds(2), _stop.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }
        finally
        {
            if (opened)
            {
                try { computer.Close(); }
                catch (Exception) { }
            }
        }
    }

    static void ReadVolumes(List<SensorReading> readings)
    {
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (drive.DriveType != DriveType.Fixed || !drive.IsReady || drive.TotalSize <= 0) continue;
                    string id = "volume:" + drive.Name;
                    string name = "Volume " + drive.Name.TrimEnd('\\');
                    double total = drive.TotalSize;
                    double free = drive.AvailableFreeSpace;
                    readings.Add(new(id, name, TelemetryGroup.Storage, "Espaço ocupado",
                        TelemetryKind.Load, 100 * (total - free) / total, "%"));
                    readings.Add(new(id, name, TelemetryGroup.Storage, "Espaço disponível",
                        TelemetryKind.Data, free / 1073741824d, "GB"));
                    readings.Add(new(id, name, TelemetryGroup.Storage, "Capacidade",
                        TelemetryKind.Data, total / 1073741824d, "GB"));
                }
                catch (Exception) { }
            }
        }
        catch (Exception) { }
    }

    static void ReadHardware(IHardware hardware, List<SensorReading> readings)
    {
        try
        {
            hardware.Update();
            var group = hardware.HardwareType switch
            {
                HardwareType.Cpu => TelemetryGroup.Cpu,
                HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => TelemetryGroup.Gpu,
                HardwareType.Storage => TelemetryGroup.Storage,
                HardwareType.Motherboard or HardwareType.SuperIO => TelemetryGroup.Mainboard,
                _ => TelemetryGroup.Other
            };
            foreach (var sensor in hardware.Sensors)
            {
                if (sensor.Value is not float value || !float.IsFinite(value)) continue;
                var kind = sensor.SensorType switch
                {
                    SensorType.Temperature => TelemetryKind.Temperature,
                    SensorType.Load => TelemetryKind.Load,
                    SensorType.Clock => TelemetryKind.Clock,
                    SensorType.Power => TelemetryKind.Power,
                    SensorType.Fan => TelemetryKind.Fan,
                    SensorType.Data => TelemetryKind.Data,
                    SensorType.SmallData => TelemetryKind.SmallData,
                    SensorType.Level => TelemetryKind.Level,
                    SensorType.Throughput => TelemetryKind.Throughput,
                    _ => (TelemetryKind?)null
                };
                if (kind == null) continue;
                string unit = kind switch
                {
                    TelemetryKind.Temperature => "°C",
                    TelemetryKind.Load or TelemetryKind.Level => "%",
                    TelemetryKind.Clock => "MHz",
                    TelemetryKind.Power => "W",
                    TelemetryKind.Fan => "RPM",
                    TelemetryKind.Data => "GB",
                    TelemetryKind.SmallData => "MB",
                    _ => "B/s"
                };
                readings.Add(new(hardware.Identifier.ToString(), hardware.Name, group,
                    sensor.Name, kind.Value, value, unit));
            }
        }
        catch (Exception) { /* Um dispositivo indisponível não impede os demais. */ }
        foreach (var child in hardware.SubHardware) ReadHardware(child, readings);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_worker == null) _stop.Dispose();
        else
        {
            _stop.Cancel();
            _ = _worker.ContinueWith(_ => _stop.Dispose(), TaskScheduler.Default);
        }
    }
}

public static class SensorSelection
{
    public static SensorReading? FindNamed(IEnumerable<SensorReading> sensors, TelemetryGroup group,
        TelemetryKind kind, params string[] names)
    {
        var candidates = sensors.Where(s => s.Group == group && s.Kind == kind).ToArray();
        foreach (string name in names)
        {
            var match = candidates.FirstOrDefault(s => s.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;
        }
        return null;
    }

    public static SensorReading? Find(IEnumerable<SensorReading> sensors, TelemetryGroup group,
        TelemetryKind kind, params string[] preferredNames)
    {
        var candidates = sensors.Where(s => s.Group == group && s.Kind == kind).ToArray();
        foreach (string name in preferredNames)
        {
            var match = candidates.FirstOrDefault(s => s.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;
        }
        return candidates.FirstOrDefault();
    }

    public static double? AvailableMemoryMb(IEnumerable<SensorReading> sensors, string hardwareId)
    {
        var memory = sensors.Where(s => s.HardwareId == hardwareId &&
            s.Kind is TelemetryKind.Data or TelemetryKind.SmallData).ToArray();
        double ToMb(SensorReading s) => s.Kind == TelemetryKind.Data ? s.Value * 1024 : s.Value;
        var free = memory.FirstOrDefault(s => s.Name.Contains("free", StringComparison.OrdinalIgnoreCase) ||
            s.Name.Contains("available", StringComparison.OrdinalIgnoreCase));
        if (free != null) return ToMb(free);
        var total = memory.FirstOrDefault(s => s.Name.Contains("total", StringComparison.OrdinalIgnoreCase));
        var used = memory.FirstOrDefault(s => s.Name.Contains("used", StringComparison.OrdinalIgnoreCase) ||
            s.Name.Contains("usada", StringComparison.OrdinalIgnoreCase));
        return total != null && used != null && ToMb(total) >= ToMb(used) ? ToMb(total) - ToMb(used) : null;
    }
}
