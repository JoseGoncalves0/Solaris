using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Solaris.Optimizations;

static class BenchmarkProcessTests
{
    public static bool TryRunChild(string[] args, out int exitCode)
    {
        exitCode = 0;
        if (args.Length < 2 || args[0] != "--benchmark-child") return false;
        if (args[1] == "sleep")
        {
            if (args.Length > 2) File.WriteAllText(args[2], Environment.ProcessId.ToString());
            Thread.Sleep(TimeSpan.FromSeconds(30));
        }
        else if (args[1] == "flood")
        {
            Console.Out.Write(new string('o', 256 * 1024));
            Console.Error.Write(new string('e', 256 * 1024));
        }
        else if (args[1] == "fail") exitCode = 17;
        return true;
    }

    static ProcessStartInfo Child(string mode, string? path = null)
    {
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Executável indisponível.");
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(typeof(BenchmarkProcessTests).Assembly.Location);
        info.ArgumentList.Add("--benchmark-child");
        info.ArgumentList.Add(mode);
        if (path != null) info.ArgumentList.Add(path);
        return info;
    }

    static bool Throws<T>(Func<Task> action) where T : Exception
    {
        try { action().GetAwaiter().GetResult(); return false; }
        catch (T) { return true; }
    }

    static bool ChildExited(string path)
    {
        if (!int.TryParse(File.ReadAllText(path), out int pid)) return false;
        try { using var p = Process.GetProcessById(pid); return p.HasExited; }
        catch (ArgumentException) { return true; }
    }

    public static void Run(Action<bool, string> check)
    {
        var result = BenchmarkProcess.RunAsync(Child("flood"), TimeSpan.FromSeconds(15), CancellationToken.None)
            .GetAwaiter().GetResult();
        check(result.ExitCode == 0 && result.Output.Length == 256 * 1024 && result.Error.Length == 256 * 1024,
            "drena saída e erros simultaneamente");
        result = BenchmarkProcess.RunAsync(Child("fail"), TimeSpan.FromSeconds(15), CancellationToken.None)
            .GetAwaiter().GetResult();
        check(result.ExitCode == 17, "preserva código de falha");

        string path = Path.GetTempFileName();
        try
        {
            var sw = Stopwatch.StartNew();
            check(Throws<TimeoutException>(() => BenchmarkProcess.RunAsync(Child("sleep", path),
                TimeSpan.FromSeconds(2), CancellationToken.None)) && sw.Elapsed < TimeSpan.FromSeconds(10),
                "prazo interrompe processo");
            check(ChildExited(path), "processo encerrado após timeout");
            File.WriteAllText(path, "");
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            check(Throws<OperationCanceledException>(() => BenchmarkProcess.RunAsync(Child("sleep", path),
                TimeSpan.FromSeconds(15), cancel.Token)), "propaga cancelamento");
            check(ChildExited(path), "processo encerrado após cancelamento");
        }
        finally { File.Delete(path); }

        var missing = Child("fail");
        missing.FileName = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing.exe");
        using var alreadyCancelled = new CancellationTokenSource();
        alreadyCancelled.Cancel();
        check(Throws<OperationCanceledException>(() => BenchmarkProcess.RunAsync(missing, TimeSpan.FromSeconds(5), alreadyCancelled.Token)),
            "não inicia processo após cancelamento");
        check(Throws<OperationCanceledException>(() => BenchmarkService.RunAsync("Teste", new Solaris.Hardware.SystemInfo(),
            cancellationToken: alreadyCancelled.Token)), "benchmark respeita cancelamento inicial");
        check(Throws<Win32Exception>(() => BenchmarkProcess.RunAsync(missing, TimeSpan.FromSeconds(5), CancellationToken.None)),
            "informa falha ao iniciar processo");
    }
}
