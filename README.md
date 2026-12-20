# SOLARIS

Central desktop de diagnóstico, monitoramento e manutenção do Windows. A versão **0.3.0** reúne informações do computador, ferramentas de análise e ajustes opcionais em uma interface WPF.

## Recursos

- **Dashboard e Meu Hardware** apresentam o inventário do computador e os dados identificados pelo Windows.
- **Monitoramento** exibe métricas e gráficos conforme a disponibilidade dos sensores. A leitura de temperatura, ventoinhas e outros sensores depende do hardware e das permissões disponíveis.
- **Smart Scan** reúne a análise inicial do computador e informações para orientar a manutenção.
- **Otimização** organiza ajustes do Windows com backup e reversão pelo motor existente. A aplicação de determinados ajustes solicita elevação.
- **Gaming Mode** reúne opções voltadas ao uso em jogos. O **Smart Profile** usa o inventário para apresentar recomendações compatíveis com os dados disponíveis.
- **Diagnóstico e ferramentas** oferecem consultas e utilitários integrados à interface.
- **Driver Center** apresenta o inventário de dispositivos. Atualizações e restauração de drivers permanecem em desenvolvimento.
- **Aparência** permite escolher uma cor predefinida ou personalizada, visualizar e aplicar o tema imediatamente. A preferência é salva localmente.

## Tecnologias

C#, .NET 10 e WPF para Windows. O projeto utiliza serviços de hardware e telemetria, incluindo consultas ao Windows e integração com LibreHardwareMonitor.

## Estrutura

| Diretório | Conteúdo |
| --- | --- |
| src/Solaris.App | Interface WPF e preferências |
| src/Solaris.Hardware | Inventário e telemetria |
| src/Solaris.Optimizations | Catálogo e motor de ajustes |
| src/Solaris.Elevated | Processo auxiliar para operações administrativas existentes |
| tests/Solaris.Tests | Testes automatizados |
| docs/original | Material legado preservado |

## Requisitos

Windows 10 ou 11 e SDK do .NET 10 para desenvolvimento. Algumas leituras exigem suporte do fabricante ou permissões adicionais. Valores indisponíveis dependem dos sensores expostos ao sistema.

## Compilação

Na raiz desta versão, execute:

~~~powershell
dotnet build src/Solaris.App/Solaris.App.csproj -m:1
dotnet build tests/Solaris.Tests/Solaris.Tests.csproj -m:1
~~~

Para iniciar a interface durante o desenvolvimento:

~~~powershell
dotnet run --project src/Solaris.App/Solaris.App.csproj
~~~

Os scripts existentes compilar.bat e testar.bat mantêm seus fluxos próprios. Para executar apenas os testes de tema:

~~~powershell
dotnet run --project tests/Solaris.Tests/Solaris.Tests.csproj -- --theme-only
~~~

## Permissões e dados locais

A interface pode ser aberta sem privilégios administrativos. Ajustes que exigem elevação solicitam autorização do Windows. Na árvore de desenvolvimento, os dados ficam em config/dados por computador e usuário. Na distribuição, ficam em %LOCALAPPDATA%\SOLARIS. Preserve os dados enquanto houver ajustes aplicados.

## Estado do projeto

O desenvolvimento continua na versão 0.3.0. Consulte PROGRESSO_PROJETO.md para resultados de compilação, testes e validação no Windows. Dados locais e artefatos de compilação são excluídos do controle de versão.

Desenvolvido por **sol**.

## Distribuição

Consulte [a documentação de distribuição](docs/distribution/README.md) para publicar a aplicação autocontida e compilar o instalador. O atualizador automático permanece em desenvolvimento.

## Estado da distribuição

A publicação autocontida win-x64 foi produzida anteriormente. O roteiro Inno Setup existe em installer/SOLARIS.iss, mas o instalador executável ainda não foi gerado. A comparação de versões e a migração de dados têm testes automatizados. O SOLARIS UPDATE consulta releases manualmente e ainda não instala versões.

Consulte [a documentação de distribuição](docs/distribution/README.md) para o estado das validações e as pendências.

## Documentação adicional

- [Arquitetura](docs/architecture/README.md)
- [Histórico de versões](CHANGELOG.md)
- [Distribuição e instalação](docs/distribution/README.md)
- [Preparação do repositório](docs/publication/README.md)

O SOLARIS UPDATE consulta versões manualmente em Configurações. Download e instalação de atualizações ainda não estão disponíveis. As publicações locais anteriores podem anteceder o código atual.
