using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Solaris.Optimizations;

public sealed record ProcessItem(
    int Pid,
    string Name,
    double MemoryMb,
    bool IsCritical,
    bool IsBackgroundHint,
    string CategoryLabel);

/// Seção 3D: Análise de processos e consumo real de RAM, com proteção a processos essenciais.
public static class ProcessManagerService
{
    static readonly HashSet<string> CriticalNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Idle", "System", "Registry", "smss", "csrss", "wininit", "services", "lsass", "lsm",
        "svchost", "fontdrvhost", "dwm", "winlogon", "explorer", "sihost", "ctfmon",
        "taskhostw", "RuntimeBroker", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost",
        "MsMpEng", "NisSrv", "SecurityHealthService", "audiodg", "spoolsv", "WmiPrvSE",
        "Solaris", "Solaris.Elevated", "conhost", "dasHost", "Memory Compression", "vmmem"
    };

    static readonly HashSet<string> CommonBackgroundHints = new(StringComparer.OrdinalIgnoreCase)
    {
        "Discord", "Spotify", "Steam", "steamwebhelper", "EpicGamesLauncher", "OneDrive",
        "Teams", "ms-teams", "AdobeCollabSync", "CCXProcess", "Overwolf", "RiotClientServices",
        "Battle.net", "EA", "EADesktop", "Origin", "Skype", "PhoneExperienceHost", "YourPhone",
        "chrome", "msedge", "firefox", "opera", "brave"
    };

    public static List<ProcessItem> GetTopConsumers(int limit = 40)
    {
        var list = new List<ProcessItem>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.Id <= 4) continue;
                    double memMb = p.WorkingSet64 / 1048576.0;
                    string name = p.ProcessName;
                    bool critical = CriticalNames.Contains(name);
                    bool bgHint = !critical && CommonBackgroundHints.Contains(name);
                    string label = critical
                        ? "Sistema / Protegido"
                        : bgHint
                            ? "Aplicativo / Segundo plano"
                            : "Aplicativo do usuário";
                    list.Add(new ProcessItem(p.Id, name, memMb, critical, bgHint, label));
                }
                catch { }
            }
        }
        return list.OrderByDescending(x => x.MemoryMb).Take(limit).ToList();
    }

    public static OpResult TerminateProcess(int pid, string expectedName, Engine engine)
    {
        if (pid <= 4 || CriticalNames.Contains(expectedName))
            return new(false, $"O processo '{expectedName}' é protegido pelo sistema e não será encerrado pelo SOLARIS.");

        try
        {
            using var p = Process.GetProcessById(pid);
            if (!string.Equals(p.ProcessName, expectedName, StringComparison.OrdinalIgnoreCase))
                return new(false, "O processo mudou de PID antes da confirmação. Atualize a lista e tente novamente.");
            if (CriticalNames.Contains(p.ProcessName))
                return new(false, "Processo essencial protegido.");

            p.Kill(entireProcessTree: false);
            bool exited = p.WaitForExit(3500);
            var res = exited
                ? new OpResult(true, $"Processo '{expectedName}' (PID {pid}) encerrado.")
                : new OpResult(false, $"O processo '{expectedName}' não respondeu ao encerramento dentro do tempo limite.");
            engine.Log($"Encerrar processo: {expectedName}", res, "RAM e Processos");
            return res;
        }
        catch (ArgumentException)
        {
            return new(true, $"O processo '{expectedName}' já havia sido encerrado.");
        }
        catch (Exception ex)
        {
            var res = new OpResult(false, $"Não foi possível encerrar '{expectedName}': {ex.Message}");
            engine.Log($"Encerrar processo: {expectedName}", res, "RAM e Processos");
            return res;
        }
    }
}
