using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Solaris.Optimizations;

public sealed record AppGpuPreference(string AppPath, string AppName, int PreferenceCode, string Label);

public sealed record NvidiaInfo(
    bool Found,
    string Model,
    string WindowsDriverVersion,
    string NvidiaDriverVersion,
    string DriverDate,
    bool HasNvidiaSmi,
    string? TemperatureC,
    string? GpuLoadPct,
    string? MemoryUsedMb,
    string? MemoryTotalMb,
    string? GraphicsClockMhz,
    string? PowerDrawW,
    string? PowerState,
    bool HasControlPanel);

public sealed record GamingDiagnosticItem(string Title, string Status, string Detail, bool NeedsAttention);

/// Preferências de GPU por aplicativo (DirectX) e diagnóstico NVIDIA / Gaming.
public static class GpuAndNvidiaService
{
    const string GpuPrefPath = @"Software\Microsoft\DirectX\UserGpuPreferences";
    const string GlobalKey = "DirectXUserGlobalSettings";

    public static List<AppGpuPreference> ListGpuPreferences()
    {
        var list = new List<AppGpuPreference>();
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(GpuPrefPath);
            if (k == null) return list;
            foreach (var name in k.GetValueNames())
            {
                if (name.Equals(GlobalKey, StringComparison.OrdinalIgnoreCase)) continue;
                var raw = k.GetValue(name)?.ToString() ?? "";
                int code = ParseGpuPref(raw);
                string label = code switch
                {
                    1 => "Economia de energia",
                    2 => "Alto desempenho",
                    _ => "Padrão do Windows",
                };
                list.Add(new AppGpuPreference(name, Path.GetFileName(name), code, label));
            }
        }
        catch { }
        return list.OrderBy(x => x.AppName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static int ParseGpuPref(string raw)
    {
        foreach (var part in raw.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith("GpuPreference=", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(part.Substring("GpuPreference=".Length), out int c))
                return c;
        }
        return 0;
    }

    public static OpResult SetAppGpuPreference(string exePath, int preferenceCode, Engine engine)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !Path.IsPathFullyQualified(exePath) || !File.Exists(exePath))
            return new(false, "Selecione um executável (.exe) válido.");
        if (preferenceCode is not (0 or 1 or 2))
            return new(false, "Preferência inválida.");

        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(GpuPrefPath);
            string? before = k.GetValue(exePath)?.ToString();
            if (preferenceCode == 0)
            {
                k.DeleteValue(exePath, throwOnMissingValue: false);
                bool gone = k.GetValue(exePath) == null;
                var res = new OpResult(gone, gone
                    ? $"Preferência removida para {Path.GetFileName(exePath)} (padrão do Windows)."
                    : "Não foi possível remover a preferência.");
                engine.Log($"GPU Preferência: {Path.GetFileName(exePath)}", res, "Gaming", $"Antes: {before ?? "(padrão)"} → Padrão");
                return res;
            }

