using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Solaris.Hardware;
using Solaris.Optimizations;

namespace Solaris.App.Views;

public partial class OptimizationView
{
    HardwareProfile? _profile;
    HardwareSnapshot? _profileTelemetry;
    bool _profileLoading;
    string? _profileError;
    ProfileUse _profileUse = ProfileUse.General;
    HardwareVendor? _profileVendor;
    readonly HashSet<string> _profileSelected = new(StringComparer.Ordinal);
    readonly Dictionary<string, CheckResult> _profileChecks = new(StringComparer.Ordinal);

    public void UpdateProfileTelemetry(HardwareSnapshot snapshot)
    {
        _profileTelemetry = snapshot;
        if (_profile == null) return;
        var enriched = HardwareProfileReader.WithTelemetry(_profile, snapshot);
        if (_profile.Gpus.SequenceEqual(enriched.Gpus)) return;
        _profile = enriched;
        if (_tab == SmartProfileTab && !_window.Busy) Render();
    }

    async Task AnalyzeSmartProfileAsync(bool notify = false)
    {
        if (_profileLoading) return;
        _profileLoading = true;
        _profileError = null;
        if (_tab == SmartProfileTab) Render();
        try
        {
            var result = await Task.Run(() =>
            {
                var profile = HardwareProfileReader.Read(SystemInfo.Read());
                var checks = SmartProfileRules.Rules
                    .Where(r => r.TweakId is "game-mode" or "transparency")
                    .Select(r => Catalog.All.FirstOrDefault(t => t.Id == r.TweakId))
                    .Where(t => t != null)
                    .ToDictionary(t => t!.Id, t => _engine.Check(t!));
                return (profile, checks);
            });
            _profile = _profileTelemetry == null ? result.profile :
                HardwareProfileReader.WithTelemetry(result.profile, _profileTelemetry);
            _profileChecks.Clear();
            foreach (var pair in result.checks) _profileChecks[pair.Key] = pair.Value;
            _profileSelected.Clear();
            if (notify) _window.ShowToast("Análise de hardware concluída.");
        }
        catch (Exception ex)
        {
            _profile = null;
            _profileError = "Não foi possível analisar o hardware. " + ex.Message;
            if (notify) _window.ShowToast(_profileError, true);
        }
        finally
        {
            _profileLoading = false;
            if (_tab == SmartProfileTab) Render();
        }
    }

