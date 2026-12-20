using Solaris.Hardware;

static class TelemetryTests
{
    public static async Task<HardwareSnapshot?> ReadLiveAsync()
    {
        using var monitor = new HardwareTelemetryMonitor();
        var result = new TaskCompletionSource<HardwareSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        monitor.Sampled += snapshot => result.TrySetResult(snapshot);
        monitor.Start();
        return await Task.WhenAny(result.Task, Task.Delay(TimeSpan.FromSeconds(30))) == result.Task
            ? await result.Task : null;
    }

    public static void Run(Action<bool, string> check)
    {
        static SensorReading Sensor(string id, TelemetryGroup group, string name, TelemetryKind kind, double value)
            => new(id, id, group, name, kind, value, kind == TelemetryKind.Data ? "GB" : "MB");
        SensorReading[] sensors =
        {
            Sensor("cpu", TelemetryGroup.Cpu, "Core #1", TelemetryKind.Temperature, 65),
            Sensor("cpu", TelemetryGroup.Cpu, "CPU Package", TelemetryKind.Temperature, 72),
            Sensor("gpu", TelemetryGroup.Gpu, "Memory Total", TelemetryKind.Data, 8),
            Sensor("gpu", TelemetryGroup.Gpu, "Memory Used", TelemetryKind.SmallData, 2048),
            Sensor("other", TelemetryGroup.Gpu, "Memory Free", TelemetryKind.SmallData, 100)
        };
        check(SensorSelection.Find(sensors, TelemetryGroup.Cpu, TelemetryKind.Temperature, "Package")?.Value == 72,
            "prioriza temperatura do pacote da CPU");
        check(SensorSelection.Find(sensors, TelemetryGroup.Gpu, TelemetryKind.Power) == null,
            "sensor ausente permanece indisponível");
        check(SensorSelection.FindNamed(sensors, TelemetryGroup.Cpu, TelemetryKind.Temperature, "Package")?.Value == 72 &&
            SensorSelection.FindNamed(sensors, TelemetryGroup.Cpu, TelemetryKind.Temperature, "Tdie") == null,
            "não substitui sensores de nomes diferentes");
        check(SensorSelection.AvailableMemoryMb(sensors, "gpu") == 6144,
            "calcula VRAM disponível com unidades compatíveis");
        check(SensorSelection.AvailableMemoryMb(sensors, "other") == 100,
            "usa memória livre informada pelo dispositivo correto");
        check(SensorSelection.AvailableMemoryMb(sensors, "missing") == null,
            "não inventa memória para dispositivo ausente");
        check(SensorSelection.AvailableMemoryMb(new[] {
            Sensor("gpu", TelemetryGroup.Gpu, "Total", TelemetryKind.SmallData, 10),
            Sensor("gpu", TelemetryGroup.Gpu, "Used", TelemetryKind.SmallData, 20)
        }, "gpu") == null, "rejeita diferença de memória inválida");
    }
}