            string target = $"GpuPreference={preferenceCode};";
            k.SetValue(exePath, target, RegistryValueKind.String);
            string? after = k.GetValue(exePath)?.ToString();
            bool ok = after == target;
            string modeName = preferenceCode == 2 ? "Alto desempenho" : "Economia de energia";
            var r = new OpResult(ok, ok
                ? $"Preferência '{modeName}' salva e verificada para {Path.GetFileName(exePath)}."
                : "O Windows não manteve a preferência de GPU.");
            engine.Log($"GPU Preferência: {Path.GetFileName(exePath)}", r, "Gaming", $"Antes: {before ?? "(padrão)"} → {modeName}");
            return r;
        }
        catch (Exception ex) { return new(false, "Erro ao alterar preferência de GPU: " + ex.Message); }
    }

    public static NvidiaInfo InspectNvidia() => InspectNvidiaAsync().GetAwaiter().GetResult();

    public static async Task<NvidiaInfo> InspectNvidiaAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string model = "Nenhuma GPU NVIDIA detectada";
        string winDriver = "Não disponível";
        string nvDriver = "Não disponível";
        string drvDate = "Não disponível";
        bool found = false;

        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (root != null)
            {
                foreach (var sub in root.GetSubKeyNames().Where(s => s.Length == 4 && s.All(char.IsDigit)))
                {
                    using var k = root.OpenSubKey(sub);
                    var desc = k?.GetValue("DriverDesc")?.ToString() ?? "";
                    var provider = k?.GetValue("ProviderName")?.ToString() ?? "";
                    if (!desc.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) &&
                        !provider.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
                        continue;

                    found = true;
                    model = desc;
                    winDriver = k?.GetValue("DriverVersion")?.ToString() ?? "Não disponível";
                    nvDriver = ConvertWindowsDriverToNvidia(winDriver);
                    drvDate = k?.GetValue("DriverDate")?.ToString() ?? "Não disponível";
                    break;
                }
            }
        }
        catch { }

        string? smiPath = FindNvidiaSmi();
        string? temp = null, load = null, memUsed = null, memTotal = null, clock = null, power = null, pstate = null;
        if (found && smiPath != null)
        {
            try
            {
                var psi = new ProcessStartInfo(smiPath)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                foreach (var a in new[]
                {
                    "--query-gpu=temperature.gpu,utilization.gpu,memory.used,memory.total,clocks.current.graphics,power.draw,pstate",
                    "--format=csv,noheader,nounits"
                }) psi.ArgumentList.Add(a);

                var result = await BenchmarkProcess.RunAsync(psi, TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);
                string outStr = result.Output.Trim();
                if (result.ExitCode == 0 && !string.IsNullOrWhiteSpace(outStr))
                {
                    var firstLine = outStr.Split('\n', StringSplitOptions.RemoveEmptyEntries)[0];
                    var cols = firstLine.Split(',').Select(c => c.Trim()).ToArray();
                    if (cols.Length >= 7)
                    {
                        temp = FormatSmi(cols[0], " °C");
                        load = FormatSmi(cols[1], "%");
                        memUsed = FormatSmi(cols[2], " MB");
                        memTotal = FormatSmi(cols[3], " MB");
                        clock = FormatSmi(cols[4], " MHz");
                        power = FormatSmi(cols[5], " W");
                        pstate = cols[6].StartsWith("[N/A", StringComparison.OrdinalIgnoreCase) ? null : cols[6];
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch { }
        }

        cancellationToken.ThrowIfCancellationRequested();
        bool hasPanel = CheckControlPanel();
        return new NvidiaInfo(found, model, winDriver, nvDriver, drvDate, smiPath != null,
            temp, load, memUsed, memTotal, clock, power, pstate, hasPanel);
    }

    static string? FormatSmi(string raw, string unit) =>
        string.IsNullOrWhiteSpace(raw) || raw.Contains("N/A", StringComparison.OrdinalIgnoreCase) || raw.Contains("Not Supported", StringComparison.OrdinalIgnoreCase)
            ? null
            : raw + unit;

    static string ConvertWindowsDriverToNvidia(string winVer)
    {
        // Exemplo: 32.0.15.6636 -> últimos 5 dígitos (56636) -> 566.36
        var digits = new string(winVer.Where(char.IsDigit).ToArray());
        if (digits.Length >= 5)
        {
            var last5 = digits[^5..];
            return $"{last5[..3]}.{last5[3..]}";
        }
        return winVer;
    }

    static string? FindNvidiaSmi()
    {
        string sys = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
        if (File.Exists(sys)) return sys;
        string pf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvidia-smi.exe");
        if (File.Exists(pf)) return pf;
        return null;
    }

    static bool CheckControlPanel()
    {
        try
        {
            string pf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "Control Panel Client", "nvcplui.exe");
            if (File.Exists(pf)) return true;
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\NVIDIA Corporation");
            return k != null;
        }
        catch { return false; }
    }

    public static List<GamingDiagnosticItem> DiagnoseGamingEnvironment(Engine engine)
    {
        var items = new List<GamingDiagnosticItem>();
        foreach (var t in Catalog.All.Where(x => x.Category == Catalog.Games))
        {
            var res = engine.Check(t);
            bool attention = res.Status is Status.Recommended or Status.Available;
            items.Add(new GamingDiagnosticItem(t.Name, res.Status.ToString(), res.Detail, attention));
        }
        var powerPlan = Catalog.All.FirstOrDefault(x => x.Id == "power-plan");
        if (powerPlan != null)
        {
            var pr = engine.Check(powerPlan);
            bool isSaver = pr.Detail.Contains("a1841308-3541-4fab-bc81-f71556f20b4a", StringComparison.OrdinalIgnoreCase);
            items.Add(new GamingDiagnosticItem(
                "Plano de Energia Ativo",
                isSaver ? "Economia de energia" : "Verificado",
                isSaver ? "O plano Economia de Energia está ativo e pode limitar clocks durante jogos." : pr.Detail,
                isSaver));
        }
        return items;
    }
}
