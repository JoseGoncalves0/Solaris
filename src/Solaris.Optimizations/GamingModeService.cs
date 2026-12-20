using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace Solaris.Optimizations;

public enum GamingProfile
{
    Balanced,
    Gaming,
    MaxPerformance
}

public sealed class GamingSession
{
    public GamingProfile Profile { get; set; }
    public DateTime AppliedAt { get; set; }
    public List<string> AppliedTweakIds { get; set; } = new();
}

public sealed record GamingProfilePlan(
    GamingProfile Profile,
    string Title,
    string Summary,
    string Warning,
    List<Tweak> Tweaks);

/// Seção 5: Perfis de Gaming Mode com seleção individual, backup por ajuste e restauração.
public static class GamingModeService
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    static readonly string[] BalancedIds = { "game-mode", "windowed-games", "controller-gamebar", "suggestions" };
    static readonly string[] GamingIds = { "game-mode", "windowed-games", "controller-gamebar", "game-dvr", "transparency", "taskbar-animations", "background-apps" };
    static readonly string[] MaxIds = { "game-mode", "windowed-games", "controller-gamebar", "game-dvr", "transparency", "taskbar-animations", "window-animations", "background-apps", "power-plan", "hags" };

    public static GamingProfilePlan GetPlan(GamingProfile profile)
    {
        string[] ids = profile switch
        {
            GamingProfile.Balanced => BalancedIds,
            GamingProfile.Gaming => GamingIds,
            _ => MaxIds,
        };

        var tweaks = ids
            .Select(id => Catalog.All.FirstOrDefault(t => t.Id == id && !t.IsSecurityOption))
            .Where(t => t != null && t.Supported)
            .Cast<Tweak>()
            .ToList();

        return profile switch
        {
            GamingProfile.Balanced => new(
                profile,
                "Equilibrado",
                "Prioriza estabilidade e mantém recursos e serviços do Windows intactos. Aplica apenas recomendações de baixo risco.",
                "Sem impactos negativos esperados; todos os itens são reversíveis.",
                tweaks),
            GamingProfile.Gaming => new(
                profile,
                "Gaming",
                "Prioriza a experiência em jogos, reduzindo distrações visuais, Game DVR e atividade em segundo plano mediante sua autorização.",
                "Captura de clipes pela Game Bar e atualizações de apps da Store em segundo plano serão pausadas.",
                tweaks),
            _ => new(
                profile,
                "Máximo desempenho",
                "Aplica as configurações mais agressivas tecnicamente justificadas, incluindo plano de energia Alto desempenho e HAGS (se suportado).",
                "Aumenta consumo de energia e calor em notebooks/desktops; HAGS exige administrador e reinicialização do Windows.",
                tweaks),
        };
    }

    static string SessionFile(string dataDir) => Path.Combine(dataDir, "gaming-mode-session.json");

    public static GamingSession? LoadActiveSession(string dataDir)
    {
        try
        {
            var path = SessionFile(dataDir);
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<GamingSession>(File.ReadAllText(path), Json);
        }
        catch { return null; }
    }

    public static void SaveSession(string dataDir, GamingProfile profile, IEnumerable<string> appliedIds)
    {
        Directory.CreateDirectory(dataDir);
        var ids = appliedIds.Distinct().ToList();
        var existing = LoadActiveSession(dataDir);
        if (existing != null)
            ids = existing.AppliedTweakIds.Concat(ids).Distinct().ToList();

        var session = new GamingSession
        {
            Profile = profile,
            AppliedAt = DateTime.Now,
            AppliedTweakIds = ids,
        };
        File.WriteAllText(SessionFile(dataDir), JsonSerializer.Serialize(session, Json));
    }

    public static async Task<List<(Tweak Tweak, OpResult Result)>> RestoreSessionAsync(string dataDir, Engine engine)
    {
        var results = new List<(Tweak, OpResult)>();
        var session = LoadActiveSession(dataDir);
        if (session == null) return results;

        var remaining = new List<string>();
        foreach (var id in session.AppliedTweakIds)
        {
            var t = Catalog.All.FirstOrDefault(x => x.Id == id);
            if (t == null || engine.Active(id) == null) continue;
            var r = await engine.RevertAsync(t);
            results.Add((t, r));
            if (!r.Success) remaining.Add(id);
        }

        if (remaining.Count == 0)
        {
            try { File.Delete(SessionFile(dataDir)); } catch { }
        }
        else
        {
            session.AppliedTweakIds = remaining;
            File.WriteAllText(SessionFile(dataDir), JsonSerializer.Serialize(session, Json));
        }

        return results;
    }
}
