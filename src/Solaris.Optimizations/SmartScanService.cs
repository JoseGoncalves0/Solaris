using System;
using System.Collections.Generic;
using System.Linq;

namespace Solaris.Optimizations;

public enum ScanSeverity
{
    Recommended,
    Optional,
    Attention,
    Advanced,
    AlreadyOptimized
}

public sealed record ScanFinding(
    string Title,
    ScanSeverity Severity,
    string Problem,
    string CurrentState,
    string Recommendation,
    string ExpectedBenefit,
    string Risk,
    bool Reversible,
    Tweak? Tweak,
    bool SelectedByDefault);

public sealed record SmartScanReport(
    DateTime Timestamp,
    List<ScanFinding> Findings,
    int RecommendedCount,
    int OptionalCount,
    int AttentionCount,
    int AdvancedCount,
    int AlreadyOptimizedCount);

/// Seção 4: Análise inteligente somente-leitura. Nunca aplica alterações automaticamente.
public static class SmartScanService
{
    public static SmartScanReport Run(Engine engine, string? excludeDataDir = null)
    {
        var findings = new List<ScanFinding>();

        // 1. Verificar ajustes do catálogo (excluindo as 3 opções de Segurança do Windows)
        foreach (var t in Catalog.All.Where(x => !x.IsSecurityOption))
        {
            if (!t.Supported) continue;

            var check = engine.Check(t);
            switch (check.Status)
            {
                case Status.Applied or Status.RevertAvailable or Status.RebootRequired:
                    findings.Add(new ScanFinding(
                        t.Name, ScanSeverity.AlreadyOptimized,
                        "Nenhum problema detectado.",
                        check.Detail,
                        "Nenhuma ação necessária — já está otimizado.",
                        t.Benefit,
                        t.Risk ?? "Nenhum risco relevante.",
                        engine.Active(t.Id) != null,
                        null, false));
                    break;

                case Status.Attention or Status.Error:
                    findings.Add(new ScanFinding(
                        t.Name, ScanSeverity.Attention,
                        "Estado divergente ou falha ao ler configuração.",
                        check.Detail,
                        "Verifique manualmente o estado na aba correspondente antes de alterar.",
                        t.Benefit,
                        t.Risk ?? "Verificação manual recomendada.",
                        engine.Active(t.Id) != null,
                        null, false));
                    break;

                case Status.Recommended:
                    findings.Add(new ScanFinding(
                        t.Name, ScanSeverity.Recommended,
                        "Configuração padrão do Windows pode ser otimizada com segurança.",
                        check.Detail,
                        $"Aplicar '{t.Name}'.",
                        t.Benefit,
                        t.Risk ?? "Baixo risco; totalmente reversível.",
                        true,
                        t, !t.NeedsAdmin));
                    break;

                case Status.Available:
                    bool isAdv = t.Category == Catalog.Advanced;
                    findings.Add(new ScanFinding(
                        t.Name, isAdv ? ScanSeverity.Advanced : ScanSeverity.Optional,
                        isAdv ? "Ajuste avançado opcional desativado por padrão." : "Ajuste opcional disponível conforme sua preferência.",
                        check.Detail,
                        isAdv ? "Avaliar apenas se houver necessidade específica." : $"Considerar aplicar '{t.Name}'.",
                        t.Benefit,
                        t.Risk ?? "Reversível pelo SOLARIS.",
                        true,
                        t, false));
                    break;
            }
        }

        // 2. Plano de energia em Economia de Energia
        try
        {
            var power = Catalog.All.FirstOrDefault(x => x.Id == "power-plan");
            if (power != null)
            {
                var pCheck = engine.Check(power);
                if (pCheck.Detail.Contains("a1841308-3541-4fab-bc81-f71556f20b4a", StringComparison.OrdinalIgnoreCase))
                {
                    findings.Add(new ScanFinding(
                        "Plano de Energia: Economia de Energia ativo",
                        ScanSeverity.Attention,
                        "O Windows está no modo Economia de Energia, limitando frequência de CPU.",
                        pCheck.Detail,
                        "Altere para Equilibrado ou Alto desempenho antes de jogar.",
                        "Evita quedas de desempenho e engasgos por redução agressiva de clock.",
                        "Maior consumo elétrico no modo Alto desempenho.",
                        true, null, false));
                }
            }
        }
        catch { }

        // 3. Temporários acumulados (>50 MB)
        try
        {
            var tempPlan = Cleanup.Scan(Cleanup.UserTemp, TimeSpan.FromHours(24), excludeDataDir);
            double mb = tempPlan.Bytes / 1048576.0;
            if (mb >= 50)
            {
                findings.Add(new ScanFinding(
                    "Arquivos temporários do usuário acumulados",
                    ScanSeverity.Optional,
                    $"{tempPlan.Files.Count} arquivos antigos ocupando {mb:0.#} MB em Temp.",
                    $"{mb:0.#} MB em {tempPlan.Root}",
                    "Use Otimização → Windows → Limpeza inteligente para revisar e remover.",
                    "Libera espaço em disco sem afetar programas instalados.",
                    "Arquivos removidos na limpeza não podem ser restaurados.",
                    false, null, false));
            }
        }
        catch { }

        // 4. Programas opcionais na inicialização
        try
        {
            var startup = WindowsServicesHelper.ListStartupApps();
            var enabledOptional = startup.Where(s => s.Enabled && s.Assessment.StartsWith("Opcional", StringComparison.OrdinalIgnoreCase)).ToList();
            if (enabledOptional.Count >= 2)
            {
                findings.Add(new ScanFinding(
                    "Aplicativos opcionais na inicialização",
                    ScanSeverity.Optional,
                    $"{enabledOptional.Count} programa(s) opcional(is) iniciam junto com o Windows ({string.Join(", ", enabledOptional.Take(4).Select(x => x.Name))}).",
                    $"{enabledOptional.Count} ativos no logon",
                    "Revise em Otimização → Windows → Inicialização para desativar os que não usa ao ligar.",
                    "Pode reduzir tempo de logon e uso inicial de RAM.",
                    "Os aplicativos continuarão disponíveis para abertura manual.",
                    true, null, false));
            }
        }
        catch { }

        // 5. Processos pesados em segundo plano
        try
        {
            var topBg = ProcessManagerService.GetTopConsumers(12)
                .Where(p => p.IsBackgroundHint && p.MemoryMb >= 350)
                .ToList();
            if (topBg.Count > 0)
            {
                findings.Add(new ScanFinding(
                    "Aplicativos em segundo plano com alto consumo de RAM",
                    ScanSeverity.Attention,
                    $"Detectado(s) {topBg.Count} aplicativo(s) usando ≥350 MB cada ({string.Join(", ", topBg.Take(3).Select(x => $"{x.Name}: {x.MemoryMb:0} MB"))}).",
                    $"Total nesses apps: {topBg.Sum(x => x.MemoryMb):0} MB",
                    "Feche manualmente em RAM e Processos os aplicativos que não estiver usando durante jogos.",
                    "Libera memória RAM real para jogos sem mexer em paginação ou caches do sistema.",
                    "Aplicativos fechados encerram sessões ou downloads abertos.",
                    false, null, false));
            }
        }
        catch { }

        var ordered = findings.OrderBy(f => f.Severity).ToList();
        return new SmartScanReport(
            DateTime.Now,
            ordered,
            ordered.Count(f => f.Severity == ScanSeverity.Recommended),
            ordered.Count(f => f.Severity == ScanSeverity.Optional),
            ordered.Count(f => f.Severity == ScanSeverity.Attention),
            ordered.Count(f => f.Severity == ScanSeverity.Advanced),
            ordered.Count(f => f.Severity == ScanSeverity.AlreadyOptimized));
    }
}
