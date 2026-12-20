using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Solaris.Optimizations;

public sealed record StartupEntry(
    string Name,
    string Command,
    string Scope,
    bool Enabled,
    bool CanToggleSafely,
    string Assessment);

public sealed record RunningServiceInfo(
    string ServiceName,
    int Pid,
    string ProcessName,
    double MemoryMb,
    bool IsMicrosoftCore,
    string Note);

/// Diagnóstico de itens de inicialização, serviços com consumo e otimização de unidades.
public static class WindowsServicesHelper
{
    const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedUserPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    const string ApprovedMachinePath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    static readonly string[] EssentialStartupHints =
    {
        "SecurityHealth", "WindowsDefender", "RtkAud", "Realtek", "NvBackend", "NVIDIA", "igfx", "AMDRSServ", "Audio", "Touchpad", "SynTPEnh"
    };

    static readonly string[] OptionalStartupHints =
    {
        "Steam", "EpicGames", "Discord", "Spotify", "OneDrive", "Teams", "Skype", "Adobe", "uTorrent", "qBittorrent", "Origin", "EA ", "Battle.net", "Overwolf", "Riot"
    };

    public static List<StartupEntry> ListStartupApps()
    {
        var list = new List<StartupEntry>();
        ReadRunKey(Registry.CurrentUser, "Usuário (HKCU)", ApprovedUserPath, canToggle: true, list);
        ReadRunKey(Registry.LocalMachine, "Sistema (HKLM)", ApprovedMachinePath, canToggle: false, list);
        return list.OrderBy(e => !e.Enabled).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static void ReadRunKey(RegistryKey root, string scope, string approvedPath, bool canToggle, List<StartupEntry> list)
    {
        try
        {
            using var run = root.OpenSubKey(RunPath);
            if (run == null) return;
            using var approved = root.OpenSubKey(approvedPath);

            foreach (var name in run.GetValueNames())
            {
                var cmd = run.GetValue(name)?.ToString() ?? "";
                bool enabled = true;
                if (approved?.GetValue(name) is byte[] b && b.Length > 0)
                    enabled = (b[0] & 1) == 0;

                string assessment = ClassifyStartup(name, cmd);
                list.Add(new StartupEntry(name, cmd, scope, enabled, canToggle, assessment));
            }
        }
        catch { }
    }

    static string ClassifyStartup(string name, string cmd)
    {
        string combined = name + " " + cmd;
        if (EssentialStartupHints.Any(h => combined.Contains(h, StringComparison.OrdinalIgnoreCase)))
            return "Driver ou proteção do sistema (recomendado manter)";
        if (OptionalStartupHints.Any(h => combined.Contains(h, StringComparison.OrdinalIgnoreCase)))
            return "Opcional (pode ser aberto manualmente quando precisar)";
        return "Aplicativo de terceiros / utilitário (avalie se usa ao ligar o PC)";
    }

    /// Alterna itens de HKCU usando a chave oficial StartupApproved\Run do Windows (sem apagar a entrada).
    public static OpResult ToggleUserStartup(string name, bool enable)
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunPath);
            if (run?.GetValue(name) == null)
                return new(false, "Entrada não encontrada em HKCU\\...\\Run.");

            using var approved = Registry.CurrentUser.CreateSubKey(ApprovedUserPath);
            byte[] data = new byte[12];
            data[0] = (byte)(enable ? 2 : 3);
            approved.SetValue(name, data, RegistryValueKind.Binary);

            bool nowEnabled = true;
            if (approved.GetValue(name) is byte[] b && b.Length > 0) nowEnabled = (b[0] & 1) == 0;
            return nowEnabled == enable
                ? new(true, enable ? $"'{name}' reativado na inicialização." : $"'{name}' desativado na inicialização.")
                : new(false, "O Windows não manteve a alteração em StartupApproved.");
        }
        catch (Exception ex) { return new(false, ex.Message); }
    }

    public static List<RunningServiceInfo> ListHeavyServices(int top = 20)
    {
        var result = new List<RunningServiceInfo>();
        try
        {
            var procs = Process.GetProcesses().ToDictionary(p => p.Id, p =>
            {
                try { return (Name: p.ProcessName, MemMb: p.WorkingSet64 / 1048576.0); }
                catch { return (Name: p.ProcessName, MemMb: 0.0); }
            });

            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tasklist.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
            };
            foreach (var a in new[] { "/svc", "/fo", "csv", "/nh" }) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            string output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(10000);

            foreach (var rawLine in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var cols = ParseCsvLine(rawLine.Trim());
                if (cols.Count < 3) continue;
                if (!int.TryParse(cols[1], out int pid)) continue;
                string services = cols[2];
                if (string.IsNullOrWhiteSpace(services) || services is "N/A" or "N/D") continue;

                double mem = procs.TryGetValue(pid, out var info) ? info.MemMb : 0;
                string procName = procs.TryGetValue(pid, out info) ? info.Name : cols[0];
                bool isCore = procName.Equals("svchost", StringComparison.OrdinalIgnoreCase)
                           || procName.Equals("services", StringComparison.OrdinalIgnoreCase)
                           || procName.Equals("lsass", StringComparison.OrdinalIgnoreCase)
                           || services.Contains("WinDefend", StringComparison.OrdinalIgnoreCase);
                string note = isCore
                    ? "Serviço integrado do Windows (não desativar indiscriminadamente)"
                    : "Serviço de aplicativo/driver em execução";

                result.Add(new RunningServiceInfo(services, pid, procName, mem, isCore, note));
            }
        }
        catch { }
        return result.OrderByDescending(s => s.MemoryMb).Take(top).ToList();
    }

    static List<string> ParseCsvLine(string line)
    {
        var cols = new List<string>();
        bool inQuotes = false;
        var cur = new System.Text.StringBuilder();
        foreach (char c in line)
        {
            if (c == '"') { inQuotes = !inQuotes; continue; }
            if (c == ',' && !inQuotes) { cols.Add(cur.ToString()); cur.Clear(); continue; }
            cur.Append(c);
        }
        cols.Add(cur.ToString());
        return cols;
    }

    public static async Task<OpResult> OptimizeDriveAsync(string driveRoot, Engine engine)
    {
        string drive = driveRoot.TrimEnd('\\');
        if (drive.Length != 2 || !char.IsAsciiLetter(drive[0]) || drive[1] != ':')
            return new(false, "Unidade inválida.");

        int code = await AdminHelper.RunAsync("optimize-drive", drive);
        var result = code == 0
            ? new OpResult(true, $"Otimização/TRIM da unidade {drive} concluída e verificada.")
            : new OpResult(false, $"A otimização da unidade {drive} não foi concluída (código {code}).");
        engine.Log($"Otimizar unidade {drive}", result, "Armazenamento");
        return result;
    }
}
