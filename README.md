# AGI Research — World Archaeologist v0.1

Ferramenta científica de arqueologia digital e engenharia quantitativa de mundos virtuais desenvolvida pela **AGI Research** para investigar empiricamente os princípios estruturais, espaciais, arquitetônicos, demográficos e sistêmicos de *The Elder Scrolls V: Skyrim Special Edition* em suporte ao desenvolvimento de um RPG original sobre a **AGI Engine** (C++20 / DirectX 12).

> **Diretriz Ética e Legal:** Esta ferramenta opera exclusivamente em modo **somente leitura** sobre uma instalação legítima local. Nenhum arquivo do jogo é modificado, nenhum asset proprietário ou texto autoral integral é exportado, e nenhum conteúdo da Bethesda é importado para a `AGI Engine`.

---

## 1. Estrutura do Projeto

```text
agi-world-archaeologist/
├── src/
│   ├── Core/                  # Contratos ontológicos, escopos de conteúdo, categorias epistêmicas
│   ├── Normalization/         # Unidades Creation Engine, parser DDS_HEADER/DX10 e classificador determinístico
│   ├── Storage/               # Escrita colunar Parquet (Parquet.Net) e banco analítico DuckDB 1.5.6
│   ├── Extractors/Skyrim/     # Descoberta Steam/GOG, extrator ESM/ESL (Mutagen) e extrator BSA/NIF/DDS (NiflySharp)
│   ├── Analysis/              # Orquestrador de domínios analíticos com prioridade controlada
│   ├── Reporting/             # Gerador de relatórios e matriz de verificação
│   └── CLI/                   # Executável de linha de comando world-archaeologist
├── analysis/
│   ├── common.py              # Views DuckDB por escopo, resolução de winning overrides e estatística
│   ├── assets/                # Atlas de 19 famílias, coocorrência 3D (cKDTree), NIFs, DDS e compressão SHA-256
│   ├── spatial/               # Geografia, DEM 14,63m, BorderRegion, tortuosidade NAVM, LOS, Clark-Evans e Ripley
│   ├── architecture/          # Assentamentos, Anatomia de Interiores, Kits Modulares, Iluminação e Dungeons
│   ├── population/            # Demografia, concentração urbana, moradia/leitos e curva 24h da Radiant AI
│   ├── quests/                # Grafo de missões QUST, conservação de massa COBJ, áudio (.fuz) e animações (.hkx)
│   ├── verification_builder.py
│   └── build_dashboard_and_verification.py
├── schemas/                   # Schema analítico versionado (001_analytical_schema.sql)
├── tests/                     # Suíte xUnit com fixtures binárias sintéticas e oráculo binário independente
├── docs/                      # Documentação arquitetural, metodológica, verificação e aplicações na AGI Engine
├── config/                    # Configuração de exemplo e overrides determinísticos de classificação
├── research/                  # Relatório original da pesquisa preliminar preservado integralmente
├── reports/                   # Dashboard HTML científico offline (skyrim_world_archaeology_atlas.html)
└── world-archaeologist.cmd    # Wrapper CLI pronto para execução direta no Windows
```

---

## 2. Pré-Requisitos, Dependências e Licenças

Todas as dependências possuem versões fixadas (`global.json`, `Directory.Packages.props`, `pyproject.toml` e `uv.lock`) e operam em escopo de usuário sem exigir privilégios administrativos:

| Componente / Biblioteca | Versão Fixada | Licença | Papel no Sistema |
| :--- | :---: | :---: | :--- |
| **.NET SDK (LTS)** | `10.0.404` | MIT | Compilação e runtime C# (`net10.0`) |
| **Mutagen.Bethesda.Skyrim / Core** | `0.54.4` | GPL-3.0 | Leitura binária `BinaryOverlay` somente leitura de `.esm`/`.esl` e `.bsa` |
| **niflysharp** | `2.0.4` | GPL-3.0 | Inspeção geométrica nativa de malhas `.nif` (`BSTriShape`, vértices, triângulos, colisores) |
| **DuckDB.NET.Data.Full / duckdb** | `1.5.6.1` / `1.5.6` | MIT | Banco de dados analítico colunar embarcado |
| **Parquet.Net / pyarrow** | `6.1.0` / `19.0.1` | MIT / Apache-2.0 | Serialização colunar particionada Apache Parquet |
| **numpy / scipy / networkx** | `2.2.3` / `1.15.2` / `3.4.2` | BSD-3-Clause | Geometria espacial (`cKDTree`, `Delaunay`, `KDE`), estatística e teoria dos grafos |
| **xUnit** | `2.9.3` | Apache-2.0 | Suíte automatizada de testes de contrato e validação cruzada |

