# Integração de referência — ResetExplode

O SOLARIS permanece a aplicação principal. A referência usa .NET 8/WPF e o SOLARIS usa .NET 10/WPF com projetos separados. A integração utiliza as APIs já disponíveis no projeto.

| Referência | Situação no SOLARIS | Arquivos envolvidos | Reutilização e adaptação | Dependências e limites |
|---|---|---|---|---|
| Informações de bateria | Sem painel dedicado | BatteryInfo.cs; Solaris.Hardware/BatteryReader.cs; HardwareView.xaml.cs | Adaptado para consulta WMI assíncrona, múltiplas baterias e relatório | System.Management existente; dados dependem do firmware |
| Sensores | Monitoramento existente | SensorMonitor.cs; serviços de sensores do SOLARIS | Manter a implementação existente | LibreHardwareMonitor já utilizado |
| Testes de memória e disco | Testes independentes integrados | MemoryBench.cs; DiskBench.cs; MemoryDiskBenchmark.cs; BenchmarkService.cs; BenchmarkView.xaml | Algoritmos adaptados com cargas limitadas e histórico existente | I/O com cache do Windows; escrita limitada a arquivo temporário |
| Análise de gargalos | Sem análise dedicada de sessão | BottleneckAnalyzer.cs; serviços de telemetria | Candidato a adaptação sobre amostras reais | Limiares precisam de validação em diferentes equipamentos |
| Métricas de sobreposição | Tema e gráficos existentes | OverlayMetrics.cs; interface de monitoramento | Avaliar catálogo de métricas em etapa futura | Sobreposição em tempo real exige integração própria |
| Renderização e simulação | Benchmarks existentes mais simples | BenchRenderer.cs; GameSimBench.cs | Não integrado | Dependências gráficas e metodologia de medição distintas |

A leitura de bateria usa dados fornecidos pelo Windows. Capacidade ausente ou zero não gera uma estimativa. A contagem de ciclos só é exibida quando o Windows informa uma instância correspondente. O desgaste é uma estimativa pela diferença entre capacidade de projeto e carga completa.

Não foram importados executáveis, drivers ou outros binários do arquivo de referência. Antes de copiar código de terceiros em outra etapa, confirme os termos de licença aplicáveis.

## Medições de memória e disco

O SOLARIS oferece testes independentes na tela de benchmark. O teste de memória percorre um ciclo pseudoaleatório em posições espaçadas por 64 bytes, medindo a latência por acesso. A leitura soma valores de um vetor e a cópia usa Buffer.BlockCopy. As taxas de memória são bytes lógicos processados por segundo, em GB/s decimais. Os resultados dependem de cache, JIT e carga do sistema.

O teste de disco cria um arquivo exclusivo de 32 MiB na pasta escolhida. Mede escrita sequencial, leitura sequencial e leituras aleatórias de 4 KiB. As taxas são em MB/s decimais, IOPS e latência média por leitura. O I/O usa o cache do Windows e não representa necessariamente a velocidade física do dispositivo. O arquivo é removido ao concluir ou cancelar. Se a remoção falhar, o caminho aparece no erro.

Os testes têm cancelamento cooperativo e prazo padrão de 60 segundos. Uma operação de I/O já iniciada pode demorar a responder ao cancelamento. Os resultados são gravados no histórico existente após conclusão bem-sucedida.

