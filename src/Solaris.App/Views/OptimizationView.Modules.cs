using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Solaris.App.Controls;
using Solaris.App.Services;
using Solaris.Optimizations;

namespace Solaris.App.Views;

public partial class OptimizationView
{
    SmartScanReport? _lastScan;
    GamingProfile _selectedProfile = GamingProfile.Balanced;
    List<StartupEntry>? _startupApps;
    List<RunningServiceInfo>? _runningServices;
    NvidiaInfo? _nvidiaInfo;
    List<ProcessItem>? _processes;
    List<NetworkAdapterInfo>? _adapters;
    PingReport? _pingReport;
    string _pingTarget = "1.1.1.1";

    // =========================================================================
    // 1. SMART SCAN (Seção 4)
    // =========================================================================
    void RenderSmartScan()
    {
        var intro = new StackPanel();
        var head = new DockPanel();
        var runBtn = Btn(_lastScan == null ? "Iniciar Smart Scan" : "Executar nova análise", "Action", RunSmartScanAsync);
        runBtn.Margin = new Thickness(0);
        DockPanel.SetDock(runBtn, Dock.Right);
        head.Children.Add(runBtn);

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        left.Children.Add(new TextBlock { Text = "SMART SCAN — ANÁLISE INTELIGENTE", Style = (Style)FindResource("Kicker") });
        left.Children.Add(new TextBlock
        {
            Text = "Analisa configurações do sistema, energia, jogos, armazenamento, inicialização e uso de memória sem alterar nada automaticamente.",
            Style = (Style)FindResource("Body"),
        });
        head.Children.Add(left);
        intro.Children.Add(head);
        List.Children.Add(StaticCard(intro));

        if (_lastScan == null)
        {
            List.Children.Add(Card(Text("Clique em 'Iniciar Smart Scan' para diagnosticar este computador e receber recomendações classificadas.", "Body", 0)));
            return;
        }

        // Contadores
        var stats = new UniformGridSlim(5);
        stats.Add(MakeStatTile("RECOMENDADOS", _lastScan.RecommendedCount.ToString(), ThemeService.Gold));
        stats.Add(MakeStatTile("OPCIONAIS", _lastScan.OptionalCount.ToString(), Color.FromRgb(0x58, 0xA6, 0xFF)));
        stats.Add(MakeStatTile("ATENÇÃO", _lastScan.AttentionCount.ToString(), Color.FromRgb(0xFF, 0x7A, 0x1A)));
        stats.Add(MakeStatTile("AVANÇADOS", _lastScan.AdvancedCount.ToString(), Color.FromRgb(0x9E, 0x9A, 0x90)));
        stats.Add(MakeStatTile("JÁ OTIMIZADOS", _lastScan.AlreadyOptimizedCount.ToString(), Color.FromRgb(0x3D, 0xD6, 0x8C)));
        List.Children.Add(stats.Grid);

        var selectable = new List<(Tweak Tweak, CheckBox Box)>();
        foreach (var f in _lastScan.Findings)
        {
            var (sevLabel, sevColor) = f.Severity switch
            {
                ScanSeverity.Recommended => ("Recomendado", ThemeService.Gold),
                ScanSeverity.Optional => ("Opcional", Color.FromRgb(0x58, 0xA6, 0xFF)),
                ScanSeverity.Attention => ("Atenção", Color.FromRgb(0xFF, 0x7A, 0x1A)),
                ScanSeverity.Advanced => ("Avançado", Color.FromRgb(0x9E, 0x9A, 0x90)),
                _ => ("Já otimizado", Color.FromRgb(0x3D, 0xD6, 0x8C)),
            };

            var body = new StackPanel();
            var top = new DockPanel();
            var badge = MakeStatusBadge(sevLabel, sevColor);
            DockPanel.SetDock(badge, Dock.Right);
            top.Children.Add(badge);

            if (f.Tweak != null)
            {
                var cb = new CheckBox
                {
                    Content = f.Title + (f.Tweak.NeedsAdmin ? "  (Admin)" : ""),
                    IsChecked = f.SelectedByDefault,
                    Style = (Style)FindResource("Switch"),
                    Margin = new Thickness(0),
                };
                selectable.Add((f.Tweak, cb));
                top.Children.Add(cb);
            }
            else
            {
                var t = Text(f.Title, "Body", 0);
                t.FontSize = 15.5;
                t.FontWeight = FontWeights.SemiBold;
                top.Children.Add(t);
            }
            body.Children.Add(top);

            var box = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 10, 0, 0) };
            var info = new StackPanel();
            info.Children.Add(Text("Diagnóstico: " + f.Problem, "Body", 0));
            info.Children.Add(Text("Estado atual: " + f.CurrentState, "Mono", 4));
            info.Children.Add(Text("Recomendação: " + f.Recommendation, "Label", 6));
            info.Children.Add(Text("Benefício esperado: " + f.ExpectedBenefit, "Label", 3));
            info.Children.Add(Text($"Risco: {f.Risk}  ·  Reversível: {(f.Reversible ? "Sim" : "Não se aplica")}", "Label", 3));
            box.Child = info;
            body.Children.Add(box);
            List.Children.Add(Card(body));
        }

        if (selectable.Count > 0)
        {
            var applyBar = new DockPanel();
            var applyBtn = Btn("Aplicar recomendações selecionadas", "Action", async () =>
            {
                var chosen = selectable.Where(s => s.Box.IsChecked == true).Select(s => s.Tweak).ToList();
                if (chosen.Count == 0) { _window.ShowToast("Nenhum ajuste selecionado.", isError: true); return; }
                var preview = string.Join("\n", chosen.Select(t => $"• {t.Name}" + (t.NeedsAdmin ? " (pede administrador)" : "")));
                if (!await Confirm("Aplicar itens do Smart Scan", "Serão aplicados com backup individual:\n\n" + preview, "Aplicar")) return;
                await RunApplyAsync(chosen);
                await RunSmartScanAsync();
            });
            applyBtn.Margin = new Thickness(0);
            DockPanel.SetDock(applyBtn, Dock.Right);
            applyBar.Children.Add(applyBtn);
            applyBar.Children.Add(Text("Somente os itens marcados por você serão modificados. Opções de Segurança do Windows nunca entram no Smart Scan.", "Label", 0));
            List.Children.Add(StaticCard(applyBar));
        }
    }

    async Task RunSmartScanAsync()
    {
        _lastScan = await Task.Run(() => SmartScanService.Run(_engine, AppPaths.Data));
        foreach (var f in _lastScan.Findings.Where(x => x.Tweak != null))
            await CheckAsync(f.Tweak!);
        _window.ShowToast("Smart Scan concluído.");
    }

    // =========================================================================
    // 2. GAMING MODE (Seção 5)
    // =========================================================================
    void RenderGamingMode()
    {
        List.Children.Add(SectionBanner("\uE7FC", "PERFIS DE DESEMPENHO", "Gaming Mode",
            "Escolha um perfil para preparar o computador para jogar. Todos os itens têm seleção individual, backup e restauração."));

        var session = GamingModeService.LoadActiveSession(AppPaths.Data);
        if (session != null)
        {
            var activeBar = new DockPanel();
            var restoreBtn = Btn("Restaurar configurações anteriores", "Action", async () =>
            {
                if (!await Confirm("Restaurar Gaming Mode", "Os ajustes aplicados pela sessão de Gaming Mode serão revertidos para seus backups.", "Restaurar")) return;
                var results = await GamingModeService.RestoreSessionAsync(AppPaths.Data, _engine);
                foreach (var (tw, _) in results) await CheckAsync(tw);
                _window.Busy = false;
                string summary = results.Count == 0
                    ? "Nenhum ajuste pendente para reverter."
                    : string.Join("\n", results.Select(x => $"{(x.Result.Success ? "✓" : "✕")} {x.Tweak.Name}: {x.Result.Message}"));
                await Info("Restauração do Gaming Mode", summary);
            });
            restoreBtn.Margin = new Thickness(0);
            DockPanel.SetDock(restoreBtn, Dock.Right);
            activeBar.Children.Add(restoreBtn);

            var st = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            st.Children.Add(new TextBlock { Text = $"PERFIL ATIVO: {session.Profile}", Style = (Style)FindResource("Kicker") });
            st.Children.Add(Text($"Aplicado em {session.AppliedAt:dd/MM/yyyy HH:mm} ({session.AppliedTweakIds.Count} ajuste(s) registrados).", "Body", 2));
            activeBar.Children.Add(st);
            List.Children.Add(StaticCard(activeBar));
        }

        // Cartões de seleção de perfil
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        foreach (var profile in new[] { GamingProfile.Balanced, GamingProfile.Gaming, GamingProfile.MaxPerformance })
        {
            var plan = GamingModeService.GetPlan(profile);
            bool selected = _selectedProfile == profile;
            var card = new Border
            {
                Style = (Style)FindResource("CardBox"),
                BorderBrush = selected ? (Brush)FindResource("Orange") : (Brush)FindResource("Stroke"),
                Background = selected ? (Brush)FindResource("HeroFill") : (Brush)FindResource("CardFill"),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            card.MouseLeftButtonUp += (_, _) => { _selectedProfile = profile; Render(); };

            var stack = new StackPanel();
            var top = new DockPanel();
            if (selected)
            {
                var sel = MakeStatusBadge("Selecionado", Color.FromRgb(0xFF, 0x7A, 0x1A));
                DockPanel.SetDock(sel, Dock.Right);
                top.Children.Add(sel);
            }
            top.Children.Add(new TextBlock { Text = plan.Title, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Text") });
            stack.Children.Add(top);
            stack.Children.Add(Text(plan.Summary, "Body", 8));
            stack.Children.Add(Text($"{plan.Tweaks.Count} ajuste(s) compatível(is)", "Kicker", 10));
            card.Child = stack;
            grid.Children.Add(card);
        }
        List.Children.Add(grid);

        // Detalhes do perfil selecionado
        var currentPlan = GamingModeService.GetPlan(_selectedProfile);
        var planBox = new StackPanel();
        planBox.Children.Add(new TextBlock { Text = $"AJUSTES DO PERFIL: {currentPlan.Title.ToUpperInvariant()}", Style = (Style)FindResource("Kicker") });
        planBox.Children.Add(Text(currentPlan.Warning, "Label", 4));

        var boxes = new List<(Tweak Tweak, CheckBox Box)>();
        foreach (var t in currentPlan.Tweaks)
        {
            var chk = _checks.TryGetValue(t.Id, out var c) ? c : _engine.Check(t);
            _checks[t.Id] = chk;
            bool alreadyDone = chk.Status is Status.Applied or Status.RevertAvailable or Status.RebootRequired;

            var row = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 10, 0, 0) };
            var dock = new DockPanel();
            var stBadge = MakeStatusBadge(Badge(chk.Status).Label, Badge(chk.Status).Color);
            DockPanel.SetDock(stBadge, Dock.Right);
            dock.Children.Add(stBadge);

            var inner = new StackPanel();
            var cb = new CheckBox
            {
                Content = t.Name + (t.NeedsAdmin ? "  (Admin)" : "") + (t.RequiresReboot ? "  (Reiniciar)" : ""),
                IsChecked = !alreadyDone,
                IsEnabled = !alreadyDone,
                Style = (Style)FindResource("Switch"),
                Margin = new Thickness(0),
            };
            inner.Children.Add(cb);
            inner.Children.Add(Text(t.Benefit, "Label", 5));
            inner.Children.Add(Text("Estado atual: " + chk.Detail, "Mono", 3));
            dock.Children.Add(inner);
            row.Child = dock;
            planBox.Children.Add(row);
            if (!alreadyDone) boxes.Add((t, cb));
        }

        var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        actions.Children.Add(Btn($"Aplicar perfil {currentPlan.Title}", "Action", async () =>
        {
            var chosen = boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Tweak).ToList();
            if (chosen.Count == 0) { _window.Busy = false; await Info("Gaming Mode", "Todos os ajustes selecionados já estão aplicados."); return; }

            var msg = $"Perfil: {currentPlan.Title}\n\n" + currentPlan.Warning + "\n\nSerão aplicados:\n" +
                      string.Join("\n", chosen.Select(x => $"• {x.Name}" + (x.NeedsAdmin ? " (pede administrador)" : "")));
            if (!await Confirm("Confirmar Gaming Mode", msg, "Aplicar perfil")) return;

            await RunApplyAsync(chosen);
            var appliedNow = chosen.Where(t => _engine.Active(t.Id) != null).Select(t => t.Id).ToList();
            if (appliedNow.Count > 0) GamingModeService.SaveSession(AppPaths.Data, _selectedProfile, appliedNow);
        }));
        planBox.Children.Add(actions);
        List.Children.Add(StaticCard(planBox));
    }

    // =========================================================================
    // 3. WINDOWS EXTRAS (Limpeza inteligente, Unidades, Inicialização, Serviços)
    // =========================================================================
    void RenderWindowsExtras()
    {
        List.Children.Add(SectionBanner("\uE74D", "MANUTENÇÃO & ARMAZENAMENTO", "Limpeza Inteligente e Otimização de Unidades",
            "Valida caminhos antes de remover arquivos e permite acionar TRIM/otimização oficial do Windows nas unidades fixas."));

        List.Children.Add(Simple("\uE74D", "Arquivos temporários do usuário",
            "Analisa arquivos com mais de 24 h na pasta Temp do usuário e apaga apenas após sua confirmação.",
            "Analisar Temp", () => CleanAsync("Temporários do usuário", () => Cleanup.UserTemp, TimeSpan.FromHours(24))));
        List.Children.Add(Simple("\uE7F4", "Cache de shaders DirectX",
            "O Windows recria este cache automaticamente. Jogos podem demorar mais na primeira carga após limpar.",
            "Analisar cache", () => CleanAsync("Cache de shaders DirectX", () => Cleanup.ShaderCache, TimeSpan.Zero)));
        List.Children.Add(Simple("\uE74D", "Arquivos temporários do Windows",
            "Limpa somente arquivos soltos antigos na raiz de Windows\\Temp (sem subpastas, por segurança).",
            "Analisar Windows\\Temp", WindowsTempAsync, needsAdmin: true));
        List.Children.Add(Simple("\uE9D5", "Verificação de integridade (SFC)",
            "Executa sfc /scannow numa janela administrativa do sistema para verificar arquivos protegidos do Windows.",
            "Executar SFC", RunSfcAsync, needsAdmin: true));

        // Otimizar unidades (Retrim / Defrag oficial)
        var drivesPanel = new StackPanel();
        drivesPanel.Children.Add(new TextBlock { Text = "OTIMIZAR UNIDADES DE ARMAZENAMENTO (TRIM / DESFRAGMENTAÇÃO)", Style = (Style)FindResource("Kicker"), Margin = new Thickness(0, 0, 0, 8) });
        try
        {
            foreach (var d in DriveInfo.GetDrives().Where(x => x.DriveType == DriveType.Fixed && x.IsReady))
            {
                var row = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 0, 0, 8) };
                var dock = new DockPanel();
                var driveName = d.Name;
                var optBtn = Btn("Otimizar / TRIM", "Ghost", async () =>
                {
                    if (!await Confirm("Otimizar unidade " + driveName.TrimEnd('\\'),
                        "Executa a ferramenta oficial do Windows (defrag.exe /O), que envia Retrim em SSDs ou otimiza HDDs.\n\nSolicita administrador.", "Executar")) return;
                    var r = await WindowsServicesHelper.OptimizeDriveAsync(driveName, _engine);
                    _window.Busy = false;
                    await Info("Otimização de unidade", r.Message);
                });
                optBtn.Margin = new Thickness(0);
                DockPanel.SetDock(optBtn, Dock.Right);
                dock.Children.Add(optBtn);

                var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                info.Children.Add(new TextBlock { Text = $"{d.Name.TrimEnd('\\')} ({d.DriveFormat})", FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Text") });
                info.Children.Add(Text($"{d.AvailableFreeSpace / 1073741824.0:0} GB livres de {d.TotalSize / 1073741824.0:0} GB", "Label", 2));
                dock.Children.Add(info);
                row.Child = dock;
                drivesPanel.Children.Add(row);
            }
        }
        catch { drivesPanel.Children.Add(Text("Não foi possível listar as unidades.", "Label")); }
        List.Children.Add(StaticCard(drivesPanel));

        // Aplicativos de Inicialização
        var stPanel = new StackPanel();
        var stHead = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var loadSt = Btn(_startupApps == null ? "Carregar inicialização" : "Atualizar lista", "Ghost", async () =>
        {
            _startupApps = await Task.Run(WindowsServicesHelper.ListStartupApps);
        });
        loadSt.Margin = new Thickness(0);
        DockPanel.SetDock(loadSt, Dock.Right);
        stHead.Children.Add(loadSt);
        stHead.Children.Add(new TextBlock { Text = "PROGRAMAS NA INICIALIZAÇÃO DO WINDOWS", Style = (Style)FindResource("Kicker"), VerticalAlignment = VerticalAlignment.Center });
        stPanel.Children.Add(stHead);

        if (_startupApps == null)
            stPanel.Children.Add(Text("Clique em 'Carregar inicialização' para listar os programas configurados no Registro e identificar itens opcionais.", "Label", 0));
        else if (_startupApps.Count == 0)
            stPanel.Children.Add(Text("Nenhuma entrada encontrada nas chaves Run.", "Label", 0));
        else
        {
            foreach (var item in _startupApps)
            {
                var row = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 0, 0, 8) };
                var dock = new DockPanel();
                if (item.CanToggleSafely)
                {
                    bool targetState = !item.Enabled;
                    var tBtn = Btn(item.Enabled ? "Desativar" : "Ativar", "Ghost", async () =>
                    {
                        var r = WindowsServicesHelper.ToggleUserStartup(item.Name, targetState);
                        _engine.Log($"Inicialização: {item.Name}", r, "Windows");
                        _startupApps = await Task.Run(WindowsServicesHelper.ListStartupApps);
                        _window.ShowToast(r.Message, !r.Success);
                    });
                    tBtn.Margin = new Thickness(8, 0, 0, 0);
                    DockPanel.SetDock(tBtn, Dock.Right);
                    dock.Children.Add(tBtn);
                }
                var badge = MakeStatusBadge(item.Enabled ? "Ativo" : "Desativado",
                    item.Enabled ? Color.FromRgb(0x3D, 0xD6, 0x8C) : Color.FromRgb(0x8A, 0x86, 0x7E));
                DockPanel.SetDock(badge, Dock.Right);
                dock.Children.Add(badge);

                var info = new StackPanel();
                info.Children.Add(new TextBlock { Text = $"{item.Name}  ·  {item.Scope}", FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Text") });
                info.Children.Add(Text(item.Assessment, "Label", 2));
                info.Children.Add(Text(item.Command, "Mono", 3));
                dock.Children.Add(info);
                row.Child = dock;
                stPanel.Children.Add(row);
            }
        }
        List.Children.Add(StaticCard(stPanel));

        // Serviços com maior consumo
        var svcPanel = new StackPanel();
        var svcHead = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var loadSvc = Btn(_runningServices == null ? "Inspecionar serviços" : "Atualizar", "Ghost", async () =>
        {
            _runningServices = await Task.Run(() => WindowsServicesHelper.ListHeavyServices(12));
        });
        loadSvc.Margin = new Thickness(0);
        DockPanel.SetDock(loadSvc, Dock.Right);
        svcHead.Children.Add(loadSvc);
        svcHead.Children.Add(new TextBlock { Text = "SERVIÇOS EM EXECUÇÃO COM MAIOR CONSUMO DE MEMÓRIA", Style = (Style)FindResource("Kicker"), VerticalAlignment = VerticalAlignment.Center });
        svcPanel.Children.Add(svcHead);

        if (_runningServices == null)
            svcPanel.Children.Add(Text("Lista somente-leitura dos serviços ativos ordenados por memória RAM. Serviços essenciais nunca são desativados automaticamente.", "Label", 0));
        else
        {
            foreach (var s in _runningServices)
            {
                var row = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 0, 0, 6) };
                var dock = new DockPanel();
                var mem = new TextBlock { Text = $"{s.MemoryMb:0.#} MB", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Gold"), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(mem, Dock.Right);
                dock.Children.Add(mem);

                var info = new StackPanel();
                info.Children.Add(new TextBlock { Text = $"{s.ProcessName} (PID {s.Pid}) — {s.ServiceName}", FontSize = 13, FontWeight = FontWeights.Medium, Foreground = (Brush)FindResource("Text"), TextWrapping = TextWrapping.Wrap });
                info.Children.Add(Text(s.Note, "Label", 2));
                dock.Children.Add(info);
                row.Child = dock;
                svcPanel.Children.Add(row);
            }
        }
        List.Children.Add(StaticCard(svcPanel));
    }

    // =========================================================================
    // 4. GAMING EXTRAS (Preferência de GPU + Diagnóstico)
    // =========================================================================
    void RenderGamingExtras()
    {
        var gpuPanel = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var addBtn = Btn("Definir preferência para jogo (.exe)", "Action", async () =>
        {
            var dlg = new OpenFileDialog { Filter = "Executáveis (*.exe)|*.exe", Title = "Selecione o executável do jogo ou aplicativo" };
            if (dlg.ShowDialog() != true) return;
            var res = GpuAndNvidiaService.SetAppGpuPreference(dlg.FileName, 2, _engine);
            _window.ShowToast(res.Message, !res.Success);
        });
        addBtn.Margin = new Thickness(0);
        DockPanel.SetDock(addBtn, Dock.Right);
        head.Children.Add(addBtn);

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(new TextBlock { Text = "PREFERÊNCIA DE GPU POR APLICATIVO (DIRECTX)", Style = (Style)FindResource("Kicker") });
        left.Children.Add(Text("Força o Windows a usar a GPU de Alto Desempenho para jogos selecionados.", "Label", 2));
        head.Children.Add(left);
        gpuPanel.Children.Add(head);

        var prefs = GpuAndNvidiaService.ListGpuPreferences();
        if (prefs.Count == 0)
            gpuPanel.Children.Add(Text("Nenhum aplicativo configurado manualmente em UserGpuPreferences.", "Label", 4));
        else
        {
            foreach (var p in prefs)
            {
                var row = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 0, 0, 8) };
                var dock = new DockPanel();
                var rem = Btn("Restaurar padrão", "Ghost", () =>
                {
                    var res = GpuAndNvidiaService.SetAppGpuPreference(p.AppPath, 0, _engine);
                    _window.ShowToast(res.Message, !res.Success);
                    return Task.CompletedTask;
                });
                rem.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(rem, Dock.Right);
                dock.Children.Add(rem);

                var badge = MakeStatusBadge(p.Label, p.PreferenceCode == 2 ? Color.FromRgb(0x3D, 0xD6, 0x8C) : Color.FromRgb(0x9E, 0x9A, 0x90));
                DockPanel.SetDock(badge, Dock.Right);
                dock.Children.Add(badge);

                var info = new StackPanel();
                info.Children.Add(new TextBlock { Text = p.AppName, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Text") });
                info.Children.Add(Text(p.AppPath, "Mono", 2));
                dock.Children.Add(info);
                row.Child = dock;
                gpuPanel.Children.Add(row);
            }
        }
        List.Children.Add(StaticCard(gpuPanel));

        // Diagnóstico Gaming
        var diagPanel = new StackPanel();
        diagPanel.Children.Add(new TextBlock { Text = "DIAGNÓSTICO DE AMBIENTE PARA JOGOS", Style = (Style)FindResource("Kicker"), Margin = new Thickness(0, 0, 0, 8) });
        foreach (var d in GpuAndNvidiaService.DiagnoseGamingEnvironment(_engine))
        {
            var row = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 0, 0, 6) };
            var dock = new DockPanel();
            var b = MakeStatusBadge(d.Status, d.NeedsAttention ? ThemeService.Gold : Color.FromRgb(0x3D, 0xD6, 0x8C));
            DockPanel.SetDock(b, Dock.Right);
            dock.Children.Add(b);
            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = d.Title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Text") });
            info.Children.Add(Text(d.Detail, "Mono", 2));
            dock.Children.Add(info);
            row.Child = dock;
            diagPanel.Children.Add(row);
        }
        List.Children.Add(StaticCard(diagPanel));
    }

    // =========================================================================
    // 5. NVIDIA (Seção 3C)
    // =========================================================================
    void RenderNvidia()
    {
        _nvidiaInfo ??= GpuAndNvidiaService.InspectNvidia();
        var nv = _nvidiaInfo;

        var headPanel = new StackPanel();
        var top = new DockPanel();
        var refreshBtn = Btn("Atualizar leitura NVIDIA", "Ghost", async () =>
        {
            _nvidiaInfo = await Task.Run(GpuAndNvidiaService.InspectNvidia);
            _window.ShowToast("Informações NVIDIA atualizadas.");
        });
        refreshBtn.Margin = new Thickness(0);
        DockPanel.SetDock(refreshBtn, Dock.Right);
        top.Children.Add(refreshBtn);

        var left = new StackPanel();
        left.Children.Add(new TextBlock { Text = "DIAGNÓSTICO E ORIENTAÇÃO NVIDIA", Style = (Style)FindResource("Kicker") });
        left.Children.Add(new TextBlock { Text = nv.Model, FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Text"), Margin = new Thickness(0, 3, 0, 0) });
        top.Children.Add(left);
        headPanel.Children.Add(top);

        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, 14, 0, 0) };
        grid.Children.Add(MakeInfoTile("DRIVER NVIDIA", nv.NvidiaDriverVersion));
        grid.Children.Add(MakeInfoTile("VERSÃO WDDM (WINDOWS)", nv.WindowsDriverVersion));
        grid.Children.Add(MakeInfoTile("DATA DO DRIVER", nv.DriverDate));
        headPanel.Children.Add(grid);

        if (nv.Found)
        {
            var smiGrid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, 10, 0, 0) };
            smiGrid.Children.Add(MakeInfoTile("TEMPERATURA / USO GPU", $"{nv.TemperatureC ?? "Não disponível"}  ·  {nv.GpuLoadPct ?? "--"}"));
            smiGrid.Children.Add(MakeInfoTile("VRAM EM USO", nv.MemoryUsedMb != null ? $"{nv.MemoryUsedMb} / {nv.MemoryTotalMb}" : "Não disponível"));
            smiGrid.Children.Add(MakeInfoTile("CLOCK / P-STATE / ENERGIA", $"{nv.GraphicsClockMhz ?? "--"} · {nv.PowerState ?? "--"} · {nv.PowerDrawW ?? "--"}"));
            headPanel.Children.Add(smiGrid);
        }

        var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        actions.Children.Add(Btn("Verificar drivers oficiais NVIDIA", "Action", () => Open("https://www.nvidia.com/Download/index.aspx"),
            "Abre a página oficial de drivers da NVIDIA para conferir atualizações."));
        if (nv.HasControlPanel)
        {
            actions.Children.Add(Btn("Abrir Painel de Controle NVIDIA", "Ghost", () =>
            {
                string pf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "Control Panel Client", "nvcplui.exe");
                return Open(File.Exists(pf) ? pf : "nvcplui.exe");
            }));
        }
        headPanel.Children.Add(actions);
        List.Children.Add(StaticCard(headPanel));

        // Guia técnico honesto (limitações e recomendações)
        var guide = new StackPanel();
        guide.Children.Add(new TextBlock { Text = "LIMITAÇÕES DA API E RECOMENDAÇÕES VERIFICADAS PARA JOGOS", Style = (Style)FindResource("Kicker"), Margin = new Thickness(0, 0, 0, 8) });
        guide.Children.Add(Text("O SOLARIS não modifica arquivos do driver nem grava chaves não documentadas do Painel NVIDIA. Para ajustes específicos do driver, utilize o Painel de Controle NVIDIA ou NVIDIA App:", "Body", 0));

        var tips = new[]
        {
            ("Modo de Baixa Latência (Low Latency Mode)", "Em jogos limitados pela GPU (99% de uso), defina 'Ligado' ou 'Ultra' no perfil específico do jogo. Evite forçar globalmente se usar NVIDIA Reflex integrado no jogo (o Reflex já gerencia a fila)."),
            ("Gerenciamento de Energia (Power Management Mode)", "Mantenha 'Normal' nas configurações globais para economizar energia na área de trabalho e defina 'Preferência por desempenho máximo' apenas no perfil individual do jogo em Gerenciar as configurações em 3D → Configurações do programa."),
            ("Cache de Shader", "Mantenha o tamanho do cache de shader em 'Padrão do driver' ou maior caso tenha espaço em SSD."),
        };
        foreach (var (tTitle, tBody) in tips)
        {
            var box = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 8, 0, 0) };
            var st = new StackPanel();
            st.Children.Add(new TextBlock { Text = tTitle, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Gold") });
            st.Children.Add(Text(tBody, "Body", 4));
            box.Child = st;
            guide.Children.Add(box);
        }
        List.Children.Add(StaticCard(guide));
    }

    // =========================================================================
    // 6. RAM E PROCESSOS (Seção 3D)
    // =========================================================================
    void RenderRamAndProcesses()
    {
        var panel = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var refBtn = Btn("Atualizar processos", "Action", async () =>
        {
            _processes = await Task.Run(() => ProcessManagerService.GetTopConsumers(30));
            _window.ShowToast("Lista de processos atualizada.");
        });
        refBtn.Margin = new Thickness(0);
        DockPanel.SetDock(refBtn, Dock.Right);
        head.Children.Add(refBtn);

        var left = new StackPanel();
        left.Children.Add(new TextBlock { Text = "CONSUMO DE RAM & PROCESSOS ATIVOS", Style = (Style)FindResource("Kicker") });
        left.Children.Add(Text("Processos essenciais do Windows são protegidos e não podem ser encerrados. Nunca realizamos limpeza falsa de cache de RAM.", "Label", 2));
        head.Children.Add(left);
        panel.Children.Add(head);

        _processes ??= ProcessManagerService.GetTopConsumers(25);
        foreach (var p in _processes)
        {
            var row = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 0, 0, 6) };
            var dock = new DockPanel();

            if (!p.IsCritical)
            {
                var killBtn = Btn("Encerrar", "Ghost", async () =>
                {
                    if (!await Confirm($"Encerrar {p.Name}?",
                        $"Isso fechará o aplicativo '{p.Name}' (PID {p.Pid}, usando {p.MemoryMb:0.#} MB).\nDados não salvos nesse programa serão perdidos.",
                        "Encerrar processo")) return;
                    var r = ProcessManagerService.TerminateProcess(p.Pid, p.Name, _engine);
                    _processes = await Task.Run(() => ProcessManagerService.GetTopConsumers(25));
                    _window.ShowToast(r.Message, !r.Success);
                });
                killBtn.Margin = new Thickness(10, 0, 0, 0);
                DockPanel.SetDock(killBtn, Dock.Right);
                dock.Children.Add(killBtn);
            }

            var mem = new TextBlock
            {
                Text = $"{p.MemoryMb:0.#} MB", FontSize = 13.5, FontWeight = FontWeights.SemiBold,
                Foreground = p.MemoryMb >= 400 ? (Brush)FindResource("Orange") : (Brush)FindResource("Gold"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(mem, Dock.Right);
            dock.Children.Add(mem);

            var info = new StackPanel();
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock { Text = $"{p.Name} (PID {p.Pid})", FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Text") });
            titleRow.Children.Add(MakePill(p.CategoryLabel.ToUpperInvariant(),
                p.IsCritical ? Color.FromRgb(0x8A, 0x86, 0x7E) : p.IsBackgroundHint ? Color.FromRgb(0xFF, 0x7A, 0x1A) : Color.FromRgb(0x58, 0xA6, 0xFF)));
            info.Children.Add(titleRow);
            dock.Children.Add(info);

            row.Child = dock;
            panel.Children.Add(row);
        }
        List.Children.Add(StaticCard(panel));
    }

    // =========================================================================
    // 7. REDE (Seção 3E)
    // =========================================================================
    void RenderNetwork()
    {
        _adapters ??= NetworkDiagnosticsService.GetActiveAdapters();

        // Adaptadores e DNS atuais
        var adapPanel = new StackPanel();
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var refAdap = Btn("Atualizar adaptadores", "Ghost", async () =>
        {
            _adapters = await Task.Run(NetworkDiagnosticsService.GetActiveAdapters);
        });
        refAdap.Margin = new Thickness(0);
        DockPanel.SetDock(refAdap, Dock.Right);
        top.Children.Add(refAdap);
        top.Children.Add(new TextBlock { Text = "ADAPTADORES ATIVOS E SERVIDORES DNS ATUAIS", Style = (Style)FindResource("Kicker"), VerticalAlignment = VerticalAlignment.Center });
        adapPanel.Children.Add(top);

        if (_adapters.Count == 0)
            adapPanel.Children.Add(Text("Nenhum adaptador de rede ativo encontrado.", "Label", 0));
        else
        {
            foreach (var a in _adapters)
            {
                var row = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 0, 0, 8) };
                var st = new StackPanel();
                st.Children.Add(new TextBlock { Text = $"{a.Name}  ·  {a.Type}  ·  {a.SpeedMbps}", FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Text") });
                st.Children.Add(Text($"IPv4: {a.IPv4}   |   Gateway: {a.Gateway}", "Mono", 4));
                st.Children.Add(Text($"DNS atual: {a.DnsServers}", "Mono", 2));
                row.Child = st;
                adapPanel.Children.Add(row);
            }
        }
        List.Children.Add(StaticCard(adapPanel));

        // Teste de Latência, Jitter, Perda de Pacotes e DNS
        var testPanel = new StackPanel();
        testPanel.Children.Add(new TextBlock { Text = "DIAGNÓSTICO DE LATÊNCIA, JITTER, PERDA E DNS", Style = (Style)FindResource("Kicker") });
        testPanel.Children.Add(Text("Execute o teste para visualizar resultados reais antes de limpar DNS ou renovar a configuração IP.", "Label", 4));

        var targets = new WrapPanel { Margin = new Thickness(0, 10, 0, 6) };
        var gwTarget = _adapters.Select(x => x.Gateway).FirstOrDefault(g => g != "Sem gateway" && !string.IsNullOrWhiteSpace(g));
        var targetList = new List<(string Label, string Host)> { ("Cloudflare (1.1.1.1)", "1.1.1.1"), ("Google (8.8.8.8)", "8.8.8.8") };
        if (gwTarget != null) targetList.Add(($"Roteador ({gwTarget})", gwTarget));

        foreach (var (lbl, host) in targetList)
        {
            var rb = new RadioButton { Content = lbl, GroupName = "PingTarget", Style = (Style)FindResource("Chip"), IsChecked = _pingTarget == host };
            rb.Checked += (_, _) => _pingTarget = host;
            targets.Children.Add(rb);
        }
        testPanel.Children.Add(targets);

        var netBtns = new WrapPanel();
        netBtns.Children.Add(Btn("Executar teste de rede", "Action", async () =>
        {
            _pingReport = await NetworkDiagnosticsService.RunDiagnosticAsync(_pingTarget, 10);
            _window.ShowToast("Diagnóstico de rede concluído.");
        }));
        netBtns.Children.Add(Btn("Limpar cache DNS", "Ghost", async () =>
        {
            var r = await NetworkDiagnosticsService.FlushDnsAsync(_engine);
            _window.Busy = false;
            await Info("Cache DNS", r.Message);
        }));
        netBtns.Children.Add(Btn("Renovar IP (DHCP)", "Ghost", async () =>
        {
            if (!await Confirm("Renovar IP", "Executa ipconfig /release e ipconfig /renew. A conexão cairá por alguns segundos durante a renovação.", "Renovar")) return;
            var r = await NetworkDiagnosticsService.RenewIpAsync(_engine);
            _adapters = await Task.Run(NetworkDiagnosticsService.GetActiveAdapters);
            _window.Busy = false;
            await Info("Renovação de rede", r.Message);
        }));
        testPanel.Children.Add(netBtns);

        if (_pingReport != null)
        {
            var rep = _pingReport;
            var metrics = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(0, 14, 0, 0) };
            metrics.Children.Add(MakeInfoTile("LATÊNCIA MÉDIA", rep.AvgMs is double a ? $"{a:0.0} ms" : "Sem resposta"));
            metrics.Children.Add(MakeInfoTile("JITTER", rep.JitterMs is double j ? $"{j:0.0} ms" : "--"));
            metrics.Children.Add(MakeInfoTile("PERDA DE PACOTES", $"{rep.PacketLossPct:0.#}% ({rep.Received}/{rep.Sent})"));
            metrics.Children.Add(MakeInfoTile("RESOLUÇÃO DNS", rep.DnsLookupMs is double d ? $"{d:0.0} ms" : "Falhou"));
            testPanel.Children.Add(metrics);

            if (rep.MinMs is double mn && rep.MaxMs is double mx)
                testPanel.Children.Add(Text($"Faixa medida em {_pingTarget}: mínimo {mn:0} ms · máximo {mx:0} ms", "Mono", 8));

            var recBox = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 10, 0, 0) };
            var recStack = new StackPanel();
            recStack.Children.Add(new TextBlock { Text = "DIAGNÓSTICO E RECOMENDAÇÕES", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Gold") });
            foreach (var rec in rep.Recommendations)
                recStack.Children.Add(Text("• " + rec, "Body", 4));
            recBox.Child = recStack;
            testPanel.Children.Add(recBox);
        }
        List.Children.Add(StaticCard(testPanel));
    }

    // =========================================================================
    // 8. AVANÇADO -> SEGURANÇA DO WINDOWS (Seção 8 - Isolada)
    // =========================================================================
    void RenderSecuritySection()
    {
        List.Children.Add(SectionBanner("\uE72E", "ÁREA ISOLADA — USO POR SUA CONTA E RISCO", "Segurança do Windows",
            "Estas 3 opções podem reduzir a proteção do computador. Nunca entram no Smart Scan, Gaming Mode ou Otimizar meu PC e exigem confirmação individual."));

        foreach (var t in Catalog.All.Where(t => t.IsSecurityOption))
            List.Children.Add(TweakCard(t));
    }

    // =========================================================================
    // LIMPEZA + HELPERS VISUAIS
    // =========================================================================
    async Task CleanAsync(string name, Func<string> root, TimeSpan age)
    {
        var plan = await Task.Run(() => Cleanup.Scan(root(), age, AppPaths.Data));
        if (plan.Files.Count == 0) { _window.Busy = false; await Info(name, "Nada para limpar em " + plan.Root); return; }
        var sample = string.Join("\n", plan.Files.Take(8));
        if (!await Confirm(name, $"{plan.Files.Count} arquivo(s), {plan.Bytes / 1048576.0:0.#} MB, em:\n{plan.Root}\n\nExemplos:\n{sample}\n\nApagar? Isso não pode ser desfeito.", "Apagar")) return;
        var r = await Task.Run(() => Cleanup.Run(plan));
        _engine.Log(name, r, "Limpeza");
        _window.Busy = false;
        await Info(name, r.Message);
    }

    async Task WindowsTempAsync()
    {
        int code = await AdminHelper.RunAsync("clean-windows-temp");
        string message = code switch
        {
            0 => "Todos os arquivos listados foram apagados.",
            6 => "Limpeza parcial: alguns arquivos não puderam ser apagados (em uso ou protegidos).",
            4 => "Você cancelou. Nada foi apagado.",
            5 => "Não havia arquivos antigos para apagar.",
            _ => $"A limpeza não foi concluída (código {code}).",
        };
        if (code != 4 && code != 5) _engine.Log("Temporários do Windows", new OpResult(code == 0, message), "Limpeza");
        _window.Busy = false;
        await Info("Temporários do Windows", message);
    }

    async Task RunSfcAsync()
    {
        int code = await AdminHelper.RunAsync("sfc");
        _window.Busy = false;
        await Info("SFC", code == 0
            ? "O SFC foi aberto em outra janela. Acompanhe e leia o resultado lá; o SOLARIS não interpreta esse resultado."
            : $"Não foi possível abrir o SFC (código {code}).");
    }

    Border MakeInfoTile(string label, string value)
    {
        var box = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 0, 6, 0) };
        var st = new StackPanel();
        st.Children.Add(new TextBlock { Text = label, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Muted") });
        st.Children.Add(new TextBlock { Text = value, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Text"), Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
        box.Child = st;
        return box;
    }

    Border MakeStatTile(string label, string value, Color accent)
    {
        var box = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 0, 6, 0) };
        var st = new StackPanel();
        st.Children.Add(new TextBlock { Text = label, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Muted") });
        st.Children.Add(new TextBlock { Text = value, FontSize = 20, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(accent), Margin = new Thickness(0, 2, 0, 0) });
        box.Child = st;
        return box;
    }

    sealed class UniformGridSlim
    {
        public System.Windows.Controls.Primitives.UniformGrid Grid { get; }
        public UniformGridSlim(int cols) => Grid = new() { Columns = cols, Margin = new Thickness(7, 0, 1, 6) };
        public void Add(UIElement el) => Grid.Children.Add(el);
    }
}
