using System.Diagnostics;

namespace Solaris.Optimizations;

public sealed record MemoryBenchmarkResult(double LatencyNs, double ReadGBps, double CopyGBps);
public sealed record DiskBenchmarkResult(double WriteMBps, double ReadMBps, double RandomReadIops,
    double RandomReadLatencyUs, int FileMiB);

public sealed record MemoryDiskBenchmarkOptions(
    int LatencyMiB = 8, int BandwidthMiB = 16, int Passes = 4, int LatencySteps = 1_000_000,
    int DiskMiB = 32, int RandomReads = 512)
{
    public void Validate()
    {
        if (LatencyMiB is < 1 or > 32 || BandwidthMiB is < 1 or > 32 ||
            Passes is < 1 or > 8 || LatencySteps is < 1 or > 4_000_000 ||
            DiskMiB is < 1 or > 64 || RandomReads is < 1 or > 2048)
            throw new ArgumentOutOfRangeException(nameof(MemoryDiskBenchmarkOptions), "Parâmetros fora dos limites do teste.");
    }
}

/// <summary>Bounded, cooperative measurements. Disk numbers include the Windows file cache.</summary>
public static class MemoryDiskBenchmark
{
    const int MiB = 1024 * 1024;
    const int Page = 4096;

    public static Task<MemoryBenchmarkResult> RunMemoryAsync(MemoryDiskBenchmarkOptions? options = null,
        Action<string>? progress = null, CancellationToken cancellationToken = default, TimeSpan? timeout = null)
    {
        var o = options ?? new();
        o.Validate();
        return WithTimeoutAsync(ct => Task.FromResult(MeasureMemory(o, progress, ct)), cancellationToken, timeout);
    }

    public static Task<DiskBenchmarkResult> RunDiskAsync(string directory, MemoryDiskBenchmarkOptions? options = null,
        Action<string>? progress = null, CancellationToken cancellationToken = default, TimeSpan? timeout = null)
    {
        var o = options ?? new();
        o.Validate();
        return WithTimeoutAsync(ct => MeasureDiskAsync(directory, o, progress, ct), cancellationToken, timeout);
    }

    static async Task<T> WithTimeoutAsync<T>(Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken, TimeSpan? timeout)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(timeout ?? TimeSpan.FromSeconds(60));
        try
        {
            return await Task.Run(() => work(linked.Token), linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && linked.IsCancellationRequested)
        {
            throw new TimeoutException("O tempo limite do benchmark foi atingido.");
        }
    }

    static MemoryBenchmarkResult MeasureMemory(MemoryDiskBenchmarkOptions o, Action<string>? progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        progress?.Invoke("Preparando teste de latência da RAM…");
        // One linked cycle through separate 64-byte cache-line positions.
        int lines = checked(o.LatencyMiB * MiB / 64);
        var order = new int[lines];
        var next = new int[checked(lines * 16)];
        for (int i = 0; i < lines; i++) order[i] = i;
        var random = new Random(42);
        for (int i = lines - 1; i > 0; i--)
        {
            if ((i & 4095) == 0) ct.ThrowIfCancellationRequested();
            int j = random.Next(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }
        for (int i = 0; i < lines; i++) next[order[i] * 16] = order[(i + 1) % lines] * 16;
        int p = order[0] * 16;
        for (int i = 0; i < Math.Min(lines, 4096); i++) p = next[p];
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < o.LatencySteps; i++)
        {
            if ((i & 4095) == 0) ct.ThrowIfCancellationRequested();
            p = next[p];
        }
        sw.Stop();
        GC.KeepAlive(p);
        double latency = sw.Elapsed.TotalSeconds * 1e9 / o.LatencySteps;

        ct.ThrowIfCancellationRequested();
        progress?.Invoke("Medindo leitura e cópia da RAM…");
        var src = new long[o.BandwidthMiB * MiB / sizeof(long)];
        var dst = new long[src.Length];
        for (int i = 0; i < src.Length; i++) src[i] = i;
        long sum = 0;
        for (int i = 0; i < src.Length; i++) sum = unchecked(sum + src[i]); // warm-up
        Buffer.BlockCopy(src, 0, dst, 0, o.BandwidthMiB * MiB);
        sw.Restart();
        for (int pass = 0; pass < o.Passes; pass++)
        {
            ct.ThrowIfCancellationRequested();
            for (int i = 0; i < src.Length; i++)
            {
                if ((i & 0xFFFFF) == 0) ct.ThrowIfCancellationRequested();
                sum = unchecked(sum + src[i]);
            }
        }
        sw.Stop();
        GC.KeepAlive(sum);
        double read = Rate((double)o.BandwidthMiB * MiB * o.Passes, sw.Elapsed.TotalSeconds) / 1e9;
        sw.Restart();
        for (int pass = 0; pass < o.Passes; pass++)
        {
            ct.ThrowIfCancellationRequested();
            Buffer.BlockCopy(src, 0, dst, 0, o.BandwidthMiB * MiB);
        }
        sw.Stop();
        GC.KeepAlive(dst);
        double copy = Rate((double)o.BandwidthMiB * MiB * o.Passes, sw.Elapsed.TotalSeconds) / 1e9;
        ct.ThrowIfCancellationRequested();
        return new(latency, read, copy);
    }

