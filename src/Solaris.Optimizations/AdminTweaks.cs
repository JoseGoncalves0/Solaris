using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Solaris.Optimizations;

/// Único ponto de contato com o Solaris.Elevated.exe.
public static class AdminHelper
{
    public static async Task<int> RunAsync(params string[] args)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "Solaris.Elevated.exe");
        if (!File.Exists(exe))
            throw new FileNotFoundException("Solaris.Elevated.exe não foi encontrado. Rode o compilar.bat de novo.");
        var psi = new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas" };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("Não foi possível iniciar o processo administrativo.");
            await p.WaitForExitAsync();
            return p.ExitCode;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new OperationCanceledException("Permissão de administrador negada. Nada foi alterado.");
        }
    }
}

public abstract class AdminTweak : Tweak
{
    public override bool NeedsAdmin => true;
    protected abstract string Operation { get; }
    protected abstract string Field { get; }

    public override async Task WriteAsync(State state)
    {
        if (state.Count != 1 || !state.TryGetValue(Field, out var value))
            throw new InvalidDataException("O backup não corresponde a esta otimização.");
        int code = await AdminHelper.RunAsync(Operation, value ?? "absent");
        if (code == 9)
            throw new InvalidOperationException("O Windows bloqueou esta alteração (Tamper Protection ou política de segurança ativa).");
        if (code != 0)
            throw new InvalidOperationException($"O processo administrativo não concluiu a operação (código {code}).");
    }
}

public sealed class ServiceTweak : AdminTweak
{
    public required string Service { get; init; }
    protected override string Operation => "service:" + Service;
    protected override string Field => "inicialização";
    public override State Target => new() { [Field] = "disabled" };
    public override bool RequiresReboot => true;

    public override State Read()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + Service)
            ?? throw new InvalidOperationException($"O serviço {Service} não existe neste Windows.");
        int start = k.GetValue("Start") is int s ? s : -1;
        bool delayed = k.GetValue("DelayedAutostart") is int d && d == 1;
        string mode = start switch
        {
            2 => delayed ? "delayed-auto" : "auto",
            3 => "demand",
            4 => "disabled",
            _ => throw new InvalidDataException($"Modo de inicialização inesperado ({start}). Nada será alterado."),
        };
        return new State { [Field] = mode };
    }
}

public sealed class HagsTweak : AdminTweak
{
    protected override string Operation => "hags";
    protected override string Field => "HwSchMode";
    public override State Target => new() { [Field] = "2" };
    public override bool RequiresReboot => true;

    public override State Read()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers");
        var raw = k?.GetValue("HwSchMode");
        if (raw == null) return new State { [Field] = null };
        if (raw is int v && (v == 1 || v == 2)) return new State { [Field] = v.ToString() };
        throw new InvalidDataException("HwSchMode tem um valor inesperado. Nada será alterado.");
    }
}

public sealed class AppraiserTweak : AdminTweak
{
    const string TaskPath = @"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser";
    protected override string Operation => "appraiser";
    protected override string Field => "tarefa";
    public override State Target => new() { [Field] = "disabled" };

    public override State Read()
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var a in new[] { "/Query", "/TN", TaskPath, "/XML" }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var err = p.StandardError.ReadToEndAsync();
        var xml = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        _ = err.Result;
        if (p.ExitCode != 0)
            throw new InvalidOperationException("O Windows não deixou ler esta tarefa (ou ela não existe). Sem ler o estado atual não há backup, então nada será alterado.");
        int i = xml.IndexOf("<Task", StringComparison.Ordinal);
        if (i < 0) throw new InvalidDataException("Resposta inesperada do Agendador de Tarefas.");
        var root = XDocument.Parse(xml.Substring(i)).Root!;
        var ns = root.Name.Namespace;
        var enabled = root.Element(ns + "Settings")?.Element(ns + "Enabled")?.Value ?? "true";
        return new State { [Field] = enabled.Trim() == "false" ? "disabled" : "enabled" };
    }
}

/// Verifica e ativa o TRIM para SSDs via fsutil (DisableDeleteNotify = 0).
public sealed class TrimTweak : AdminTweak
{
    protected override string Operation => "ssd-trim";
    protected override string Field => "TRIM";
    public override State Target => new() { [Field] = "enable" };

    public override State Read()
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "fsutil.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in new[] { "behavior", "query", "DisableDeleteNotify" }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        string output = p.StandardOutput.ReadToEnd();
        _ = p.StandardError.ReadToEnd();
        p.WaitForExit(10000);
        if (p.ExitCode != 0)
            throw new InvalidOperationException("Não foi possível consultar o status do TRIM via fsutil.");

        // NTFS DisableDeleteNotify = 0 significa TRIM habilitado.
        var ntfsLine = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(l => l.Contains("NTFS", StringComparison.OrdinalIgnoreCase) && l.Contains("DisableDeleteNotify", StringComparison.OrdinalIgnoreCase))
            ?? output;
        if (ntfsLine.Contains("DisableDeleteNotify = 0", StringComparison.OrdinalIgnoreCase))
            return new State { [Field] = "enable" };
        if (ntfsLine.Contains("DisableDeleteNotify = 1", StringComparison.OrdinalIgnoreCase))
            return new State { [Field] = "disable" };

        throw new InvalidDataException("Resposta inesperada ao consultar o status do TRIM.");
    }
}

