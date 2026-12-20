# Galeria de capturas

Esta pasta contém renderizações da interface WPF com medições locais. A captura usa os componentes reais do aplicativo sem abrir a janela interativamente. O nome do computador e a saudação foram substituídos por rótulos genéricos.

| Captura sugerida | Conteúdo |
| --- | --- |
| dashboard.png | Visão geral e indicadores, disponível |
| monitoring.png | Gráficos e sensores, disponível |
| benchmark.png | Medições e histórico, disponível |
| hardware.png | Inventário e informações do computador, pendente |

Para atualizar as três imagens após compilar o projeto em Release, execute a partir da raiz desta versão.

```powershell
dotnet run --project tests/Solaris.Tests/Solaris.Tests.csproj -c Release -- --capture-visuals docs/screenshots
```

O processo coleta amostras reais durante cerca de 12 segundos. Antes de publicar, confira se as imagens expõem nomes de usuário, nomes de computador ou caminhos pessoais.
