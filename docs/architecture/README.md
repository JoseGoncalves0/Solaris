# Arquitetura do SOLARIS

A solução SOLARIS.sln reúne os projetos da versão 0.3.0.

| Projeto | Responsabilidade |
| --- | --- |
| Solaris.App | Interface WPF, navegação, preferências e consulta de versões |
| Solaris.Hardware | Inventário e telemetria de hardware |
| Solaris.Optimizations | Catálogo e serviços de manutenção e otimização |
| Solaris.Elevated | Auxiliar existente para operações administrativas |
| Solaris.Tests | Autotestes e verificações independentes |

A interface reutiliza os serviços existentes. Os dados de desenvolvimento ficam em config/dados. Na distribuição, os dados pessoais utilizam LocalAppData/SOLARIS. A migração de dados portáteis preserva a origem.

A revisão especializada das operações administrativas e das proteções do Windows permanece pendente. Esta descrição não constitui aprovação de segurança ou de distribuição.
