# Preparação da publicação

## Estado observado

- Repositório local inicializado, branch main.
- origin configurado para https://github.com/JoseGoncalves0/Solaris.
- O último commit local e a branch remota consultada apontam para 2af9ca20e9d1b58684e87bd92c356948e398115e.
- Os arquivos do projeto estão não rastreados. Nenhuma alteração está na área de preparação.

## Candidatos à publicação

Após revisão independente do conteúdo, os seguintes caminhos são candidatos por finalidade

- SOLARIS.sln e arquivos de projeto em src/ e tests/.
- Fontes e recursos da interface em src/.
- Testes automatizados em tests/.
- installer/, scripts/ e .github/workflows/.
- README.md, PROGRESSO_PROJETO.md e documentação em docs/.
- .gitignore, compilar.bat e testar.bat.
- releases/README.md, que documenta a pasta de saída.

Esta classificação descreve a finalidade dos caminhos e não aprova o conteúdo de cada arquivo.

## Revisão pendente

- Todo conteúdo candidato precisa de revisão independente antes de publicação em um repositório público.
- Solaris.Optimizations e Solaris.Elevated incluem funcionalidades administrativas. A análise dessas funcionalidades e de seus mecanismos de proteção exige revisão especializada. Os arquivos foram preservados.
- A auditoria de credenciais e dados pessoais não foi realizada nesta sessão. Não há garantia de ausência desses dados nos candidatos.
- A documentação histórica também precisa ser revisada quanto a informações locais.

## Excluir da publicação

- config/, builds/, bin/, obj/, logs e arquivos temporários.
- docs/backups/ e outros backups particulares.
- releases/ geradas, mantendo apenas o README de referência.

O .gitignore cobre os caminhos e tipos de saída indicados. Ele não substitui a revisão do conteúdo dos arquivos.

## Organização proposta dos commits

1. Estrutura de projetos, fontes e testes.
2. Scripts de desenvolvimento e infraestrutura de distribuição.
3. Documentação e regras de exclusão.

A separação é uma proposta. Nenhum commit novo foi criado ou enviado. Preserve o histórico existente e revise os arquivos antes de qualquer publicação.