/// Seção 8A: Desativar temporariamente a proteção em tempo real do Microsoft Defender (sem contornar Tamper Protection).
public sealed class DefenderTweak : AdminTweak
{
    protected override string Operation => "defender";
    protected override string Field => "proteção em tempo real";
    public override State Target => new() { [Field] = "disable" };

    public (bool RealtimeEnabled, bool TamperProtected, string Detail) QueryDetailed()
    {
        var ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var psi = new ProcessStartInfo(ps)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        const string cmd = "$s = Get-MpComputerStatus; \"$($s.RealTimeProtectionEnabled)|$($s.IsTamperProtected)\"";
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", cmd })
            psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        string output = p.StandardOutput.ReadToEnd().Trim();
        _ = p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
        if (p.ExitCode != 0 || !output.Contains('|'))
            throw new InvalidOperationException("Não foi possível consultar o status do Microsoft Defender.");
        var parts = output.Split('|');
        bool rt = bool.TryParse(parts[0], out var r) && r;
        bool tp = bool.TryParse(parts[1], out var t) && t;
        string detail = (rt ? "Ativada" : "Desativada") + (tp ? " (Tamper Protection ativa)" : "");
        return (rt, tp, detail);
    }

    public override State Read()
    {
        var (rt, _, _) = QueryDetailed();
        return new State { [Field] = rt ? "enable" : "disable" };
    }
}

/// Seção 8B: Pausar temporariamente atualizações do Windows (24h, 7d, 14d ou 30d) via UX\Settings.
public sealed class WindowsUpdatePauseTweak : Tweak
{
    const string UxPath = @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
    const string PolicyPath = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";

    public int DurationDays { get; set; } = 7;
    public override bool NeedsAdmin => true;
    public override State Target => new() { ["atualizações"] = "pausado" };

    public (bool Paused, DateTime? ExpiryUtc, bool BlockedByPolicy) QueryDetailed()
    {
        bool blocked = false;
        using (var pol = Registry.LocalMachine.OpenSubKey(PolicyPath))
        {
            if (pol?.GetValue("SetDisableUXWUAccess") is int v && v == 1) blocked = true;
        }
        using var k = Registry.LocalMachine.OpenSubKey(UxPath);
        if (k?.GetValue("PauseUpdatesExpiryTime") is string raw &&
            DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var dt))
        {
            return (dt > DateTime.UtcNow, dt, blocked);
        }
        return (false, null, blocked);
    }

    public override State Read()
    {
        var (paused, _, _) = QueryDetailed();
        return new State { ["atualizações"] = paused ? "pausado" : "ativo" };
    }

    public override async Task WriteAsync(State state)
    {
        if (state.Count != 1 || !state.TryGetValue("atualizações", out var value))
            throw new InvalidDataException("O backup não corresponde a esta configuração.");

        string arg = value == "pausado"
            ? (DurationDays is 1 or 7 or 14 or 30 ? DurationDays.ToString(CultureInfo.InvariantCulture) : "7")
            : "clear";

        int code = await AdminHelper.RunAsync("wupause", arg);
        if (code == 9)
            throw new InvalidOperationException("Uma política corporativa/do sistema impede pausar atualizações pela interface.");
        if (code != 0)
            throw new InvalidOperationException($"O processo administrativo não concluiu a operação (código {code}).");
    }
}

/// Seção 8C: Desativar VBS / Integridade da Memória (HVCI) via chave documentada DeviceGuard.
public sealed class HvciTweak : AdminTweak
{
    const string Path_ = @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity";
    protected override string Operation => "hvci";
    protected override string Field => "HVCI";
    public override State Target => new() { [Field] = "disable" };
    public override bool RequiresReboot => true;

    public (bool ConfiguredEnabled, bool? RunningVbs, bool? RunningHvci) QueryDetailed()
    {
        bool configured = false;
        using (var k = Registry.LocalMachine.OpenSubKey(Path_))
        {
            if (k?.GetValue("Enabled") is int v && v == 1) configured = true;
        }
        bool? vbsRunning = null, hvciRunning = null;
        try
        {
            var ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            var psi = new ProcessStartInfo(ps)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            const string cmd = "$dg = Get-CimInstance -Namespace root\\Microsoft\\Windows\\DeviceGuard -ClassName Win32_DeviceGuard -ErrorAction SilentlyContinue; if ($dg) { \"$($dg.VirtualizationBasedSecurityStatus)|$($dg.SecurityServicesRunning -join ',')\" }";
            foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", cmd })
                psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            string outStr = p.StandardOutput.ReadToEnd().Trim();
            _ = p.StandardError.ReadToEnd();
            p.WaitForExit(10000);
            if (p.ExitCode == 0 && outStr.Contains('|'))
            {
                var parts = outStr.Split('|');
                if (int.TryParse(parts[0], out int st)) vbsRunning = st == 2;
                var services = parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries);
                hvciRunning = services.Contains("2");
            }
        }
        catch { }
        return (configured, vbsRunning, hvciRunning);
    }

    public override State Read()
    {
        using var k = Registry.LocalMachine.OpenSubKey(Path_);
        var raw = k?.GetValue("Enabled");
        if (raw == null) return new State { [Field] = "disable" };
        if (raw is int v && (v == 0 || v == 1)) return new State { [Field] = v == 1 ? "enable" : "disable" };
        throw new InvalidDataException("Valor de HVCI inesperado no registro. Nada será alterado.");
    }
}