    void RenderSmartProfile()
    {
        List.Children.Add(SectionBanner("\uE9D9", "PERFIL DE DESEMPENHO", "Smart Profile",
            "Recomendações baseadas no hardware identificado e no uso escolhido."));
        var controls = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        var use = new ComboBox { MinWidth = 150, Margin = new Thickness(0, 0, 12, 6),
            ItemsSource = new[] { "Uso geral", "Jogos" }, SelectedIndex = (int)_profileUse };
        use.SelectionChanged += (_, _) =>
        {
            if (use.SelectedIndex < 0) return;
            _profileUse = (ProfileUse)use.SelectedIndex;
            _profileSelected.Clear();
            Render();
        };
        var vendors = new ComboBox { MinWidth = 150, Margin = new Thickness(0, 0, 12, 6),
            ItemsSource = new[] { "Todos os fabricantes", "NVIDIA", "AMD", "Intel" },
            SelectedIndex = _profileVendor switch { HardwareVendor.Nvidia => 1, HardwareVendor.AMD => 2, HardwareVendor.Intel => 3, _ => 0 } };
        vendors.SelectionChanged += (_, _) =>
        {
            _profileVendor = vendors.SelectedIndex switch
            {
                1 => HardwareVendor.Nvidia, 2 => HardwareVendor.AMD, 3 => HardwareVendor.Intel, _ => null
            };
            _profileSelected.Clear();
            Render();
        };
        controls.Children.Add(use);
        controls.Children.Add(vendors);
        var refresh = Btn("Analisar hardware novamente", "Action", () => AnalyzeSmartProfileAsync(true));
        refresh.IsEnabled = !_profileLoading;
        controls.Children.Add(refresh);
        List.Children.Add(StaticCard(controls));
        if (_profileLoading || _profile == null)
        {
            List.Children.Add(StaticCard(Text(_profileLoading ? "Analisando hardware…" :
                _profileError ?? "Aguardando análise de hardware.", "Body", 0)));
            return;
        }

        var p = _profile;
        var hardware = new StackPanel();
        hardware.Children.Add(Text("HARDWARE DETECTADO", "Kicker", 0));
        foreach (var cpu in p.Cpus)
            hardware.Children.Add(Text($"CPU · {cpu.Name} · {cpu.Architecture} · " +
                $"{cpu.Cores?.ToString() ?? "?"} núcleos / {cpu.Threads?.ToString() ?? "?"} threads · " +
                $"{cpu.Generation ?? "Geração não identificada"}" + (cpu.Signature == null ? "" : $" · CPUID {cpu.Signature}"), "Body"));
        if (p.Cpus.Length == 0) hardware.Children.Add(Text("CPU · Não disponível", "Body"));
        foreach (var gpu in p.Gpus)
            hardware.Children.Add(Text($"GPU · {gpu.Name} · {gpu.Vendor} · {gpu.Series ?? "Série não identificada"} · " +
                $"Driver {gpu.DriverVersion ?? "não disponível"} · VRAM " +
                (gpu.DedicatedMemoryMb is double mb ? $"{mb:0} MB" : "não disponível"), "Body"));
        if (p.Gpus.Length == 0) hardware.Children.Add(Text("GPU · Não disponível", "Body"));
        ulong ram = p.Memory.Aggregate(0UL, (sum, m) => sum + m.CapacityBytes);
        hardware.Children.Add(Text("RAM · " + (ram > 0 ? $"{ram / 1073741824d:0.#} GB" : "Não disponível") +
            " · " + string.Join(", ", p.Memory.Select(m => m.Manufacturer ?? "Fabricante desconhecido").Distinct()), "Body"));
        hardware.Children.Add(Text($"Placa-mãe · {p.Board ?? "Não disponível"} · Chipset · {p.Chipset ?? "Não disponível"}", "Body"));
        hardware.Children.Add(Text($"Sistema · {p.OsName} · Build {p.WindowsBuild?.ToString() ?? "não disponível"}", "Body"));
        hardware.Children.Add(Text($"Perfil de uso · {(_profileUse == ProfileUse.Gaming ? "Jogos" : "Uso geral")}", "Label"));
        string configuration = p.Gpus.Length switch
        {
            0 => "GPU não identificada",
            1 => "Uma GPU identificada",
            _ => $"{p.Gpus.Length} GPUs identificadas"
        };
        hardware.Children.Add(Text("Configuração · " + configuration, "Label"));
        foreach (string note in p.Notes) hardware.Children.Add(Text(note, "Label"));
        List.Children.Add(StaticCard(hardware));

        if (_profileVendor is HardwareVendor selected &&
            !p.Cpus.Any(c => c.Vendor == selected) && !p.Gpus.Any(g => g.Vendor == selected))
        {
            List.Children.Add(StaticCard(Text("Fabricante não identificado neste computador.", "Body", 0)));
            return;
        }

        foreach (var vendor in p.Gpus.Select(g => g.Vendor).Distinct()
            .Where(v => v != HardwareVendor.Unknown && (_profileVendor == null || v == _profileVendor)))
        {
            string note = vendor switch
            {
                HardwareVendor.Nvidia => "NVIDIA · As opções específicas dependem do modelo e do driver. Nenhum ajuste NVIDIA foi validado para aplicação automática.",
                HardwareVendor.AMD => "AMD · As opções específicas dependem do modelo e do AMD Software. Nenhum ajuste Radeon foi validado para aplicação automática.",
                HardwareVendor.Intel => "Intel · As opções gráficas dependem do modelo e do driver. Nenhum ajuste Intel foi validado para aplicação automática.",
                _ => ""
            };
            if (note.Length > 0) List.Children.Add(StaticCard(Text(note, "Label", 0)));
        }

        var boxes = new List<(string Id, CheckBox Box)>();
        foreach (var finding in SmartProfileRules.Evaluate(p, _profileUse))
        {
            var tweak = Catalog.All.FirstOrDefault(t => t.Id == finding.Rule.TweakId);
            if (tweak == null) continue;
            var body = new StackPanel();
            body.Children.Add(Text($"{tweak.Name} · {VerdictLabel(finding.Verdict)}", "Body", 0));
            body.Children.Add(Text(finding.Reason, "Label"));
            body.Children.Add(Text($"Requisitos · {finding.Rule.Requirements}", "Label"));
            body.Children.Add(Text($"Windows · build {finding.Rule.MinimumBuild}+ · Driver · " +
                (finding.Rule.MinimumDriverVersion ?? "sem mínimo específico") + " · Modelos · " +
                (finding.Rule.ModelsOrGenerations ?? "ajuste do Windows"), "Label"));
            body.Children.Add(Text($"Risco · {tweak.RiskLevel} · Reinicialização · {(tweak.RequiresReboot ? "Sim" : "Não")}", "Label"));
            body.Children.Add(Text($"Aplicação · {finding.Rule.Application} · Reversão · {finding.Rule.Reversal}", "Label"));
            bool checkedState = _profileChecks.TryGetValue(tweak.Id, out var check);
            if (checkedState) body.Children.Add(Text("Estado atual · " + check!.Detail, "Label"));
            bool selectable = finding.CanApply && checkedState &&
                check!.Status is Status.Recommended or Status.Available;
            if (selectable)
            {
                var box = new CheckBox { Content = "Selecionar para aplicar", Style = (Style)FindResource("Switch"),
                    IsChecked = _profileSelected.Contains(tweak.Id) };
                box.Checked += (_, _) => _profileSelected.Add(tweak.Id);
                box.Unchecked += (_, _) => _profileSelected.Remove(tweak.Id);
                boxes.Add((tweak.Id, box));
                body.Children.Add(box);
            }
            List.Children.Add(Card(body));
        }
        if (boxes.Count > 0)
            List.Children.Add(StaticCard(Btn("Aplicar recomendações selecionadas", "Action", ApplySmartProfileAsync)));
    }

