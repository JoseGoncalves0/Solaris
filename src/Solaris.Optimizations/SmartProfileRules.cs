using Solaris.Hardware;

namespace Solaris.Optimizations;

public enum ProfileVerdict { Recommended, Optional, NotRecommended, Incompatible }
public enum ProfileUse { General, Gaming }

public sealed record ProfileRule(
    string TweakId, int MinimumBuild, HardwareVendor? Vendor,
    string Requirements, string Application, string Reversal,
    string? MinimumDriverVersion = null, string? ModelsOrGenerations = null);

public sealed record ProfileFinding(ProfileRule Rule, ProfileVerdict Verdict, string Reason, bool CanApply);

/// Regras conservadoras para ajustes de desempenho já presentes no catálogo.
public static class SmartProfileRules
{
    public static IReadOnlyList<ProfileRule> Rules { get; } = new[]
    {
        new ProfileRule("game-mode", 19041, null,
            "Windows desktop compatível e inventário de CPU, GPU e RAM disponível.",
            "Motor de otimizações do SOLARIS", "Restaurar o estado salvo no histórico"),
        new ProfileRule("transparency", 10240, null,
            "Windows desktop compatível com efeitos de transparência.",
            "Motor de otimizações do SOLARIS", "Restaurar o estado salvo no histórico"),
        new ProfileRule("windowed-games", 22000, null,
            "Windows 11 e jogo compatível com apresentação DX10/DX11 em janela.",
            "Consulta informativa até verificar o jogo", "Motor de otimizações do SOLARIS")
    };

    public static IReadOnlyList<ProfileFinding> Evaluate(HardwareProfile hardware, ProfileUse use)
    {
        bool desktop = hardware.OsName.Contains("Windows", StringComparison.OrdinalIgnoreCase) &&
            !hardware.OsName.Contains("Server", StringComparison.OrdinalIgnoreCase);
        bool cpu = hardware.Cpus.Any(c => c.Vendor != HardwareVendor.Unknown);
        bool gpu = hardware.Gpus.Any(g => g.Vendor != HardwareVendor.Unknown);
        ulong ram = hardware.Memory.Aggregate(0UL, (sum, m) => sum + m.CapacityBytes);
        var results = new List<ProfileFinding>();
        foreach (var rule in Rules)
        {
            if (hardware.WindowsBuild is not int build || !desktop)
            {
                results.Add(new(rule, ProfileVerdict.NotRecommended, "Versão do Windows desktop não confirmada.", false));
                continue;
            }
            if (build < rule.MinimumBuild)
            {
                results.Add(new(rule, ProfileVerdict.Incompatible, $"Requer build {rule.MinimumBuild} ou superior.", false));
                continue;
            }
            if (rule.Vendor is HardwareVendor vendor && !hardware.Gpus.Any(g => g.Vendor == vendor) &&
                !hardware.Cpus.Any(c => c.Vendor == vendor))
            {
                results.Add(new(rule, ProfileVerdict.Incompatible, "Fabricante exigido não identificado.", false));
                continue;
            }
            switch (rule.TweakId)
            {
                case "game-mode":
                    if (!cpu || !gpu || ram == 0)
                        results.Add(new(rule, ProfileVerdict.NotRecommended, "Inventário insuficiente para personalizar esta recomendação.", false));
                    else if (use == ProfileUse.Gaming && ram >= 8UL * 1024 * 1024 * 1024)
                        results.Add(new(rule, ProfileVerdict.Recommended, "Uso para jogos selecionado e CPU, GPU e RAM identificadas. O efeito depende da carga.", true));
                    else
                        results.Add(new(rule, ProfileVerdict.Optional, "Pode ser útil ao jogar. O benefício depende dos aplicativos em execução.", true));
                    break;
                case "transparency":
                    results.Add(new(rule, ProfileVerdict.Optional, "Desativa a transparência da interface do Windows por preferência visual.", true));
                    break;
                default:
                    results.Add(new(rule, ProfileVerdict.Optional, "A compatibilidade do jogo e do modo de exibição ainda não foi verificada.", false));
                    break;
            }
        }
        return results;
    }
}
