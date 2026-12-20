using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Solaris.App.Controls;
using Solaris.App.Services;
using Solaris.Hardware;
using Solaris.Optimizations;

namespace Solaris.App.Views;

public partial class OptimizationView : UserControl
{
    const string SmartScanTab = "Smart Scan";
    const string SmartProfileTab = "Smart Profile";
    const string GamingModeTab = "Gaming Mode";
    const string NvidiaTab = "NVIDIA";
    const string NetworkTab = "Rede";
    const string HistoryTab = "Histórico";

    readonly MainWindow _window;
    readonly SystemInfo _systemInfo;
    readonly Engine _engine;
    readonly Dictionary<string, CheckResult> _checks = new();
    string _tab = SmartScanTab;

    public OptimizationView(MainWindow window, SystemInfo systemInfo)
    {
        _window = window;
        _systemInfo = systemInfo;
        _engine = new Engine(Path.Combine(AppPaths.Data, "historico"));
        InitializeComponent();

        var tabs = new[]
        {
            SmartProfileTab, SmartScanTab, GamingModeTab, Catalog.Windows, Catalog.Games,
            NvidiaTab, Catalog.Ram, NetworkTab, Catalog.Advanced, HistoryTab
        };
        foreach (var name in tabs)
        {
            var chip = new RadioButton { Content = name, Style = (Style)FindResource("Chip"), IsChecked = name == _tab };
            chip.Checked += (_, _) => { _tab = name; Render(); };
            Chips.Children.Add(chip);
        }
        Render();
        ThemeService.Changed += () => Render();
        _ = AnalyzeSmartProfileAsync();
    }

    void UpdateSummaryPills()
    {
        var nonSec = Catalog.All.Where(t => !t.IsSecurityOption).ToList();
        int checkedCount = nonSec.Count(t => _checks.ContainsKey(t.Id));
        int appliedCount = nonSec.Count(t => _checks.TryGetValue(t.Id, out var c) &&
            c.Status is Status.Applied or Status.RevertAvailable or Status.RebootRequired);
        int activeBackups = _engine.History().Count(r => r.Revertible);

        SummaryChecked.Text = $"{checkedCount} de {nonSec.Count} verificados";
        SummaryApplied.Text = $"{appliedCount} otimizados";
        SummaryBackups.Text = $"{activeBackups} backup(s) ativo(s)";
    }

    void Render()
    {
        UpdateSummaryPills();
        List.Children.Clear();

        switch (_tab)
        {
            case SmartProfileTab:
                RenderSmartProfile();
                break;
            case SmartScanTab:
                RenderSmartScan();
                break;
            case GamingModeTab:
                RenderGamingMode();
                break;
            case Catalog.Windows:
                foreach (var t in Catalog.All.Where(t => t.Category == Catalog.Windows))
                    List.Children.Add(TweakCard(t));
                RenderWindowsExtras();
                break;
            case Catalog.Games:
                foreach (var t in Catalog.All.Where(t => t.Category == Catalog.Games))
                    List.Children.Add(TweakCard(t));
                RenderGamingExtras();
                break;
            case NvidiaTab:
                RenderNvidia();
                break;
            case Catalog.Ram:
                foreach (var t in Catalog.All.Where(t => t.Category == Catalog.Ram))
                    List.Children.Add(TweakCard(t));
                RenderRamAndProcesses();
                break;
            case NetworkTab:
                RenderNetwork();
                break;
            case Catalog.Advanced:
                foreach (var t in Catalog.All.Where(t => t.Category == Catalog.Advanced && !t.IsSecurityOption))
                    List.Children.Add(TweakCard(t));
                RenderSecuritySection();
                break;
            case HistoryTab:
                RenderHistory();
                break;
        }

        int i = 0;
        foreach (UIElement child in List.Children) Fx.FadeIn(child, 35 * i++, 240);
    }

