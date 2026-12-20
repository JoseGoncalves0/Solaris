using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

[assembly: InternalsVisibleTo("Solaris.Tests")]

namespace Solaris.Optimizations;

internal sealed record BenchmarkProcessResult(int ExitCode, string Output, string Error);

// Owns only the process it starts. Both pipes must be drained concurrently.
internal static class BenchmarkProcess
{
    internal static async Task<BenchmarkProcessResult> RunAsync(
        ProcessStartInfo startInfo, TimeSpan timeout, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeout));
        if (!startInfo.RedirectStandardOutput || !startInfo.RedirectStandardError || startInfo.UseShellExecute)
            throw new ArgumentException("A saída e os erros devem ser redirecionados.", nameof(startInfo));

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        using var process = new Process { StartInfo = startInfo };
        if (!process.Start()) throw new InvalidOperationException("Não foi possível iniciar o processo.");

        Task<string>? output = null, error = null;
        try
        {
            output = process.StandardOutput.ReadToEndAsync(deadline.Token);
            error = process.StandardError.ReadToEndAsync(deadline.Token);
            var exit = process.WaitForExitAsync(deadline.Token);
            await Task.WhenAll(output, error, exit).WaitAsync(deadline.Token).ConfigureAwait(false);
            return new(process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            throw new TimeoutException("O processo excedeu o prazo do benchmark.");
        }
        finally
        {
            // Bound cleanup independently of the caller's cancelled token.
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or TimeoutException or NotSupportedException) { }
            // Observe any pipe faults that arrive after a cancelled wait.
            if (output != null) _ = output.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            if (error != null) _ = error.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        }
    }
}