*(Observação de licenciamento: por utilizar `Mutagen` e `niflysharp` sob GPL-3.0, o código da ferramenta `agi-world-archaeologist` permanece em repositório de pesquisa 100% separado e independente, sem qualquer ligação, inclusão ou distribuição junto ao código proprietário C++20 da `AGI Engine`.)*

---

## 3. Instalação e Comandos Exatos de Execução

Na raiz `agi-world-archaeologist/`:

```powershell
# 1. Sincronizar ambiente virtual Python 3.12 via uv
& "$env:USERPROFILE\.local\bin\uv.exe" sync --python 3.12.9

# 2. Compilar e rodar os testes automatizados
$env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
& "$env:DOTNET_ROOT\dotnet.exe" build -c Release -m:2
& "$env:DOTNET_ROOT\dotnet.exe" test -c Release -m:2

# 3. Descobrir e inspecionar a instalação local de Skyrim Special Edition
.\world-archaeologist.cmd discover
.\world-archaeologist.cmd inspect --game skyrim-se --scope official-dlc

# 4. Extrair registros e metadados BSA/NIF/DDS (suporta --game-dir <path>, retomada por checkpoint e cache)
.\world-archaeologist.cmd extract --game skyrim-se --scope vanilla --skip-archives
.\world-archaeologist.cmd extract --game skyrim-se --scope official-dlc --concurrency 2
.\world-archaeologist.cmd extract --game skyrim-se --scope free-cc --concurrency 2

# 5. Executar análises científicas (por domínio individual ou 'all')
.\world-archaeologist.cmd analyze --domain assets --scope official-dlc
.\world-archaeologist.cmd analyze --domain world --scope official-dlc
.\world-archaeologist.cmd analyze --domain interiors --scope official-dlc
.\world-archaeologist.cmd analyze --domain population --scope official-dlc
.\world-archaeologist.cmd analyze --domain quests --scope official-dlc
.\world-archaeologist.cmd analyze --domain lighting --scope official-dlc
.\world-archaeologist.cmd analyze --domain all --scope official-dlc
.\world-archaeologist.cmd analyze --domain all --scope vanilla
.\world-archaeologist.cmd analyze --domain all --scope free-cc

# 6. Gerar o Dashboard HTML Científico Offline e a Matriz de Verificação
.\world-archaeologist.cmd report --scope official-dlc

# 7. Validar invariantes científicos e consultar estado de execução
.\world-archaeologist.cmd validate
.\world-archaeologist.cmd status
```

Para informar manualmente o diretório do jogo, adicione `--game-dir "D:\Jogos\Skyrim Special Edition"`. Para limpar apenas os datasets gerados sem tocar no jogo, execute `.\world-archaeologist.cmd clean`.

---

## 4. Documentação Científica Inclusa

- [AGENTS.md](AGENTS.md) — Diretrizes operacionais, éticas e de proteção de recursos.
- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) — Arquitetura C# + DuckDB + Parquet + Python.
- [docs/DATA_DICTIONARY.md](docs/DATA_DICTIONARY.md) — Dicionário completo de tabelas, chaves e unidades.
- [docs/EXTRACTION_METHODOLOGY.md](docs/EXTRACTION_METHODOLOGY.md) — Resolução de `FormKey`, *overrides*, `VHGT` e `NAVM`.
- [docs/METRIC_DEFINITIONS.md](docs/METRIC_DEFINITIONS.md) — Fórmulas matemáticas e classificação epistêmica.
- [docs/RESEARCH_VERIFICATION.md](docs/RESEARCH_VERIFICATION.md) — Matriz completa de verificação empírica e resolução do Artefato 9.
- [docs/AGI_APPLICATIONS.md](docs/AGI_APPLICATIONS.md) — Recomendações originais e faixas de produção para a `AGI Engine`.
- [docs/LIMITATIONS.md](docs/LIMITATIONS.md) — Fronteiras estáticas vs. runtime e percepção humana.
- [docs/REPRODUCIBILITY.md](docs/REPRODUCIBILITY.md) — Versões fixadas, hashes SHA-256 e instruções de reprodução.
- [reports/skyrim_world_archaeology_atlas.html](reports/skyrim_world_archaeology_atlas.html) — **Dashboard HTML científico autocontido e navegável offline**.
