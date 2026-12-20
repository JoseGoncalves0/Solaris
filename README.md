<div align="center">
  <img src="docs/branding/solaris-banner.svg" alt="SOLARIS Control Center" width="100%"/>

  <p>Central desktop de monitoramento, diagnóstico e manutenção para Windows.</p>
  <p>
    <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4"/>
    <img alt="WPF" src="https://img.shields.io/badge/interface-WPF-4274C5"/>
    <img alt="Windows x64" src="https://img.shields.io/badge/Windows-x64-0078D4"/>
    <img alt="Versão 0.3.0" src="https://img.shields.io/badge/versão-0.3.0-FF7A1A"/>
  </p>
</div>

---

[Sobre](#sobre-o-solaris) · [Recursos](#funcionalidades) · [Galeria](#capturas-de-tela) · [Instalação](#instalação) · [Desenvolvimento](#desenvolvimento) · [Estado](#estado-do-projeto)

## Sobre o SOLARIS

O SOLARIS reúne informações de hardware, telemetria e ferramentas de manutenção em uma interface WPF. Seu objetivo é facilitar a leitura do estado do computador e reunir medições e opções de manutenção em um só lugar.

## Funcionalidades

| Área | Recursos disponíveis |
| --- | --- |
| Visão geral | Resumo do computador, indicadores de CPU, RAM, armazenamento e estado geral |
| Hardware | Informações de CPU, GPU, placa-mãe, discos, dispositivos e bateria quando informada pelo Windows |
| Monitoramento | Gráficos de utilização e sensores disponíveis, incluindo temperaturas e memória de GPU quando fornecidas pelo hardware |
| Benchmarks | Comparativo do sistema, testes de memória e disco e histórico local |
| Manutenção | Smart Scan, perfis de ajustes, ferramentas e opções de otimização existentes |
| Driver Center | Consulta do inventário de dispositivos; atualização e restauração de drivers permanecem em desenvolvimento |
| Aparência | Temas claro e escuro, cor de destaque e opção de animações |
| Atualizações | Consulta manual de versões e notas; instalação automática ainda indisponível |

## Capturas de tela

### Dashboard

![Dashboard do SOLARIS](docs/screenshots/dashboard.png)

### Monitoramento

![Gráficos e indicadores de monitoramento](docs/screenshots/monitoring.png)

### Benchmark

![Cartões de benchmark e comparação de resultados](docs/screenshots/benchmark.png)

As imagens mostram a interface WPF renderizada com dados locais. O nome do computador e a saudação foram substituídos por rótulos genéricos. Consulte [a galeria](docs/screenshots/README.md) para adicionar outras telas.

## Tecnologias

- C# e .NET 10
- Windows Presentation Foundation
- LibreHardwareMonitorLib e System.Management
- APIs do Windows para informações e métricas do sistema

## Requisitos

- Windows 10 ou 11 de 64 bits compatível com .NET 10.
- Para desenvolvimento, SDK do .NET 10.
- Leituras avançadas dependem dos sensores e das permissões disponíveis no computador.

A compatibilidade de cada combinação de hardware e versão do Windows requer validação própria.

## Instalação

Quando receber um instalador validado, execute-o e siga o assistente. Abra o SOLARIS pelo menu Iniciar. Para desinstalar, utilize Aplicativos instalados nas Configurações do Windows e confira a opção referente aos dados locais.

A preparação dos artefatos e as verificações de distribuição estão descritas na [documentação de distribuição](docs/distribution/README.md). A disponibilidade de uma release publicada não é garantida por este repositório.

## Desenvolvimento

Obtenha o código e abra a solução no Visual Studio com suporte ao .NET 10 ou use o terminal.

```powershell
git clone https://github.com/JoseGoncalves0/Solaris.git
cd Solaris
dotnet build SOLARIS.sln -c Release -m:1
dotnet run --project src/Solaris.App/Solaris.App.csproj
```

Os testes focados podem ser executados assim

```powershell
dotnet run --project tests/Solaris.Tests/Solaris.Tests.csproj -- --theme-only
dotnet run --project tests/Solaris.Tests/Solaris.Tests.csproj -- --memory-disk-only
dotnet run --project tests/Solaris.Tests/Solaris.Tests.csproj -- --battery-only
```

Os scripts compilar.bat e testar.bat possuem fluxos próprios. Consulte o histórico e a documentação antes de executar testes que alterem o ambiente.

## Estrutura do projeto

| Diretório | Finalidade |
| --- | --- |
| `src/Solaris.App` | Aplicação WPF, páginas e preferências |
| `src/Solaris.Hardware` | Inventário e telemetria |
| `src/Solaris.Optimizations` | Serviços de manutenção e benchmarks |
| `src/Solaris.Elevated` | Auxiliar separado para operações que exigem elevação |
| `tests/Solaris.Tests` | Autotestes |
| `installer` e `scripts` | Preparação da distribuição |
| `docs` | Arquitetura, distribuição e documentação complementar |

## Estado do projeto

A versão em desenvolvimento é **0.3.0**. A consulta de versões está disponível. Download e instalação automática de atualizações permanecem em desenvolvimento. A disponibilidade de sensores varia por equipamento.

Consulte [PROGRESSO_PROJETO.md](PROGRESSO_PROJETO.md), o [histórico de versões](CHANGELOG.md) e a [arquitetura](docs/architecture/README.md).

## Contribuição

Para propor uma mudança, descreva o problema, mantenha alterações pequenas e inclua testes adequados. Preserve a separação entre interface e serviços. Compile em Release e registre limitações de validação.

## Licença

Não foi identificado um arquivo de licença do projeto nesta árvore. A definição dos termos de uso e contribuição permanece a cargo do titular.

## Avisos

Alguns ajustes solicitam autorização administrativa do Windows. Revise as opções antes de aplicá-las e preserve os dados necessários à reversão. Os benchmarks geram carga temporária; o teste de disco cria um arquivo temporário na pasta escolhida e inclui o cache do Windows. Sensores indisponíveis são indicados na interface.
