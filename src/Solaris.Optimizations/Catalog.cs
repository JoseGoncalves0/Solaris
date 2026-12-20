using System.Collections.Generic;

namespace Solaris.Optimizations;

public static class Catalog
{
    public const string Windows = "Windows";
    public const string Games = "Gaming";
    public const string Ram = "RAM e processos";
    public const string Advanced = "Avançado";

    const string CV = @"Software\Microsoft\Windows\CurrentVersion";

    public static IReadOnlyList<Tweak> All { get; } = new Tweak[]
    {
        // A. WINDOWS
        new RegistryTweak
        {
            Id = "transparency", Category = Windows, Name = "Efeitos de transparência",
            Description = "Desliga o efeito de vidro (Mica/Acrylic) na barra de tarefas e menus.",
            Benefit = "Reduz carga gráfica da interface. Mais perceptível em vídeos integrados.",
            RiskLevel = RiskLevel.Low,
            Changes = @"HKCU\...\Themes\Personalize: EnableTransparency = 0",
            Values = new[] { (CV + @"\Themes\Personalize", "EnableTransparency", 0) }
        },
        new RegistryTweak
        {
            Id = "taskbar-animations", Category = Windows, Name = "Animações da barra de tarefas",
            Description = "Desliga as animações de ícones e menus da barra de tarefas.",
            Benefit = "Sensação de resposta mais imediata na área de trabalho. Não aumenta FPS.",
            RiskLevel = RiskLevel.Low,
            Changes = @"HKCU\...\Explorer\Advanced: TaskbarAnimations = 0",
            Values = new[] { (CV + @"\Explorer\Advanced", "TaskbarAnimations", 0) }
        },
        new RegistryStringTweak
        {
            Id = "window-animations", Category = Windows, Name = "Animações ao minimizar e maximizar janelas",
            Description = "Desativa a animação de transição das janelas no gerenciador de área de trabalho.",
            Benefit = "Abertura e alternância visual de janelas mais instantânea.",
            RiskLevel = RiskLevel.Low,
            Changes = @"HKCU\Control Panel\Desktop\WindowMetrics: MinAnimate = 0",
            AllowedValues = new[] { "0", "1" },
            Values = new[] { (@"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0") }
        },
        new PowerPlanTweak
        {
            Id = "power-plan", Category = Windows, Name = "Plano de energia: Alto desempenho",
            Description = "Troca o plano de energia ativo do Windows para Alto desempenho.",
            Benefit = "Evita redução agressiva de clock em jogos e cargas intensas.",
            Risk = "Aumenta consumo elétrico, temperatura e reduz a duração da bateria em notebooks. Nem todo equipamento libera este plano.",
            RiskLevel = RiskLevel.Medium,
            Changes = "Plano de energia ativo (o GUID anterior é salvo para reversão)."
        },
        new TrimTweak
        {
            Id = "ssd-trim", Category = Windows, Name = "TRIM para SSDs (DisableDeleteNotify)",
            Description = "Verifica se o comando TRIM está ativo no sistema de arquivos NTFS para manter o desempenho de escrita em SSDs.",
            Benefit = "Evita degradação gradual de velocidade e desgaste desnecessário em SSDs.",
            RiskLevel = RiskLevel.Low,
            Changes = "fsutil behavior set DisableDeleteNotify 0"
        },
        new RegistryTweak
        {
            Id = "suggestions", Category = Windows, Safe = true, Name = "Sugestões e conteúdo promocional",
            Description = "Desliga dicas, recomendações e conteúdo promocional exibido pelo Windows.",
            Benefit = "Menos distrações e notificações desnecessárias na interface.",
            RiskLevel = RiskLevel.Low,
            Changes = @"HKCU\...\ContentDeliveryManager: 338388, 338389 e SystemPaneSuggestionsEnabled = 0",
            Values = new[]
            {
                (CV + @"\ContentDeliveryManager", "SubscribedContent-338388Enabled", 0),
                (CV + @"\ContentDeliveryManager", "SubscribedContent-338389Enabled", 0),
                (CV + @"\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", 0)
            }
        },
        new RegistryTweak
        {
            Id = "sync-ads", Category = Windows, Safe = true, Name = "Avisos no Explorador de Arquivos",
            Description = "Oculta avisos promocionais de provedores de sincronização no Explorador.",
            Benefit = "Navegação mais limpa nas pastas do Windows.",
            Risk = "Avisos legítimos do OneDrive dentro do Explorador também ficam ocultos.",
            RiskLevel = RiskLevel.Low,
            Changes = @"HKCU\...\Explorer\Advanced: ShowSyncProviderNotifications = 0",
            Values = new[] { (CV + @"\Explorer\Advanced", "ShowSyncProviderNotifications", 0) }
        },
        new RegistryTweak
        {
            Id = "search-box", Category = Windows, Name = "Pesquisa compacta na barra de tarefas",
            Description = "Substitui a barra de pesquisa larga por um ícone compacto.",
            Benefit = "Mais espaço útil na barra de tarefas (preferência visual).",
            RiskLevel = RiskLevel.Low,
            Changes = @"HKCU\...\Search: SearchboxTaskbarMode = 1",
            Values = new[] { (CV + @"\Search", "SearchboxTaskbarMode", 1) }
        },

        // B. GAMING
        new RegistryTweak
        {
            Id = "game-mode", Category = Games, Safe = true, Name = "Modo de Jogo do Windows",
            Description = "Ativa o Windows Game Mode para priorizar o jogo em primeiro plano.",
            Benefit = "Adia atualizações e tarefas de fundo durante partidas. Ganho modesto e estável.",
            RiskLevel = RiskLevel.Low,
            Changes = @"HKCU\Software\Microsoft\GameBar: AllowAutoGameMode = 1, AutoGameModeEnabled = 1",
            Values = new[] { (@"Software\Microsoft\GameBar", "AllowAutoGameMode", 1), (@"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1) }
        },
        new WindowedGamesTweak
        {
            Id = "windowed-games", Category = Games, Safe = true, MinBuild = 22000, Name = "Otimizações para jogos em janela",
            Description = "Ativa o modelo de apresentação otimizado do Windows 11 para jogos DX10/DX11 em janela ou sem bordas.",
            Benefit = "Pode reduzir latência de exibição e habilitar Auto HDR/VRR em modo janela.",
            RiskLevel = RiskLevel.Low,
            Changes = @"HKCU\...\DirectX\UserGpuPreferences: SwapEffectUpgradeEnable = 1 (demais parâmetros preservados)"
        },
        new HagsTweak
        {
            Id = "hags", Category = Games, Name = "Agendamento de GPU por hardware (HAGS)",
            Description = "Permite que a placa de vídeo gerencie sua própria fila de trabalho em GPUs e drivers compatíveis.",
            Benefit = "Pode reduzir latência e aliviar overhead de CPU em alguns jogos; o resultado varia conforme GPU/driver.",
            Risk = "Exige reinicialização do Windows. Em algumas GPUs ou fluxos de captura/streaming pode não trazer ganho ou causar instabilidade.",
            RiskLevel = RiskLevel.Medium,
            Changes = @"HKLM\...\GraphicsDrivers: HwSchMode = 2"
        },
        new RegistryTweak
        {
            Id = "controller-gamebar", Category = Games, Safe = true, Name = "Bloquear Game Bar pelo controle",
            Description = "Impede o botão central do controle de abrir a Xbox Game Bar acidentalmente.",
            Benefit = "Evita perda de foco na janela do jogo durante partidas.",
            RiskLevel = RiskLevel.Low,
            Changes = @"HKCU\Software\Microsoft\GameBar: UseNexusForGameBarEnabled = 0",
            Values = new[] { (@"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", 0) }
        },
        new RegistryTweak
        {
            Id = "game-dvr", Category = Games, Name = "Capturas em segundo plano e Game DVR",
            Description = "Desativa a gravação automática em segundo plano da Xbox Game Bar para a sua conta.",
            Benefit = "Evita uso constante de codificador de vídeo e disco em fundo.",
            Risk = "Você não poderá gravar clipes ou replays usando a Game Bar enquanto estiver desativado.",
            RiskLevel = RiskLevel.Low,
            Changes = "HKCU: GameDVR_Enabled = 0, AppCaptureEnabled = 0",
            Values = new[] { (@"System\GameConfigStore", "GameDVR_Enabled", 0), (CV + @"\GameDVR", "AppCaptureEnabled", 0) }
        },

        // D. RAM E PROCESSOS
        new RegistryTweak
        {
            Id = "background-apps", Category = Ram, Name = "Apps da Store em segundo plano",
            Description = "Solicita que aplicativos compatíveis da Microsoft Store não executem em segundo plano.",
            Benefit = "Reduz processos ociosos na memória (efeito mais notável no Windows 10).",
            Risk = "Apps da Store podem deixar de sincronizar ou notificar enquanto fechados.",
            RiskLevel = RiskLevel.Low,
            Changes = @"HKCU\...\BackgroundAccessApplications: GlobalUserDisabled = 1",
            Values = new[] { (CV + @"\BackgroundAccessApplications", "GlobalUserDisabled", 1) }
        },

        // F. AVANÇADO
        new AppraiserTweak
        {
            Id = "appraiser", Category = Advanced, Name = "Compatibility Appraiser",
            Description = "Desativa a tarefa agendada de diagnóstico de compatibilidade para atualizações do Windows.",
            Benefit = "Evita picos ocasionais de uso de disco e CPU em máquinas mais modestas.",
            Risk = "O Windows utiliza essa telemetria para avaliar compatibilidade antes de grandes atualizações.",
            RiskLevel = RiskLevel.Medium,
            Changes = "Tarefa agendada Microsoft Compatibility Appraiser: desativada"
        },
        new ServiceTweak
        {
            Id = "sysmain", Category = Advanced, Service = "SysMain", Name = "Serviço SysMain (Superfetch)",
            Description = "Desativa o serviço de pré-carregamento adaptativo de aplicativos na RAM.",
            Benefit = "Só recomendada quando há consumo anormal de disco/CPU causado diretamente pelo SysMain.",
            Risk = "Não recomendado por padrão: pode deixar a abertura inicial de programas mais lenta. Requer reiniciar.",
            RiskLevel = RiskLevel.Medium,
            Changes = "Tipo de inicialização do serviço SysMain: desativado"
        },
        new ServiceTweak
        {
            Id = "wsearch", Category = Advanced, Service = "WSearch", Name = "Indexação de Pesquisa do Windows",
            Description = "Desativa o serviço que indexa arquivos em segundo plano para buscas rápidas.",
            Benefit = "Reduz atividade em disco em computadores com HDD ou recursos limitados.",
            Risk = "A pesquisa do Menu Iniciar, Explorador e Outlook ficará mais lenta ou incompleta. Requer reiniciar.",
            RiskLevel = RiskLevel.Medium,
            Changes = "Tipo de inicialização do serviço WSearch: desativado"
        },

        // F. AVANÇADO -> SEGURANÇA DO WINDOWS (Seção 8 - Isoladas do Smart Scan e Gaming Mode)
        new DefenderTweak
        {
            Id = "defender-realtime", Category = Advanced, IsSecurityOption = true,
            Name = "Desativar temporariamente o Microsoft Defender",
            Description = "Desativa a proteção em tempo real do Microsoft Defender usando apenas o mecanismo suportado pelo Windows (Set-MpPreference).",
            Benefit = "Pode eliminar interferência pontual de varredura em tempo real em testes ou jogos específicos.",
            Risk = "ALTO RISCO: deixa o computador mais vulnerável a ameaças enquanto estiver desativada. Nunca contorna o Tamper Protection — se estiver ativo, o Windows bloqueará a alteração.",
            RiskLevel = RiskLevel.High,
            Changes = "Set-MpPreference -DisableRealtimeMonitoring $true"
        },
        new WindowsUpdatePauseTweak
        {
            Id = "windows-update-pause", Category = Advanced, IsSecurityOption = true,
            Name = "Pausar temporariamente o Windows Update",
            Description = "Define uma pausa temporária suportada pelo Windows Update (24 horas, 7, 14 ou 30 dias) sem remover componentes nem desativar serviços.",
            Benefit = "Evita downloads e reinicializações inesperadas durante sessões de jogo ou trabalho.",
            Risk = "O computador ficará sem correções de segurança durante a pausa. A retomada automática depende das políticas e do serviço do Windows Update e não pode ser garantida em todos os cenários.",
            RiskLevel = RiskLevel.Medium,
            Changes = @"HKLM\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings: PauseUpdatesExpiryTime"
        },
        new HvciTweak
        {
            Id = "hvci", Category = Advanced, IsSecurityOption = true,
            Name = "Desativar VBS / Integridade da Memória (HVCI)",
            Description = "Desativa a Integridade da Memória (HVCI) via chave documentada DeviceGuard. Não altera configurações de BIOS/UEFI automaticamente.",
            Benefit = "Em hardware mais antigo ou cenários específicos pode reduzir overhead de virtualização; o impacto varia conforme CPU, drivers e jogo.",
            Risk = "ALTO RISCO: reduz a proteção contra ataques ao kernel e drivers maliciosos. Exige reinicialização do Windows para ter efeito.",
            RiskLevel = RiskLevel.High,
            Changes = @"HKLM\...\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity: Enabled = 0"
        },
    };
}