    static string VerdictLabel(ProfileVerdict verdict) => verdict switch
    {
        ProfileVerdict.Recommended => "Recomendado", ProfileVerdict.Optional => "Opcional",
        ProfileVerdict.Incompatible => "Incompatível", _ => "Não recomendado"
    };

    async Task ApplySmartProfileAsync()
    {
        if (_profileSelected.Count == 0) { _window.ShowToast("Selecione um ajuste.", true); return; }
        var fresh = await Task.Run(() => HardwareProfileReader.Read(SystemInfo.Read()));
        var eligible = SmartProfileRules.Evaluate(fresh, _profileUse).Where(f => f.CanApply)
            .Select(f => f.Rule.TweakId).ToHashSet(StringComparer.Ordinal);
        var chosen = await Task.Run(() => Catalog.All.Where(t => _profileSelected.Contains(t.Id) && eligible.Contains(t.Id))
            .Where(t => _engine.Check(t).Status is Status.Recommended or Status.Available).ToList());
        if (chosen.Count != _profileSelected.Count)
        {
            await Info("Seleção precisa ser revisada", "O hardware ou o estado dos ajustes mudou. Analise novamente antes de aplicar.");
            await AnalyzeSmartProfileAsync();
            return;
        }
        string preview = string.Join("\n", chosen.Select(t => $"• {t.Name} · risco {t.RiskLevel}"));
        if (!await Confirm("Aplicar ajustes selecionados", preview + "\n\nO SOLARIS salvará o estado anterior no histórico.", "Aplicar")) return;
        await RunApplyAsync(chosen);
        await AnalyzeSmartProfileAsync();
    }
}
