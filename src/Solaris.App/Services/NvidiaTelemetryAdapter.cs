using System.Globalization;
using Solaris.Hardware;
using Solaris.Optimizations;

namespace Solaris.App.Services;

/// Reutiliza a consulta NVIDIA existente quando a biblioteca não fornece sensores de GPU.
static class NvidiaTelemetryAdapter
{
    static DateTimeOffset _nextRead;
    static IReadOnlyList<SensorReading> _cached = Array.Empty<SensorReading>();

    public static IReadOnlyList<SensorReading> Read()
    {
        if (DateTimeOffset.Now < _nextRead) return _cached;
        var info = GpuAndNvidiaService.InspectNvidia();
        _nextRead = DateTimeOffset.Now.AddSeconds(info.Found ? 0 : 60);
        if (!info.Found) return _cached = Array.Empty<SensorReading>();
        var readings = new List<SensorReading>();
        void Add(string? text, string name, TelemetryKind kind, string unit)
        {
            string? number = text?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) &&
                double.IsFinite(value))
                readings.Add(new("nvidia-smi", info.Model, TelemetryGroup.Gpu, name, kind, value, unit));
        }
        Add(info.TemperatureC, "Temperatura GPU", TelemetryKind.Temperature, "°C");
        Add(info.GpuLoadPct, "Uso GPU", TelemetryKind.Load, "%");
        Add(info.GraphicsClockMhz, "Clock gráfico", TelemetryKind.Clock, "MHz");
        Add(info.PowerDrawW, "Consumo GPU", TelemetryKind.Power, "W");
        Add(info.MemoryUsedMb, "Memória GPU usada", TelemetryKind.SmallData, "MB");
        Add(info.MemoryTotalMb, "Memória GPU total", TelemetryKind.SmallData, "MB");
        return _cached = readings;
    }
}
