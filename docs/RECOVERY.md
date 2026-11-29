# Recuperação do trabalho do Carbon

## Baseline v0.1 — 2026-11-28

Implementação e pesquisa recuperadas do Gemini Carbon; a recuperação não reivindica
a autoria desses módulos. Git inicializado previamente, sem commits. Dashboard HTML
e bundles analíticos de vanilla, official-dlc e free-cc encontrados no disco.
O primeiro commit preserva esse estado, antes das correções científicas da v0.1.1.
O dashboard original poderá ser recuperado com `git show <commit-inicial>:reports/skyrim_world_archaeology_atlas.html`.

`baseline_v0.1.json` registra SHA-256 dos arquivos de código, documentação, relatórios,
banco e Parquet recuperados. Os dados locais e caches proprietários permanecem fora
do Git, sem exclusões do disco. Os hashes permitem verificar a identidade do baseline;
reprodução da extração exige a instalação local identificada pelos manifestos em data/.

Dependências Python verificadas: Python 3.12.9, duckdb 1.5.6, pyarrow 19.0.1,
numpy 2.2.3, scipy 1.15.2, networkx 3.4.2. A solução existente é `.slnx`, embora
algumas instruções antigas mencionem `.sln`.

Revisão inicial de versionamento: apenas código, configurações de exemplo,
documentação, pesquisa e resultados analíticos JSON/HTML. Nenhum binário de jogo,
Parquet, DuckDB, strings localizadas, ambiente ou dependência deve entrar no índice.
Os resultados recuperados ainda não são resultados validados da v0.1.1.
