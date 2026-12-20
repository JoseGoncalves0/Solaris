using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Solaris.Hardware;

namespace Solaris.Optimizations;

public sealed class BenchmarkSnapshot
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public DateTime Timestamp { get; set; }
    public double? CpuAvgPercent { get; set; }
    public double? CpuPeakPercent { get; set; }
    public string CpuBaseClock { get; set; } = SystemInfo.NA;
    public double CpuComputeScoreMs { get; set; }
    public double? RamUsedGb { get; set; }
    public double? RamTotalGb { get; set; }
    public double? RamPercent { get; set; }
    public double RamBandwidthMBps { get; set; }
    public string GpuModel { get; set; } = SystemInfo.NA;
    public string? GpuLoad { get; set; }
    public string? GpuTemp { get; set; }
    public string? GpuClock { get; set; }
    public double? BootDurationSeconds { get; set; }
    public TimeSpan Uptime { get; set; }
    public double? NetworkPingAvgMs { get; set; }
    public double? NetworkJitterMs { get; set; }
    public double? NetworkPacketLossPct { get; set; }
    public MemoryBenchmarkResult? MemoryDetail { get; set; }
    public DiskBenchmarkResult? DiskDetail { get; set; }
}

/// Seção 9: Coleta de métricas reais + testes controlados de CPU/RAM + comparação Antes/Depois.
public static class BenchmarkService
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static async Task<BenchmarkSnapshot> RunAsync(string label, SystemInfo info, Action<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        progress?.Invoke("Coletando amostras de CPU e RAM (tempo real)...");
        var reader = new MetricsReader();
        await Task.Run(reader.Read, cancellationToken).ConfigureAwait(false); // inicializa GetSystemTimes
        var cpuSamples = new List<double>();
        Sample? lastSample = null;
        for (int i = 0; i < 5; i++)
        {
            await Task.Delay(350, cancellationToken).ConfigureAwait(false);
            lastSample = reader.Read();
            if (lastSample.CpuPercent is double c) cpuSamples.Add(c);
        }

        progress?.Invoke("Executando teste de processamento de CPU...");
        double cpuMs = await Task.Run(() => MeasureCpuComputeMs(cancellationToken), cancellationToken).ConfigureAwait(false);

        progress?.Invoke("Executando teste de transferência de memória RAM...");
        double ramMBps = await Task.Run(() => MeasureRamBandwidthMBps(cancellationToken), cancellationToken).ConfigureAwait(false);

        progress?.Invoke("Consultando GPU e sensores disponíveis...");
        var nv = await GpuAndNvidiaService.InspectNvidiaAsync(cancellationToken).ConfigureAwait(false);

        progress?.Invoke("Consultando tempo de inicialização do Windows...");
        double? bootSec = await TryReadBootDurationSecondsAsync(cancellationToken).ConfigureAwait(false);

        progress?.Invoke("Medindo latência e jitter de rede...");
        var net = await NetworkDiagnosticsService.RunDiagnosticAsync("1.1.1.1", 6, cancellationToken: cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        return new BenchmarkSnapshot
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            Label = label,
            Timestamp = DateTime.Now,
            CpuAvgPercent = cpuSamples.Count > 0 ? Math.Round(cpuSamples.Average(), 1) : null,
            CpuPeakPercent = cpuSamples.Count > 0 ? Math.Round(cpuSamples.Max(), 1) : null,
            CpuBaseClock = info.CpuBaseClock,
            CpuComputeScoreMs = Math.Round(cpuMs, 1),
            RamUsedGb = lastSample?.RamUsedGb is double u ? Math.Round(u, 2) : null,
            RamTotalGb = lastSample?.RamTotalGb is double t ? Math.Round(t, 2) : null,
            RamPercent = lastSample?.RamPercent is double p ? Math.Round(p, 1) : null,
            RamBandwidthMBps = Math.Round(ramMBps, 0),
            GpuModel = nv.Found ? nv.Model : info.Gpus.Split('\n')[0],
            GpuLoad = nv.GpuLoadPct,
            GpuTemp = nv.TemperatureC,
            GpuClock = nv.GraphicsClockMhz,
            BootDurationSeconds = bootSec,
            Uptime = lastSample?.Uptime ?? TimeSpan.FromMilliseconds(Environment.TickCount64),
            NetworkPingAvgMs = net.AvgMs is double pa ? Math.Round(pa, 1) : null,
            NetworkJitterMs = net.JitterMs is double j ? Math.Round(j, 1) : null,
            NetworkPacketLossPct = Math.Round(net.PacketLossPct, 1),
        };
    }

    static double MeasureCpuComputeMs(CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        long acc = 0;
        for (int i = 1; i <= 40_000_000; i++)
        {
            if ((i & 0x3FFF) == 0) cancellationToken.ThrowIfCancellationRequested();
            acc += (i * 2654435761L) ^ (acc >> 3);
        }
        sw.Stop();
        if (acc == 42) Debug.WriteLine(acc);
        return sw.Elapsed.TotalMilliseconds;
    }

    static double MeasureRamBandwidthMBps(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const int size = 32 * 1024 * 1024; // 32 MB
        var src = new byte[size];
        var dst = new byte[size];
        Array.Fill(src, (byte)0x5A);
        Buffer.BlockCopy(src, 0, dst, 0, size); // aquecimento

        var sw = Stopwatch.StartNew();
        const int passes = 12;
        for (int i = 0; i < passes; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Buffer.BlockCopy(src, 0, dst, 0, size);
        }
        sw.Stop();

        double totalMb = (size / 1048576.0) * passes;
        return sw.Elapsed.TotalSeconds > 0 ? totalMb / sw.Elapsed.TotalSeconds : 0;
    }

    static async Task<double?> TryReadBootDurationSecondsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "wevtutil.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var a in new[]
            {
                "qe", "Microsoft-Windows-Diagnostics-Performance/Operational",
                "/q:*[System[(EventID=100)]]", "/c:1", "/rd:true", "/f:xml"
            }) psi.ArgumentList.Add(a);

            var result = await BenchmarkProcess.RunAsync(psi, TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);
            string xml = result.Output;
            if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(xml)) return null;

            var m = Regex.Match(xml, @"<Data Name=['""]BootTime['""]>(\d+)</Data>", RegexOptions.IgnoreCase);
            if (m.Success && double.TryParse(m.Groups[1].Value, out double ms))
                return Math.Round(ms / 1000.0, 2);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch { }
        return null;
    }

    public static void SaveSnapshot(string dataDir, BenchmarkSnapshot snap)
    {
        var dir = Path.Combine(dataDir, "benchmarks");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"{snap.Timestamp:yyyyMMdd-HHmmss}-{snap.Id}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(snap, Json));
    }

    public static List<BenchmarkSnapshot> LoadSnapshots(string dataDir)
    {
        var dir = Path.Combine(dataDir, "benchmarks");
        if (!Directory.Exists(dir)) return new();
        var list = new List<BenchmarkSnapshot>();
        foreach (var f in Directory.GetFiles(dir, "*.json"))
        {
            try
            {
                var s = JsonSerializer.Deserialize<BenchmarkSnapshot>(File.ReadAllText(f), Json);
                if (s != null) list.Add(s);
            }
            catch { }
        }
        return list.OrderByDescending(s => s.Timestamp).ToList();
    }
}
