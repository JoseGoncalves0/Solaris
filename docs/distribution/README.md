# Distribuição do SOLARIS

## Estrutura

- src/ mantém os projetos existentes. Solaris.App é a interface WPF, Solaris.Hardware reúne inventário e telemetria, Solaris.Optimizations contém o motor de ajustes e Solaris.Elevated é o auxiliar existente.
- tests/ contém os autotestes.
- installer/ contém o roteiro do Inno Setup.
- scripts/ contém o processo de publicação.
- releases/ recebe saídas locais geradas.
- docs/ contém documentação e backups locais.
- SOLARIS.sln reúne os projetos.

Nenhum projeto foi movido. O processo de publicação mantém o auxiliar ao lado do aplicativo, conforme a localização usada pela aplicação existente.

## Requisitos de desenvolvimento

Windows, SDK .NET 10 e acesso ao NuGet para obter dependências e componentes de runtime. Para compilar o instalador, instale o Inno Setup e localize ISCC.exe. Consulte as condições de uso da ferramenta na página oficial.

## Compilar e testar

```powershell
dotnet build SOLARIS.sln -m:1
dotnet run --project tests/Solaris.Tests -- --release-version-only
dotnet run --project tests/Solaris.Tests -- --theme-only
dotnet run --project tests/Solaris.Tests -- --profile-only
dotnet run --project tests/Solaris.Tests -- --telemetry-only
```

O teste padrão tem operações próprias de teste no Windows. Consulte testar.bat antes de executá-lo.

## Publicar para Windows x64

```powershell
./scripts/Publish-Solaris.ps1
```

O script cria uma pasta exclusiva em releases/staging e informa o caminho da aplicação publicada. A publicação autocontida inclui o runtime .NET para Windows x64. Os arquivos permanecem separados para facilitar a distribuição e manutenção.

Para compilar o instalador:

```powershell
./scripts/Publish-Solaris.ps1 -Installer -IsccPath "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
```

O instalador é gerado em releases/<versão>. O assistente oferece escolha de pasta e atalho opcional na área de trabalho. O Inno Setup registra a desinstalação no Windows. A instalação não apaga os dados pessoais. Na desinstalação é apresentada uma pergunta sobre a remoção dos dados locais do usuário atual.

## Dados locais

Na árvore de desenvolvimento, os dados continuam em config/dados/<computador>/<usuário>. Fora dela, o aplicativo utiliza %LOCALAPPDATA%\SOLARIS. Uma instalação portátil anterior com config/dados ao lado do executável é copiada para o destino local na primeira inicialização, sem substituir arquivos já presentes ou apagar a origem. Confira os dados migrados antes de remover uma instalação anterior.

## Versões e atualização

Use versões semânticas como 0.3.0 e 0.4.0. A classe ReleaseVersion compara versões e prévias numericamente. A consulta manual de releases está disponível em Configurações. Ela exibe a versão e as notas publicadas quando há uma versão mais recente. Download e instalação de atualizações permanecem indisponíveis.

Para uma distribuição manual, prepare a publicação, compile o instalador e valide instalação, inicialização, atualização e desinstalação em uma máquina Windows de teste. Publique somente após aprovação humana. A release deve identificar a versão, notas, compatibilidade e instalador. A assinatura de código depende de certificado e processo próprios, ainda não configurados.

## Validação de distribuição

Teste em Windows sem SDK, com uma instalação anterior e dados de teste preservados. Confira atalhos, inicialização, localização dos dados, desinstalação com ambas as escolhas de dados e comportamento quando o usuário cancela a instalação. Registre os resultados antes de distribuir.

## Estado da continuação

O compilador Inno Setup não foi localizado nos caminhos consultados. O executável de instalação permanece pendente. Os testes automatizados de comparação de versões e cópia de dados portáteis passaram. A validação interativa da instalação, dos atalhos e da desinstalação permanece pendente.

O remote origin aponta para o repositório SOLARIS existente. Nenhuma release foi publicada. O atualizador automático permanece sem implementação.

### Consulta de versões

Em Configurações, selecione Verificar versões para consultar a release mais recente do repositório oficial. A consulta exibe as notas quando identifica uma versão superior. O resultado é registrado em logs/release-check.log na pasta de dados do SOLARIS. A consulta não instala atualizações.

## Verificação dos artefatos existentes

A publicação em releases/staging/ff06f9cfda7c4eb192cbeffaa6d489cd/app contém os executáveis, arquivos de configuração de runtime e componentes WPF consultados. Os cabeçalhos dos dois executáveis indicam AMD64. O código de ReleaseCatalog.cs é mais recente que a DLL publicada. Essa publicação não representa o código atual.

O arquivo installer/SOLARIS.iss existe. Nenhum executável de instalação foi encontrado em releases. A instalação, a criação de atalhos, o UAC e a desinstalação ainda exigem validação em Windows de teste.

## Consulta de versões e lançamento

A consulta manual usa o repositório oficial. Metadados inválidos e falhas de conexão são apresentados na interface. Os registros ficam na pasta local de dados em logs/release-check.log.

A preparação de uma release exige revisão independente da distribuição, geração de artefatos atuais e validação em Windows limpo. A publicação no GitHub depende de autorização explícita. Não há atualização automática de arquivos instalados.