    static async Task<DiskBenchmarkResult> MeasureDiskAsync(string directory, MemoryDiskBenchmarkOptions o,
        Action<string>? progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string folder = Path.GetFullPath(directory);
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("A pasta selecionada não existe.");
        string? root = Path.GetPathRoot(folder);
        if (string.IsNullOrEmpty(root)) throw new IOException("Não foi possível identificar a unidade.");
        var drive = new DriveInfo(root);
        if (drive.AvailableFreeSpace < ((long)o.DiskMiB + 16) * MiB)
            throw new IOException("Espaço livre insuficiente para o teste de disco.");
        string path = Path.Combine(folder, $"solaris-benchmark-{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            int bytes = o.DiskMiB * MiB;
            var buffer = new byte[64 * 1024];
            new Random(42).NextBytes(buffer);
            await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite,
                FileShare.None, 1, FileOptions.Asynchronous);
            created = true;
            progress?.Invoke("Gravando arquivo temporário de teste…");
            var sw = Stopwatch.StartNew();
            for (int offset = 0; offset < bytes; offset += buffer.Length)
                await stream.WriteAsync(buffer, ct).ConfigureAwait(false);
            await stream.FlushAsync(ct).ConfigureAwait(false);
            sw.Stop();
            double write = Rate(bytes, sw.Elapsed.TotalSeconds) / 1_000_000;

            progress?.Invoke("Lendo arquivo sequencialmente…");
            stream.Position = 0;
            sw.Restart();
            for (int offset = 0; offset < bytes; offset += buffer.Length)
                await stream.ReadExactlyAsync(buffer, ct).ConfigureAwait(false);
            sw.Stop();
            double read = Rate(bytes, sw.Elapsed.TotalSeconds) / 1_000_000;

            progress?.Invoke("Medindo leituras aleatórias de 4 KiB…");
            var offsets = new long[o.RandomReads];
            var random = new Random(7);
            for (int i = 0; i < offsets.Length; i++) offsets[i] = (long)random.Next(bytes / Page) * Page;
            sw.Restart();
            foreach (long offset in offsets)
            {
                ct.ThrowIfCancellationRequested();
                stream.Position = offset;
                await stream.ReadExactlyAsync(buffer.AsMemory(0, Page), ct).ConfigureAwait(false);
            }
            sw.Stop();
            ct.ThrowIfCancellationRequested();
            return new(write, read, Rate(offsets.Length, sw.Elapsed.TotalSeconds),
                sw.Elapsed.TotalSeconds * 1e6 / offsets.Length, o.DiskMiB);
        }
        finally
        {
            if (created)
            {
                try { File.Delete(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    throw new IOException($"Não foi possível remover o arquivo temporário de teste: {path}", ex);
                }
            }
        }
    }

    static double Rate(double amount, double seconds) => seconds > 0 ? amount / seconds : 0;
}
