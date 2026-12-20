# Relatório de preparação para testes externos

## Situação

**Não pronto para envio.** Não foi gerado SOLARIS_0.3.0_x64_Setup.exe. Não existe hash SHA-256 de um instalador desta etapa.

## Estrutura e artefatos

A solução contém Solaris.App, Solaris.Hardware, Solaris.Optimizations, Solaris.Elevated e Solaris.Tests. A interface é WPF sobre .NET 10. O projeto de hardware referencia LibreHardwareMonitorLib 0.9.6 e System.Management 10.0.2.

O roteiro installer/SOLARIS.iss existe. O compilador ISCC não foi localizado no PATH ou nos caminhos padrão consultados para Inno Setup 6 e 7.

A publicação releases/staging/ff06f9cfda7c4eb192cbeffaa6d489cd/app contém Solaris.exe, Solaris.Elevated.exe e componentes do runtime. A DLL publicada é anterior ao código atual de ReleaseCatalog.cs. A publicação não foi tratada como versão final.

## Dados pessoais

AppPaths utiliza LocalAppData/SOLARIS fora da árvore de desenvolvimento. Na árvore de desenvolvimento, mantém config/dados por computador e usuário. A migração portátil copia arquivos sem substituir dados existentes e preserva a origem.

## Testes executados

- Migração portátil, comparação de versões, catálogo e tema passaram nos autotestes independentes.
- A presença dos executáveis e de componentes básicos foi verificada na publicação anterior.
- Não foram executados instalação, UAC, navegação interativa, atalhos ou desinstalação.
- Não foi gerado novo pacote autocontido nem instalador.

## Limitações

A distribuição integral inclui funcionalidades existentes que alteram proteções do Windows. Não foi possível gerar ou distribuir esse pacote nesta sessão. Nenhuma funcionalidade foi removida ou desativada.

A revisão especializada da distribuição e a validação em Windows limpo permanecem pendentes. Um instalador que escreva em Program Files pode solicitar autorização do Windows para a instalação. Isso não comprova o comportamento do aplicativo ou do auxiliar.

## Requisitos pretendidos

Windows x64 compatível com .NET 10 e espaço para o aplicativo e seu runtime. A publicação autocontida pretende dispensar o SDK e o runtime .NET instalados separadamente. A compatibilidade do SOLARIS em cada edição de Windows ainda precisa ser validada.

A referência de compatibilidade do .NET está em https://learn.microsoft.com/dotnet/core/install/windows.

## Instalação e desinstalação

Ainda não há instalador validado para fornecer aos usuários. Após uma distribuição aprovada e testada, a instalação e a remoção deverão ser verificadas no Windows, incluindo a escolha explícita sobre dados pessoais. Não há procedimento de instalação validado nesta etapa.