    TextBlock Text(string text, string style = "Label", double top = 6) => new()
    {
        Text = text, Style = (Style)FindResource(style), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0),
    };

    Button Btn(string text, string style, Func<Task> action, string? tooltip = null)
    {
        var b = new Button { Content = text, Style = (Style)FindResource(style), ToolTip = tooltip };
        b.Click += async (_, _) => await Guard(action);
        return b;
    }

    async Task Guard(Func<Task> action)
    {
        if (_window.Busy) return;
        _window.Busy = true;
        IsEnabled = false;
        try { await action(); }
        catch (OperationCanceledException ex) { _window.Busy = false; await Info("Operação cancelada", ex.Message); }
        catch (Exception ex) { _window.Busy = false; await Info("Erro", ex.Message); }
        finally { _window.Busy = false; IsEnabled = true; Render(); }
    }

    Task Info(string title, string message) =>
        _window.ShowDialogAsync(title, Text(message, "Body", 0), "Fechar", false);

    Task<bool> Confirm(string title, string message, string ok) =>
        _window.ShowDialogAsync(title, Text(message, "Body", 0), ok, true);

    static (string Label, Color Color) Badge(Status s) => s switch
    {
        Status.Recommended => ("Recomendado", ThemeService.Gold),
        Status.Available => ("Disponível", Color.FromRgb(0x9E, 0x9A, 0x90)),
        Status.Applied => ("Já otimizado", Color.FromRgb(0x3D, 0xD6, 0x8C)),
        Status.RevertAvailable => ("Aplicado (reversível)", Color.FromRgb(0x58, 0xA6, 0xFF)),
        Status.RebootRequired => ("Requer reinicialização", ThemeService.Gold),
        Status.Attention => ("Precisa de atenção", Color.FromRgb(0xFF, 0x7A, 0x1A)),
        Status.Error => ("Falhou / Erro", Color.FromRgb(0xFF, 0x52, 0x47)),
        Status.Unsupported => ("Não disponível", Color.FromRgb(0x8A, 0x86, 0x7E)),
        _ => ("Não verificado", Color.FromRgb(0x8A, 0x86, 0x7E)),
    };

    static (string Label, Color Color) RiskBadge(RiskLevel level) => level switch
    {
        RiskLevel.High => ("Risco alto", Color.FromRgb(0xFF, 0x52, 0x47)),
        RiskLevel.Medium => ("Risco médio", Color.FromRgb(0xFF, 0x7A, 0x1A)),
        _ => ("Risco baixo", Color.FromRgb(0x3D, 0xD6, 0x8C)),
    };

    static string CategoryIcon(string category) => category switch
    {
        Catalog.Windows => "\uE7F8",
        Catalog.Games => "\uE7FC",
        Catalog.Ram => "\uE9D9",
        Catalog.Advanced => "\uE90F",
        _ => "\uE945",
    };

    Border Card(UIElement child) => new() { Style = (Style)FindResource("CardBox"), Child = child };
    Border StaticCard(UIElement child) => new() { Style = (Style)FindResource("StaticCard"), Child = child };

    Border SectionBanner(string icon, string kicker, string title, string subtitle)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var iconBox = new Border { Style = (Style)FindResource("IconBadge"), Width = 38, Height = 38, Margin = new Thickness(0, 0, 14, 0) };
        iconBox.Child = new TextBlock
        {
            Text = icon, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16,
            Foreground = (Brush)FindResource("Gold"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        row.Children.Add(iconBox);
        var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        txt.Children.Add(new TextBlock { Text = kicker, Style = (Style)FindResource("Kicker") });
        txt.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Text"), Margin = new Thickness(0, 2, 0, 0) });
        txt.Children.Add(Text(subtitle, "Label", 3));
        row.Children.Add(txt);
        return StaticCard(row);
    }

    Border MakeStatusBadge(string label, Color color)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = 6, Height = 6, Fill = new SolidColorBrush(color),
            Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center,
        });
        row.Children.Add(new TextBlock
        {
            Text = label, FontSize = 11.5, FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center,
        });
        return new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 5, 10, 5),
            Background = new SolidColorBrush(Color.FromArgb(0x22, color.R, color.G, color.B)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, color.R, color.G, color.B)),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = row,
        };
    }

    Border MakePill(string text, Color color, string? tooltip = null) => new()
    {
        CornerRadius = new CornerRadius(7),
        Padding = new Thickness(8, 4, 8, 4),
        Margin = new Thickness(8, 0, 0, 0),
        Background = new SolidColorBrush(Color.FromArgb(0x1E, color.R, color.G, color.B)),
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, color.R, color.G, color.B)),
        BorderThickness = new Thickness(1),
        VerticalAlignment = VerticalAlignment.Center,
        ToolTip = tooltip,
        Child = new TextBlock { Text = text, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(color) },
    };

    Border TweakCard(Tweak t)
    {
        var check = _checks.TryGetValue(t.Id, out var c) ? c : new CheckResult(Status.NotChecked, "");
        var (label, color) = Badge(check.Status);
        var (riskLabel, riskColor) = RiskBadge(t.RiskLevel);
        var body = new StackPanel();

        // Cabeçalho
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftHead = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        leftHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        leftHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        leftHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var iconBox = new Border { Style = (Style)FindResource("IconBadge"), Width = 34, Height = 34, Margin = new Thickness(0, 0, 12, 0) };
        iconBox.Child = new TextBlock
        {
            Text = t.IsSecurityOption ? "\uE72E" : CategoryIcon(t.Category),
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 15,
            Foreground = t.IsSecurityOption ? (Brush)FindResource("Orange") : (Brush)FindResource("Gold"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        leftHead.Children.Add(iconBox);

        var title = new TextBlock
        {
            Text = t.Name,
            FontSize = 16.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("Text"),
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        Grid.SetColumn(title, 1);
        leftHead.Children.Add(title);

        var pills = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        pills.Children.Add(MakePill(riskLabel.ToUpperInvariant(), riskColor));
        if (t.NeedsAdmin)
            pills.Children.Add(MakePill("ADMIN", Color.FromRgb(0xFF, 0x7A, 0x1A), "Solicita elevação de administrador (UAC) via Solaris.Elevated."));
        Grid.SetColumn(pills, 2);
        leftHead.Children.Add(pills);

        head.Children.Add(leftHead);
        var badge = MakeStatusBadge(label, color);
        Grid.SetColumn(badge, 1);
        head.Children.Add(badge);
        body.Children.Add(head);

        body.Children.Add(Text(t.Description, "Body", 10));

        // Bloco estruturado
        var detailsBox = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 12, 0, 0) };
        var details = new StackPanel();
        details.Children.Add(new TextBlock { Text = "BENEFÍCIO ESPERADO", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Gold") });
        details.Children.Add(Text(t.Benefit, "Body", 3));

        details.Children.Add(new TextBlock { Text = "O QUE MUDA NO SISTEMA", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(0, 10, 0, 0) });
        details.Children.Add(Text(t.Changes, "Mono", 3));

        if (check.Detail != "")
        {
            details.Children.Add(new TextBlock { Text = "ESTADO ATUAL DETECTADO", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(color), Margin = new Thickness(0, 10, 0, 0) });
            var detailTxt = Text(check.Detail, "Body", 3);
            detailTxt.Foreground = (Brush)FindResource("TextSecondary");
            details.Children.Add(detailTxt);
        }
        detailsBox.Child = details;
        body.Children.Add(detailsBox);

        // Callout de risco
        if (t.Risk != null)
        {
            var riskBox = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x14, riskColor.R, riskColor.G, riskColor.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, riskColor.R, riskColor.G, riskColor.B)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 10, 0, 0),
            };
            var riskRow = new StackPanel { Orientation = Orientation.Horizontal };
            riskRow.Children.Add(new TextBlock
            {
                Text = "\uE7BA", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 14, Foreground = new SolidColorBrush(riskColor), Margin = new Thickness(0, 2, 10, 0), VerticalAlignment = VerticalAlignment.Top,
            });
            var riskTxt = Text("Atenção: " + t.Risk, "Label", 0);
            riskTxt.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xC4, 0x94));
            riskRow.Children.Add(riskTxt);
            riskBox.Child = riskRow;
            body.Children.Add(riskBox);
        }

        // Seletor de duração para Windows Update Pause
        if (t is WindowsUpdatePauseTweak wu)
        {
            var durRow = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            durRow.Children.Add(new TextBlock
            {
                Text = "Duração da pausa:", FontSize = 12.5, FontWeight = FontWeights.Medium,
                Foreground = (Brush)FindResource("TextSecondary"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 4),
            });
            foreach (var (days, cap) in new[] { (1, "24 horas"), (7, "7 dias"), (14, "14 dias"), (30, "30 dias") })
            {
                var dBtn = new RadioButton
                {
                    Content = cap,
                    GroupName = "WuPauseDuration",
                    Style = (Style)FindResource("Chip"),
                    IsChecked = wu.DurationDays == days,
                    Margin = new Thickness(0, 0, 6, 4),
                };
                dBtn.Checked += (_, _) => wu.DurationDays = days;
                durRow.Children.Add(dBtn);
            }
            body.Children.Add(durRow);
        }

        // Botões de ação
        var buttons = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        buttons.Children.Add(Btn("Verificar estado", "Ghost", () => CheckTweakDetailedAsync(t), "Consulta o estado real atual sem alterar nada"));
        if (t.Supported && check.Status is Status.Recommended or Status.Available or Status.NotChecked)
        {
            string applyText = t is WindowsUpdatePauseTweak ? "Pausar atualizações" : t.IsSecurityOption ? "Desativar temporariamente" : "Aplicar ajuste";
            buttons.Children.Add(Btn(applyText, "Action", () => ApplyOneAsync(t), "Salva backup antes, aplica e valida"));
        }
        if (_engine.Active(t.Id) != null)
        {
            string revText = t is WindowsUpdatePauseTweak ? "Retomar atualizações" : t.IsSecurityOption ? "Reativar proteção" : "Reverter";
            buttons.Children.Add(Btn(revText, "Ghost", () => RevertOneAsync(t), "Restaura o estado salvo no backup"));
        }
        body.Children.Add(buttons);
        return Card(body);
    }

    Border Simple(string icon, string title, string description, string button, Func<Task> action, bool needsAdmin = false)
    {
        var body = new StackPanel();
        var head = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var iconBox = new Border { Style = (Style)FindResource("IconBadge"), Width = 34, Height = 34, Margin = new Thickness(0, 0, 12, 0) };
        iconBox.Child = new TextBlock
        {
            Text = icon, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 15,
            Foreground = (Brush)FindResource("Gold"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        head.Children.Add(iconBox);
        head.Children.Add(new TextBlock
        {
            Text = title, FontSize = 16.5, FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("Text"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
        });
        if (needsAdmin) head.Children.Add(MakePill("ADMIN", Color.FromRgb(0xFF, 0x7A, 0x1A)));
        body.Children.Add(head);
        body.Children.Add(Text(description, "Body", 10));
        var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        row.Children.Add(Btn(button, "Ghost", action));
        body.Children.Add(row);
        return Card(body);
    }

    static Task Open(string target)
    {
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        return Task.CompletedTask;
    }

    async Task CheckAsync(Tweak t) => _checks[t.Id] = await Task.Run(() => _engine.Check(t));

    async Task CheckTweakDetailedAsync(Tweak t)
    {
        var res = await Task.Run(() => _engine.Check(t));
        if (t is DefenderTweak def)
        {
            try
            {
                var (rt, tp, det) = await Task.Run(def.QueryDetailed);
                res = res with { Detail = det + (tp ? " — Tamper Protection impede desativação externa." : "") };
            }
            catch { }
        }
        else if (t is WindowsUpdatePauseTweak wu)
        {
            try
            {
                var (paused, expiry, blocked) = await Task.Run(wu.QueryDetailed);
                string extra = paused && expiry.HasValue
                    ? $"Pausado até {expiry.Value.ToLocalTime():dd/MM/yyyy HH:mm}"
                    : "Atualizações ativas (sem pausa)";
                if (blocked) extra += " · Bloqueado por política de grupo";
                res = res with { Detail = extra };
            }
            catch { }
        }
        else if (t is HvciTweak hvci)
        {
            try
            {
                var (cfg, vbsRun, hvciRun) = await Task.Run(hvci.QueryDetailed);
                string runStr = hvciRun == true ? "Ativo em execução" : hvciRun == false ? "Inativo em execução" : "Execução não informada";
                string vbsStr = vbsRun == true ? "VBS ativo" : vbsRun == false ? "VBS inativo" : "";
                res = res with { Detail = $"Registro: {(cfg ? "Habilitado" : "Desabilitado")} · {runStr}{(vbsStr != "" ? $" ({vbsStr})" : "")}" };
            }
            catch { }
        }
        _checks[t.Id] = res;
    }

    async void OnCheckAll(object sender, RoutedEventArgs e) => await Guard(async () =>
    {
        foreach (var t in Catalog.All.Where(x => !x.IsSecurityOption)) await CheckAsync(t);
        _window.ShowToast("Verificação completa dos ajustes concluída.");
    });

    async Task<bool> RunApplyAsync(IReadOnlyList<Tweak> tweaks)
    {
        var panel = new StackPanel();
        var bar = new ProgressBar { Height = 8, Maximum = tweaks.Count * 4 };
        var now = Text("Preparando...", "Body", 14);
        panel.Children.Add(bar);
        panel.Children.Add(now);
        _ = _window.ShowDialogAsync("Aplicando otimizações", panel, null, false);

        string[] steps = { "verificando estado atual", "salvando backup em disco", "aplicando configuração", "validando alteração" };
        var results = new List<(Tweak T, OpResult R)>();
        for (int n = 0; n < tweaks.Count; n++)
        {
            var t = tweaks[n];
            int offset = n * 4;
            var r = await Task.Run(() => _engine.ApplyAsync(t, i => Dispatcher.BeginInvoke(() =>
            {
                now.Text = $"[{n + 1}/{tweaks.Count}] {t.Name}: {steps[i]}...";
                bar.Value = offset + i + 1;
            })));
            results.Add((t, r));
            await CheckTweakDetailedAsync(t);
        }

        var report = new StackPanel();
        foreach (var (t, r) in results)
        {
            var item = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 0, 0, 8) };
            var inner = new StackPanel();
            var line = Text((r.Success ? "✓  " : "✕  ") + t.Name, "Body", 0);
            line.FontWeight = FontWeights.SemiBold;
            line.Foreground = r.Success ? (Brush)FindResource("Ok") : (Brush)FindResource("Danger");
            inner.Children.Add(line);
            inner.Children.Add(Text(r.Message, "Label", 4));
            item.Child = inner;
            report.Children.Add(item);
        }
        _window.Busy = false;
        int ok = results.Count(x => x.R.Success);
        var shown = _window.ShowDialogAsync(ok == results.Count ? "Otimização concluída" : $"{ok} de {results.Count} concluída(s)", report, "Fechar", false);
        Fx.FadeIn(report, 0, 380);
        await shown;
        return ok == results.Count;
    }

    async Task ApplyOneAsync(Tweak t)
    {
        var check = await Task.Run(() => _engine.Check(t));
        _checks[t.Id] = check;
        if (check.Status is Status.Applied or Status.RevertAvailable or Status.RebootRequired)
        {
            _window.Busy = false;
            await Info(t.Name, "Este ajuste já está aplicado no estado alvo.");
            return;
        }

        string extra = "";
        if (t is WindowsUpdatePauseTweak wu)
            extra = $"\n\nDuração selecionada: {(wu.DurationDays == 1 ? "24 horas" : $"{wu.DurationDays} dias")}.";
        if (t.IsSecurityOption)
            extra += "\n\nAVISO DE SEGURANÇA: Esta opção reduz a proteção do Windows e exige sua confirmação explícita.";

        var msg = t.Description + "\n\nO que muda: " + t.Changes + extra +
                  (t.Risk != null ? "\n\nAtenção: " + t.Risk : "") +
                  (t.NeedsAdmin ? "\n\nO Windows vai solicitar permissão de administrador." : "") +
                  "\n\nO estado anterior será salvo em backup antes de alterar.";
        if (!await Confirm(t.Name, msg, t.IsSecurityOption ? "Confirmar alteração" : "Aplicar")) return;
        await RunApplyAsync(new[] { t });
    }

    async Task RevertOneAsync(Tweak t)
    {
        var warning = await Task.Run(() => _engine.RevertWarning(t));
        var msg = (warning ?? "O estado salvo antes da alteração será restaurado.") +
                  (t.NeedsAdmin ? "\n\nO Windows vai pedir permissão de administrador." : "");
        if (!await Confirm("Reverter: " + t.Name, msg, "Reverter")) return;
        var r = await Task.Run(() => _engine.RevertAsync(t));
        await CheckTweakDetailedAsync(t);
        _window.Busy = false;
        await Info(r.Success ? "Revertido com sucesso" : "Não foi possível reverter", r.Message);
    }

    async void OnOneClick(object sender, RoutedEventArgs e) => await Guard(async () =>
    {
        var safe = Catalog.All.Where(t => t.Safe && !t.NeedsAdmin && !t.IsSecurityOption).ToList();
        foreach (var t in safe) await CheckAsync(t);
        var candidates = safe.Where(t => _checks[t.Id].Status == Status.Recommended).ToList();
        if (candidates.Count == 0)
        {
            var errors = safe.Where(t => _checks[t.Id].Status is Status.Error or Status.Attention).ToList();
            _window.Busy = false;
            await Info("Nada para aplicar agora", errors.Count == 0
                ? "As otimizações seguras já estão aplicadas ou não se aplicam a este Windows."
                : "Estes itens precisam de atenção:\n" + string.Join("\n", errors.Select(t => $"• {t.Name}: {_checks[t.Id].Detail}")));
            return;
        }

        var panel = new StackPanel();
        panel.Children.Add(Text("Desmarque o que não quiser. Opções avançadas e de segurança nunca são incluídas aqui.", "Body", 0));
        var boxes = new List<(Tweak T, CheckBox Box)>();
        foreach (var t in candidates)
        {
            var item = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 10, 0, 0) };
            var stack = new StackPanel();
            var box = new CheckBox { Content = t.Name, IsChecked = true, Style = (Style)FindResource("Switch"), Margin = new Thickness(0) };
            stack.Children.Add(box);
            stack.Children.Add(Text(t.Changes, "Mono", 6));
            if (t.Risk != null)
            {
                var r = Text("Atenção: " + t.Risk, "Label", 4);
                r.Foreground = (Brush)FindResource("Orange");
                stack.Children.Add(r);
            }
            item.Child = stack;
            panel.Children.Add(item);
            boxes.Add((t, box));
        }
        if (!await _window.ShowDialogAsync("Análise rápida concluída", panel, "Aplicar selecionadas", true)) return;
        var chosen = boxes.Where(b => b.Box.IsChecked == true).Select(b => b.T).ToList();
        if (chosen.Count > 0) await RunApplyAsync(chosen);
    });

    void RenderHistory()
    {
        var history = _engine.History();
        if (history.Count == 0)
        {
            var empty = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 18) };
            empty.Children.Add(new TextBlock
            {
                Text = "\uE81C", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 28, Foreground = (Brush)FindResource("Muted"), HorizontalAlignment = HorizontalAlignment.Center,
            });
            var title = Text("Nenhuma operação registrada ainda.", "Body", 10);
            title.FontWeight = FontWeights.SemiBold;
            title.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Children.Add(title);
            var sub = Text("Quando você aplicar ajustes, criar pontos de restauração ou limpar arquivos, o registro aparecerá aqui.", "Label", 4);
            sub.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Children.Add(sub);
            List.Children.Add(Card(empty));
            return;
        }
        if (history.Any(r => r.Revertible))
            List.Children.Add(Simple("\uE7A7", "Restaurar tudo o que o SOLARIS alterou",
                "Reverte cada ajuste usando o backup salvo em disco. Limpezas de arquivos e pontos de restauração não são afetados.",
                "Restaurar tudo", RevertAllAsync));
        foreach (var r in history)
        {
            var body = new StackPanel();
            var head = new DockPanel();
            var badge = MakeStatusBadge(r.Success ? "Concluído" : "Falha",
                r.Success ? Color.FromRgb(0x3D, 0xD6, 0x8C) : Color.FromRgb(0xFF, 0x52, 0x47));
            DockPanel.SetDock(badge, Dock.Right);
            head.Children.Add(badge);

            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var title = Text(r.Name, "Body", 0);
            title.FontSize = 16;
            title.FontWeight = FontWeights.SemiBold;
            left.Children.Add(title);
            if (!string.IsNullOrWhiteSpace(r.Category))
                left.Children.Add(MakePill(r.Category.ToUpperInvariant(), Color.FromRgb(0x9E, 0x9A, 0x90)));
            head.Children.Add(left);
            body.Children.Add(head);

            if (r.When != default) body.Children.Add(Text(r.When.ToString("dd/MM/yyyy HH:mm:ss"), "Label", 4));
            body.Children.Add(Text(r.Message, "Body", 8));
            if (!string.IsNullOrWhiteSpace(r.Details))
                body.Children.Add(Text(r.Details, "Mono", 6));

            if (r.Before.Count > 0)
            {
                var diff = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 10, 0, 0) };
                var diffStack = new StackPanel();
                diffStack.Children.Add(Text("Antes: " + r.Before.Describe(), "Mono", 0));
                diffStack.Children.Add(Text("Aplicado: " + r.After.Describe(), "Mono", 4));
                diff.Child = diffStack;
                body.Children.Add(diff);
            }

            var t = Catalog.All.FirstOrDefault(x => x.Id == r.TweakId);
            if (r.Revertible && t != null)
            {
                var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
                row.Children.Add(Btn("Reverter", "Ghost", () => RevertOneAsync(t)));
                body.Children.Add(row);
            }
            List.Children.Add(Card(body));
        }
    }

    async Task RevertAllAsync()
    {
        var active = _engine.History().Where(r => r.Revertible).ToList();
        var lines = new List<string>();
        var list = new List<Tweak>();
        foreach (var rec in active)
        {
            var t = Catalog.All.FirstOrDefault(x => x.Id == rec.TweakId);
            if (t == null) continue;
            string? warning;
            try { warning = await Task.Run(() => _engine.RevertWarning(t)); }
            catch (Exception ex) { lines.Add($"✕  {t.Name}: {ex.Message}"); continue; }
            if (warning != null) { lines.Add($"–  {t.Name}: alterado fora do SOLARIS. Reverta individualmente, se quiser."); continue; }
            list.Add(t);
        }
        if (list.Count > 0 && !await Confirm("Restaurar tudo", "Serão restaurados:\n\n" + string.Join("\n", list.Select(t => "• " + t.Name + (t.NeedsAdmin ? "  (pede administrador)" : ""))), "Restaurar")) return;
        foreach (var t in list)
        {
            var r = await Task.Run(() => _engine.RevertAsync(t));
            lines.Add((r.Success ? "✓  " : "✕  ") + t.Name + ": " + r.Message);
            await CheckTweakDetailedAsync(t);
        }
        _window.Busy = false;
        await Info("Resultado da restauração", string.Join("\n\n", lines));
    }
}
