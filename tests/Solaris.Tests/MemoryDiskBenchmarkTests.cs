using System.Text.Json;
using System.IO;
using Solaris.Optimizations;

static class MemoryDiskBenchmarkTests
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        var small = new MemoryDiskBenchmarkOptions(1, 1, 1, 10_000, 1, 16);
        var memory = await MemoryDiskBenchmark.RunMemoryAsync(small);
        check(double.IsFinite(memory.LatencyNs) && memory.LatencyNs > 0 &&
            memory.ReadGBps > 0 && memory.CopyGBps > 0, "Métricas de RAM válidas");
        try { await MemoryDiskBenchmark.RunMemoryAsync(small with { DiskMiB = 65 }); check(false, "Limites validados"); }
        catch (ArgumentOutOfRangeException) { check(true, "Limites validados"); }

        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            try { await MemoryDiskBenchmark.RunMemoryAsync(small, cancellationToken: cancelled.Token); check(false, "Cancelamento antecipado"); }
            catch (OperationCanceledException) { check(true, "Cancelamento antecipado"); }
        }

        try
        {
            await MemoryDiskBenchmark.RunMemoryAsync(small, _ => Thread.Sleep(100), timeout: TimeSpan.FromMilliseconds(1));
            check(false, "Tempo limite");
        }
        catch (TimeoutException) { check(true, "Tempo limite"); }

        string folder = Path.Combine(Path.GetTempPath(), "solaris-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var disk = await MemoryDiskBenchmark.RunDiskAsync(folder, small);
            check(disk.WriteMBps > 0 && disk.ReadMBps > 0 && disk.RandomReadIops > 0 &&
                disk.RandomReadLatencyUs > 0 && disk.FileMiB == 1, "Métricas de disco válidas");
            check(!Directory.EnumerateFileSystemEntries(folder).Any(), "Arquivo temporário removido");
            using var cancelled = new CancellationTokenSource();
            try
            {
                await MemoryDiskBenchmark.RunDiskAsync(folder, small, _ => cancelled.Cancel(), cancelled.Token);
                check(false, "Cancelamento de disco");
            }
            catch (OperationCanceledException) { check(true, "Cancelamento de disco"); }
            check(!Directory.EnumerateFileSystemEntries(folder).Any(), "Limpeza após cancelamento");
            try { await MemoryDiskBenchmark.RunDiskAsync(Path.Combine(folder, "inexistente"), small); check(false, "Pasta inexistente"); }
            catch (DirectoryNotFoundException) { check(true, "Pasta inexistente"); }

            var snapshot = new BenchmarkSnapshot { Id = "test", Timestamp = DateTime.Now, Label = "Teste", MemoryDetail = memory, DiskDetail = disk };
            BenchmarkService.SaveSnapshot(folder, snapshot);
            var loaded = BenchmarkService.LoadSnapshots(folder).Single();
            check(loaded.MemoryDetail == memory && loaded.DiskDetail == disk, "Histórico preserva métricas");
            var legacy = JsonSerializer.Deserialize<BenchmarkSnapshot>("{\"Label\":\"Antes\"}");
            check(legacy?.MemoryDetail == null && legacy?.DiskDetail == null, "Histórico antigo compatível");
        }
        finally
        {
            // Remove only files generated inside this test's unique directory.
            string history = Path.Combine(folder, "benchmarks");
            if (Directory.Exists(history))
            {
                foreach (string file in Directory.GetFiles(history, "*.json")) File.Delete(file);
                Directory.Delete(history);
            }
            Directory.Delete(folder);
        }
    }
}
