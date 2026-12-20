# SOLARIS: progresso do projeto
Versão 0.3.0, atualizado em 17/12/2026 (Redesign Visual + Sistema Completo de Otimizações). Leia este arquivo primeiro ao retomar.

## Estado
**Compilação e publicação confirmadas em Windows (.NET 10.0.405) com 0 avisos e 0 erros.**
Autoteste `--readonly` (39 verificações cobrindo lista fechada do `Solaris.Elevated`, isolamento de segurança, limpeza em pasta temporária, `SmartScanService`, `GpuAndNvidiaService`, `ProcessManagerService`, `NetworkDiagnosticsService` e `WindowsServicesHelper`) executado e **aprovado**.
*Nota:* Os testes que gravam em `HKCU\Software\SolarisAutoteste` (`testar.bat` completo), operações elevadas com UAC (`Solaris.Elevated`) e o uso interativo da interface devem ser validados no desktop pelo usuário.

## Funcionalidades implementadas
1. **Motor de Otimização, Backup, Validação e Reversão (`Solaris.Optimizations`)**
   - Fluxo completo: Verificar → Salvar backup em disco (`config\dados\<PC>\<usuário>\historico\`) → Aplicar → Revalidar no sistema → Reverter específico por ajuste.
   - Estados visuais explícitos: `Não verificado`, `Recomendado`, `Disponível`, `Já otimizado`, `Aplicado (reversível)`, `Requer reinicialização`, `Precisa de atenção`, `Falhou / Erro`, `Não disponível`.
   - Classificação de risco (`Low`, `Medium`, `High`) e registro categorizado no histórico.

2. **Categorias de Otimização e Diagnóstico**
   - **Windows**: Efeitos de transparência, Animações da barra de tarefas, Animações ao minimizar/maximizar janelas (`REG_SZ` `MinAnimate`), Plano de energia Alto desempenho, Verificação/ativação de TRIM em SSDs (`fsutil`), Sugestões promocionais, Avisos no Explorador, Pesquisa compacta, Limpeza inteligente (Temp do usuário, Shader Cache DirectX, `Windows\Temp` sem subpastas), Otimização de unidades (`defrag.exe /O`), Aplicativos de inicialização (listagem HKCU/HKLM + alternância segura em `StartupApproved\Run`) e Inspeção de serviços em execução por uso de memória.
   - **Gaming**: Modo de Jogo, Otimizações para jogos em janela (Win 11), HAGS (`HwSchMode = 2`, com flag `RequiresReboot`), Bloqueio da Game Bar pelo controle, Game DVR, Preferência de GPU por aplicativo (`UserGpuPreferences`) e Diagnóstico do ambiente de jogos.
   - **NVIDIA**: Detecção de GPU NVIDIA e conversão da versão WDDM para driver NVIDIA, leitura via `nvidia-smi.exe` quando disponível (temperatura, carga, VRAM, clock, P-State, energia), atalho para Painel de Controle NVIDIA e página oficial de drivers, além de orientação técnica documentada sem alterar chaves não documentadas.
   - **RAM e processos**: Apps em segundo plano (`GlobalUserDisabled`), listagem real de processos ordenados por Working Set (MB) com proteção de processos críticos do sistema e encerramento individual mediante confirmação.
   - **Rede**: Listagem de adaptadores ativos e servidores DNS atuais, teste real de latência (mín/média/máx), jitter, perda de pacotes e resolução DNS, recomendações baseadas nas medições, limpeza de cache DNS (`ipconfig /flushdns`) e renovação de IP (`ipconfig /release` + `/renew` com confirmação).
   - **Avançado + Segurança do Windows (isolada)**: Compatibility Appraiser, SysMain (com aviso de não recomendação padrão) e WSearch; subseção isolada **Segurança do Windows** (nunca incluída em Smart Scan, Gaming Mode ou Otimizar meu PC) com:
     - **A. Microsoft Defender**: leitura via `Get-MpComputerStatus`, respeito rigoroso a `IsTamperProtected` (nunca contorna Tamper Protection), desativação/reativação via `Set-MpPreference`.
     - **B. Windows Update Pause**: pausa temporária de **24h, 7, 14 ou 30 dias** via `HKLM\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings`, verificação de política corporativa (`SetDisableUXWUAccess`), retomada antecipada e aviso sobre retomada automática.
     - **C. VBS / Integridade da Memória (HVCI)**: leitura de registro + estado em execução (`Win32_DeviceGuard`), alteração suportada em `HypervisorEnforcedCodeIntegrity\Enabled` e sinalização de reinicialização obrigatória (`RequiresReboot`).

3. **Ponto de Restauração Automático na Abertura** (`RestorePointService`)
   - Modal no estilo do SOLARIS perguntando uma única vez por inicialização: *"Criar ponto de restauração"* ou *"Agora não"*.
   - Verifica se a Proteção do Sistema está habilitada (sem forçar ativação), aciona `Solaris.Elevated` para criar `SOLARIS - Antes das otimizações - DATA E HORA`, valida a criação, explica falhas (proteção desativada / limite de 24h / UAC cancelado) e registra no histórico.

4. **Smart Scan** (`SmartScanService`)
   - Análise somente-leitura de ajustes, plano de energia, temporários, inicialização e apps em segundo plano; classifica em `Recomendado`, `Opcional`, `Atenção`, `Avançado` e `Já otimizado`, permitindo aplicar apenas o que o usuário selecionar.

5. **Gaming Mode** (`GamingModeService`)
   - Três perfis (**Equilibrado**, **Gaming**, **Máximo desempenho**) com prévia, seleção individual, backup por item, sessão persistida e botão *"Restaurar configurações anteriores"*.

6. **Benchmark e Comparação Antes/Depois** (`BenchmarkView` + `BenchmarkService`)
   - Coleta medições reais de uso de CPU, teste de processamento CPU (`ms`), RAM usada e banda de transferência (`MB/s`), telemetria NVIDIA quando presente, duração de boot (quando o log `Diagnostics-Performance` estiver acessível), ping e jitter reais, salvando snapshots para comparação com deltas reais (sem estimar FPS fictício).

7. **Segurança da Arquitetura (`Solaris.Elevated`)**
   - Lista fechada (`Policy.cs`) ampliada e validada para `restore-point`, `ssd-trim`, `optimize-drive` (somente letra de unidade fixa), `defender`, `wupause` (`clear|1|7|14|30`) e `hvci` (`enable|disable`).

## Arquivos criados e modificados
- **Backups:** `docs/backups/v0.3.0-pre-redesign.zip`, `docs/backups/v0.3.0-pre-optimizations.zip`
- **Novos em `Solaris.Optimizations`:** `RestorePointService.cs`, `WindowsServicesHelper.cs`, `GpuAndNvidiaService.cs`, `ProcessManagerService.cs`, `NetworkDiagnosticsService.cs`, `SmartScanService.cs`, `GamingModeService.cs`, `BenchmarkService.cs`
- **Modificados em `Solaris.Optimizations`:** `Solaris.Optimizations.csproj`, `Tweak.cs`, `Engine.cs`, `RegistryTweak.cs`, `AdminTweaks.cs`, `Catalog.cs`
- **Modificados em `Solaris.Elevated`:** `Policy.cs`, `Program.cs`
- **Novos em `Solaris.App`:** `Controls/AnimatedBar.cs`, `Views/BenchmarkView.xaml(.cs)`, `Views/OptimizationView.Modules.cs`
- **Modificados em `Solaris.App`:** `App.xaml`, `MainWindow.xaml(.cs)`, `Controls/Fx.cs`, `Controls/LineChart.cs`, `Controls/RingGauge.cs`, `Views/DashboardView.xaml(.cs)`, `Views/MonitoringView.xaml(.cs)`, `Views/HardwareView.xaml(.cs)`, `Views/OptimizationView.xaml(.cs)`, `Views/ToolsView.xaml(.cs)`, `Views/SettingsView.xaml(.cs)`
- **Modificados em `tests/Solaris.Tests`:** `Program.cs` (ampliação de testes de política, isolamento de segurança e modo `--readonly`)
- **Sem alterações:** `Solaris_v0.2.0/`, `src/Solaris.Hardware/`, `docs/original/`

## Testes realizados
- `dotnet publish` (`Solaris.App` e `Solaris.Elevated` → `builds\Solaris\`) e `dotnet build` (`Solaris.Tests`): **0 avisos, 0 erros**.
- `Solaris.Tests.dll --readonly`: **39 de 39 verificações aprovadas** (Policy, isolamento das 3 opções de segurança, Limpeza em pasta temporária, SmartScan, NVIDIA RTX 3050 detectada, Processos, Rede e Inicialização).

## Limitações técnicas e pendências
- O ambiente restrito de execução impede gravação em `HKCU`, disparo interativo de UAC e exibição gráfica da janela; por isso, os testes de registro de `testar.bat`, a criação real de Ponto de Restauração e os fluxos visuais de UAC dependem de execução no desktop do usuário.
- Sensores de temperatura da CPU / uso genérico de GPU sem NVIDIA (`LibreHardwareMonitor`), monitor de FPS em jogos, leitura de módulos/timings de RAM e instalador seguem pendentes para etapas futuras.
- `Solaris.Elevated` permanece na pasta de saída do projeto em desenvolvimento; para distribuição final, instalar em diretório protegido (`Program Files`).

## Próximos passos
1. Executar `testar.bat` no desktop para validar todos os testes incluindo escrita/reversão em `HKCU`.
2. Abrir `builds\Solaris\Solaris.exe` (ou `compilar.bat`) e testar Ponto de Restauração, Smart Scan, Gaming Mode, Diagnóstico de Rede e Benchmark Antes/Depois.
3. Próxima etapa técnica: integração do `LibreHardwareMonitor` para sensores térmicos completos.

## Continuidade em 19/12/2026 — inventário e relatório

### Analisado
- A pasta mais recente encontrada foi `Solaris_v0.3.0`. A versão 0.2.0 permaneceu intacta.
- Foram examinados a estrutura, o README, este histórico, a leitura de hardware e a tela de inventário. A auditoria funcional completa permanece pendente.
- A exportação anterior omitia leituras dinâmicas e títulos de algumas seções.

### Implementado
- Leitura opcional da memória física instalada pela API `GetPhysicallyInstalledSystemMemory`, separada da memória utilizável pelo Windows. A tela mostra indisponibilidade quando a API não fornece um valor.
- Relatório de hardware com títulos de todas as seções e leituras atuais de RAM e tempo desde a inicialização. Cópia e exportação usam a mesma composição.
- Arquivos modificados neste ciclo: `src/Solaris.Hardware/SystemInfo.cs`, `src/Solaris.App/Views/HardwareView.xaml.cs` e `PROGRESSO_PROJETO.md`.
- Backup dos arquivos originais em `docs/backups/v0.3.0-pre-hardware-report-20261219-190428.zip`.

### Compilado e testado
- `dotnet build src/Solaris.App/Solaris.App.csproj -m:1` concluiu com 0 avisos e 0 erros. A compilação paralela falhou sem diagnóstico conclusivo neste ambiente.
- A biblioteca de hardware compilou separadamente. A leitura direta da biblioteca retornou CPU e Windows; a memória instalada ficou indisponível neste ambiente.

### Validação no Windows e pendências
- A leitura de memória instalada precisa ser conferida em uma máquina que forneça os dados SMBIOS. A documentação da [Microsoft](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/nf-sysinfoapi-getphysicallyinstalledsystemmemory) explica essa dependência.
- A cópia, a exportação e a apresentação visual ainda precisam de validação interativa.
- Próximas tarefas de inventário incluem informações de módulos de RAM, sensores disponíveis e cobertura de testes do relatório.

## Continuidade em 19/12/2026 — consulta de dispositivos

### Analisado
- A versão 0.3.0 já contém modelos de dispositivos e um serviço de consulta Plug and Play em `Solaris.Optimizations`. A interface existente não fazia uso desse serviço.
- A cobertura integral das classes de dispositivos ainda precisa ser validada. O resultado da consulta existente não comprova cobertura completa.

### Implementado
- Adicionada uma seção de dispositivos em **Meu Hardware**, com consulta sob demanda, filtro e seleção de detalhes.
- A lista apresenta nome, fabricante, versão e estado. Os detalhes incluem data, provedor, INF, identificadores de hardware e código do problema, quando fornecidos pelo serviço.
- A consulta ocorre fora da thread da interface e apresenta mensagens de erro ou ausência de resultados.
- Arquivos novos: `src/Solaris.App/Views/DeviceInventoryView.xaml` e `DeviceInventoryView.xaml.cs`.
- Arquivos modificados: `src/Solaris.App/Views/HardwareView.xaml` e este documento.
- O backup `docs/backups/v0.3.0-pre-device-inventory-ui-20261219-191631.zip` contém a documentação anterior.

### Compilado e testado
- `dotnet build src/Solaris.App/Solaris.App.csproj -m:1` concluiu com 0 erros e 0 avisos.
- A chamada direta ao serviço de consulta retornou 124 dispositivos neste ambiente.

### Validação interativa e pendências
- A interface, o filtro e a apresentação de detalhes ainda precisam de validação visual no desktop.
- A implementação deste ciclo cobre apenas a apresentação do inventário existente. Exportação de pacotes, manifesto de integridade, comparação com Windows Update, instalação e restauração permanecem pendentes.

## Continuidade em 19/12/2026 — interface do Driver Center

### Implementado
- Entrada **Driver Center** na navegação principal, com cinco telas e transições que respeitam a configuração de animações do SOLARIS.
- Visão geral com contagens do inventário, arquivos INF distintos informados e dispositivos classificados como sem driver ou com problema.
- Inventário reutiliza a consulta existente e inclui categoria, pesquisa, filtros por categoria e estado, detalhes e indicação de carregamento.
- Atualizações e Backups apresentam estados de desenvolvimento explícitos. Nenhuma consulta de atualização ou histórico de backup é simulada.
- Post-Format Setup oferece uma lista de revisão manual com progresso da sessão. Não executa operações no sistema.
- Novos arquivos: `src/Solaris.App/Views/DriverCenterView.xaml` e `DriverCenterView.xaml.cs`.
- Arquivos modificados: `MainWindow.xaml`, `MainWindow.xaml.cs`, `Views/DeviceInventoryView.xaml`, `Views/DeviceInventoryView.xaml.cs` e este documento.
- Backup anterior às alterações em `docs/backups/v0.3.0-pre-driver-center-ui-20261219-192420.zip`.

### Compilado
- `dotnet build src/Solaris.App/Solaris.App.csproj -m:1` concluiu com 0 erros e 0 avisos.

### Testado
- A compilação verificou o XAML e o código associado. A consulta de 124 dispositivos foi registrada no ciclo anterior.
- A tentativa de abrir a compilação para validação visual não disponibilizou uma janela ao recurso de automação. A navegação e os filtros ainda precisam de teste interativo.

### Validado no Windows real
- A leitura anterior do inventário foi executada neste ambiente Windows. A nova interface ainda não foi validada visualmente no desktop.
- Operações de instalação, exportação, restauração e integridade de pacotes ficaram fora deste ciclo.

## Continuidade em 19/12/2026 — monitoramento de hardware

### Implementado
- Integrado `LibreHardwareMonitorLib` 0.9.6 em `Solaris.Hardware`. A coleta ocorre em segundo plano, com intervalo aproximado de 2 segundos e encerramento ao fechar o aplicativo.
- A tela **Monitoramento** mantém CPU e RAM pelas APIs do Windows. A telemetria adicional apresenta temperaturas, clocks, potência, ventoinhas, uso de GPU e memória gráfica quando os sensores fornecem esses dados.
- A consulta NVIDIA existente é reutilizada como alternativa quando não há leitura de temperatura ou uso de GPU pela biblioteca.
- Volumes fixos mostram capacidade, espaço disponível e ocupação pelas APIs do Windows. Sensores físicos de discos são apresentados quando disponíveis.
- Gráficos de temperatura e uso da GPU, histórico em memória de até 150 amostras, tabela de sensores e limites visuais de temperatura configuráveis por sessão. Valores ausentes são identificados como indisponíveis.
- Novos arquivos: `src/Solaris.Hardware/HardwareTelemetry.cs`, `src/Solaris.App/Services/NvidiaTelemetryAdapter.cs`, `src/Solaris.App/Views/HardwareSensorsView.xaml(.cs)` e `tests/Solaris.Tests/TelemetryTests.cs`.
- Modificados: projeto `Solaris.Hardware`, `MainWindow.xaml.cs`, `Controls/LineChart.cs`, `Views/MonitoringView.xaml(.cs)`, `tests/Solaris.Tests/Program.cs` e este documento.
- Backup anterior em `docs/backups/v0.3.0-pre-monitoring-20261219-220229.zip`.

### Compilado
- Aplicativo WPF e testes compilados com 0 erros. Houve avisos NU1900 por indisponibilidade da consulta ao NuGet no ambiente restrito.

### Testado
- `Solaris.Tests.dll --telemetry-only`: 7 verificações aprovadas para seleção de sensores e cálculo de memória gráfica.
- `Solaris.Tests.dll --telemetry-live`: coleta retornou uma amostra. Foram observadas 59 leituras, incluindo CPU, GPU e volumes.

### Validado no Windows real
- A coleta direta neste ambiente retornou sensores de temperatura, clocks, carga, potência e ventoinha da GPU. A CPU retornou carga e potência, sem temperatura ou clock. Os volumes retornaram ocupação e capacidade.
- Temperaturas de CPU e discos e ventoinhas da placa-mãe seguem dependentes de sensores expostos pelo equipamento. A interface visual e alertas em uso prolongado ainda precisam de validação interativa.
- A documentação do [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor#developer-information) informa que alguns sensores exigem privilégios adicionais. O SOLARIS não solicita elevação nem altera permissões para obtê-los.

## Continuidade em 19/12/2026 — Smart Profile

### Implementado
- **Otimização → Smart Profile** apresenta inventário, perfil de uso, recomendações e filtros NVIDIA, AMD e Intel.
- O inventário local consulta WMI para CPU, GPU, módulos de RAM e Windows. O fabricante gráfico é identificado pelo ID PCI. A assinatura CPUID identifica gerações de CPU quando há correspondência conhecida.
- As séries gráficas reconhecidas usam o nome comercial junto ao fabricante PCI. Modelos desconhecidos permanecem sem série identificada. A VRAM usa a telemetria existente quando a GPU pode ser associada sem ambiguidade.
- O catálogo existente fornece os ajustes, riscos, requisitos de reinicialização e estados. A seleção passa pelo motor existente de backup, aplicação, verificação e reversão após confirmação e nova análise.
- Modo de Jogo pode ser recomendado para uso em jogos com inventário suficiente. Transparência é opcional. Jogos em janela permanecem informativos até verificar a compatibilidade do jogo.
- A análise ocorre em segundo plano. A ausência de dados impede recomendações que dependem deles.

### Arquivos criados
- `src/Solaris.Hardware/HardwareProfile.cs`
- `src/Solaris.Optimizations/SmartProfileRules.cs`
- `src/Solaris.App/Views/OptimizationView.SmartProfile.cs`
- `tests/Solaris.Tests/SmartProfileTests.cs`

### Arquivos modificados
- `src/Solaris.Hardware/Solaris.Hardware.csproj` adiciona referência explícita a System.Management 10.0.2.
- `src/Solaris.App/Views/OptimizationView.xaml.cs`, `src/Solaris.App/MainWindow.xaml.cs` e `tests/Solaris.Tests/Program.cs`.
- `PROGRESSO_PROJETO.md`.
- Backup dos arquivos anteriores em `docs/backups/v0.3.0-pre-smart-profile-20261219-221624.zip`.

### Compilado
- Aplicativo WPF e projeto de testes compilados com 0 erros e 0 avisos na compilação final.

### Testado
- `Solaris.Tests.dll --profile-only`: 23 verificações aprovadas, incluindo IDs PCI, assinaturas CPU, séries, hardware híbrido, dados ausentes e limites de compatibilidade.
- `Solaris.Tests.dll --profile-live`: consulta WMI local executada fora do ambiente restrito. Identificou Intel Core i5-12400F (Alder Lake), NVIDIA GeForce RTX 3050, dois módulos de RAM e build 26300.
- A associação de VRAM foi testada com dados de teste. A associação na interface requer conferência interativa.

### Validação no Windows real e limites
- A consulta WMI foi validada no computador de teste. Fabricantes e combinações híbridas foram cobertos por testes automatizados com dados sintéticos.
- A interface, o fluxo de confirmação, a aplicação e a reversão ainda precisam de validação interativa. Nenhum ajuste foi aplicado durante os testes.
- O mapeamento de gerações é parcial. Chipset depende de nomes de dispositivos informados pelo Windows. Ajustes específicos de fabricantes não verificados permanecem informativos.
- Referências de identificação de CPU incluem o [manual Intel](https://cdrdv2-public.intel.com/835765/335592-sdm-vol-4.pdf) e a [documentação AMD](https://docs.amd.com/api/khub/documents/iZ5eCtQ5v6PyPN7wEd8HQg/content).

## Personalização visual — 19/12/2026

### Implementado

- Aparência com sete predefinições, entrada HEX, controles RGB, prévia, aplicação imediata e restauração do laranja original.
- Recursos globais dinâmicos e controles de gráficos, barras e indicadores acompanham o tema. As cores de estado continuam independentes da preferência.
- A preferência HEX é carregada antes da janela principal e salva junto às configurações locais. Valores inválidos retornam ao padrão.
- Discord apresenta ícone vetorial e solpqp. O clique copia o nome e mostra confirmação. Os links sociais anteriores foram removidos.
- Crédito atualizado para Desenvolvido por sol.
- README em português e exclusões adicionais no .gitignore. Backup local anterior às alterações em docs/backups/v0.3.0-pre-theme-20261219-222458.zip.

### Arquivos criados

- src/Solaris.App/Services/AccentPreferences.cs
- src/Solaris.App/Services/ThemeService.cs
- tests/Solaris.Tests/ThemeTests.cs

### Arquivos modificados

- src/Solaris.App/App.xaml e App.xaml.cs
- src/Solaris.App/MainWindow.xaml
- src/Solaris.App/Controls/AnimatedBar.cs, LineChart.cs e RingGauge.cs
- src/Solaris.App/Services/AppSettings.cs
- src/Solaris.App/Views/BenchmarkView.xaml, DashboardView.xaml, DriverCenterView.xaml, HardwareSensorsView.xaml, MonitoringView.xaml, SettingsView.xaml e ToolsView.xaml
- src/Solaris.App/Views/DashboardView.xaml.cs, HardwareView.xaml.cs, MonitoringView.xaml.cs, OptimizationView.Modules.cs, OptimizationView.xaml.cs e SettingsView.xaml.cs
- tests/Solaris.Tests/Program.cs e Solaris.Tests.csproj
- README.md, .gitignore e PROGRESSO_PROJETO.md

### Compilado

- Aplicativo WPF e projetos referenciados compilados com sucesso, sem avisos.
- Projeto de testes compilado com sucesso. Houve aviso NU1900 porque o serviço NuGet não estava acessível para consulta de metadados.

### Testado

- --theme-only aprovou 8 verificações de HEX, gravação e leitura em arquivo temporário, padrão e atualização dinâmica de gráfico, barra, indicador e recurso WPF.
- --profile-only e --telemetry-only aprovaram todas as verificações executadas.

### Validação no Windows real

- Os testes WPF executaram com Dispatcher em Windows. A persistência foi verificada por gravação e leitura do arquivo de preferência de teste.
- A inspeção visual de todas as telas, a reabertura interativa do aplicativo e a cópia para a área de transferência ainda requerem validação manual.

### GitHub

- A pasta da versão não contém repositório Git local detectável. Não há remote local.
- A integração GitHub identificou a conta JoseGoncalves0 e não retornou um repositório SOLARIS nas consultas realizadas.
- Nenhum repositório foi criado e nenhum arquivo foi publicado. A integração disponível não ofereceu criação de repositório. A verificação de dados privados solicitada antes da publicação não foi executada. A publicação permanece pendente de revisão independente e autorização para a visibilidade.

## Distribuição Windows — 20/12/2026

### Implementado

- SOLARIS.sln reúne os cinco projetos sem mover fontes.
- scripts/Publish-Solaris.ps1 publica os dois executáveis em modo autocontido win-x64 e aceita compilação opcional pelo Inno Setup.
- installer/SOLARIS.iss define instalação, atalhos e desinstalação com escolha sobre dados locais.
- AppPaths mantém os dados de desenvolvimento e utiliza LocalAppData na distribuição. A cópia de dados portáteis preserva os arquivos existentes e a origem.
- ReleaseVersion compara versões semânticas para uso futuro.
- docs/distribution/README.md documenta publicação, dados e validação.

### Arquivos novos e modificados

- Novos: SOLARIS.sln, installer/SOLARIS.iss, scripts/Publish-Solaris.ps1, docs/distribution/README.md, releases/README.md, src/Solaris.App/Services/ReleaseVersion.cs e tests/Solaris.Tests/ReleaseVersionTests.cs.
- Modificados: AppPaths.cs, App.xaml.cs, Program.cs dos testes, .gitignore, README.md e PROGRESSO_PROJETO.md.
- Backup estrutural em docs/backups/pre-distribution-structured-20261219-224509.zip.

### Compilado e testado

- SOLARIS.sln compilou com 0 erros e aviso NU1900 do ambiente de restauração.
- Publicação autocontida win-x64 concluída. Saída em releases/staging/ff06f9cfda7c4eb192cbeffaa6d489cd/app.
- Testes de comparação de versão, tema, perfil e telemetria aprovados.
- Inno Setup não foi encontrado nos caminhos consultados. O instalador executável não foi gerado.

### Pendente de validação

- Instalação, atalhos, desinstalação, atualização e migração em Windows de teste ainda não foram executados.
- Atualizador automático e publicação de releases não foram implementados. Não há assinatura de código configurada.

### Complementos

- .github/workflows/distribution.yml prepara uma execução manual de compilação, testes e instalador como artefato do GitHub Actions. Não publica releases automaticamente. O fluxo remoto ainda não foi executado.
- tests/Solaris.Tests/PortableDataTests.cs cobre cópia de dados, preservação e repetição da migração.

- A compilação final passou com 0 erros e 1 aviso NU1900. Os cinco grupos de testes indicados passaram. O roteiro Inno e o fluxo remoto permanecem sem compilação ou execução neste ambiente.

## Continuação da distribuição

- O compilador Inno Setup não foi localizado no PATH nem nos caminhos padrão consultados.
- Nenhum novo instalador foi gerado nesta etapa. Instalação, atalhos, inicialização e desinstalação não foram testados.
- Os testes independentes de comparação de versões e cópia de dados portáteis foram executados e aprovados.
- O atualizador automático permanece não implementado.
- O remote origin está configurado para o repositório existente. Nenhuma release foi publicada nesta etapa.

## Continuação da distribuição — consulta de versões

### Implementado

- ReleaseCatalog consulta manualmente a release mais recente do repositório oficial no GitHub e compara com a versão do aplicativo.
- Configurações apresenta o resultado, as notas de uma versão mais recente e a opção de adiar. A consulta registra resultados em logs/release-check.log.
- A instalação automática, o download e a verificação de pacotes permanecem indisponíveis.

### Arquivos

- Criados: src/Solaris.App/Services/ReleaseCatalog.cs e tests/Solaris.Tests/ReleaseCatalogTests.cs.
- Modificados: src/Solaris.App/Views/SettingsView.xaml, SettingsView.xaml.cs, tests/Solaris.Tests/Program.cs, README.md, docs/distribution/README.md e este documento.

### Compilado e testado

- Aplicativo WPF compilado com referências existentes, 0 erros e 0 avisos.
- Testes compilados com 0 erros e aviso NU1900 sobre acesso ao NuGet.
- Passaram 5 verificações da consulta e comparação, 5 da comparação semântica e 4 da migração.
- A consulta pública ao GitHub respondeu sem releases publicadas. A apresentação de notas de uma release real permanece sem validação.

### Limites

- O compilador Inno Setup não foi localizado. Nenhum instalador foi gerado.
- Não foram executados testes de instalação, UAC, atalhos ou desinstalação.
- A distribuição de componentes que alteram proteções do Windows e a implementação da instalação de atualizações não foram realizadas nesta sessão.

## Revisão de preparação da distribuição

- Acrescentados testes de respostas válidas e inválidas do catálogo, ausência de releases, falha HTTP e conexão indisponível.
- A interface diferencia metadados inválidos de falhas de consulta.
- A publicação existente contém os executáveis x64 e arquivos básicos consultados. A DLL publicada é anterior ao código atual.
- Foram adicionados CHANGELOG.md e docs/architecture/README.md.
- Nenhum arquivo foi removido. Não houve push, criação de tags ou publicação de release.

### Verificações desta etapa

- O aplicativo WPF e o projeto de testes compilaram com referências existentes. O aplicativo teve 0 erros e 0 avisos. Os testes tiveram 0 erros e 1 aviso NU1900 por acesso ao NuGet.
- Catálogo, versões, migração, tema, Smart Profile e telemetria passaram nos modos independentes.
- A consulta pública ao GitHub respondeu sem releases.
- A publicação antiga contém os componentes básicos consultados e os executáveis indicam AMD64. Seu código publicado antecede o catálogo atual.
- A solução completa, a instalação e o workflow remoto não foram executados nesta etapa.
- Apenas .gitattributes está rastreado. O commit local e a branch remota consultada permanecem em 2af9ca20e9d1b58684e87bd92c356948e398115e.
- A auditoria de credenciais e a revisão especializada das operações de segurança permanecem pendentes.

## Redesign visual e documentação

- Janela principal, estilos compartilhados, grades adaptáveis, dashboard e cartões de benchmark receberam atualização visual.
- Temas claro e escuro são selecionáveis em Configurações e salvos localmente. A cor de destaque permanece configurável.
- O dashboard apresenta sensores disponíveis e a última medição salva.
- README reorganizado com banner próprio e espaço para capturas reais em docs/screenshots.
- Compilação Release e testes focados de tema, memória/disco, bateria e processos de benchmark foram executados. A consulta NuGet gerou avisos de conectividade.
- A navegação visual da compilação atual e as escalas de DPI ainda precisam de validação interativa. A tentativa de abertura visual não expôs uma janela da compilação de desenvolvimento.
- O teste --visual-resources-only carregou e organizou Dashboard, Monitoramento, Meu Hardware, Driver Center, Benchmark, Ferramentas e Configurações nos dois temas. A página de Otimização foi compilada, sem inicializar seus serviços no teste visual.
- A validação interativa da navegação, das animações e de DPI permanece pendente.
