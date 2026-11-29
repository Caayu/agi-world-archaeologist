# Arquitetura do Sistema (`ARCHITECTURE.md`)

## 1. Visão Geral

O **AGI Research — World Archaeologist v0.1** adota uma arquitetura modular em duas camadas cooperativas sobre armazenamento colunar compartilhado (**Apache Parquet + DuckDB 1.5.6**), evitando microserviços, servidores web ou parsers binários improvisados:

```mermaid
flowchart TD
    Disc["SkyrimInstallationDiscoverer (Steam VDF / Registry / SHA-256)"]
    Plug["SkyrimPluginExtractor (Mutagen 0.54.4 BinaryOverlay)"]
    Arch["SkyrimArchiveExtractor (Mutagen Archives + NiflySharp 2.0.4 + DdsHeaderParser)"]
    Norm["WorldArchaeologist.Normalization (SkyrimUnits + Deterministic SemanticClassifier)"]
    Parq["Datasets Colunares Particionados (data/parquet/<table>/<source>.parquet)"]
    Duck["Banco Analítico Local (data/archaeologist.duckdb — DuckDB 1.5.6)"]
    PySci["Suíte Científica Python 3.12 (cKDTree, DEM Raycast LOS, NetworkX, KDE, Ripley)"]
    Dash["ReportGenerator (Skyrim World Archaeology Atlas HTML Offline + Matriz de Verificação)"]

    Disc --> Plug
    Disc --> Arch
    Plug --> Norm --> Parq
    Arch --> Norm
    Parq --> Duck
    Parq --> PySci --> Duck
    PySci --> Dash
```

## 2. Módulos C# (.NET 10.0 LTS)

| Projeto | Responsabilidade | Dependências Principais |
| :--- | :--- | :--- |
| `src/Core` | Contratos ontológicos, modelos de instalação/proveniência, escopos de conteúdo (`ContentScope`), categorias epistêmicas (`EpistemicCategory`) e schemas de linhas colunares (`ExtractionRows`). | BCL `.NET 10.0` |
| `src/Normalization` | Conversão exata de unidades da Creation Engine (`SkyrimUnits`), leitura determinística de cabeçalhos `DDS_HEADER`/`DX10` (`DdsHeaderParser`) e classificador semântico determinístico baseado em regras (`SemanticClassifier`) com suporte a overrides manuais (`config/classification_overrides.json`). | `WorldArchaeologist.Core` |
| `src/Storage` | Escrita atômica colunar comprimida (`ParquetDatasetWriter`) e gerenciador transacional `AnalyticalDatabase` (schema versionado `001_analytical_schema.sql`, checkpoints de retomada, materialização Parquet → DuckDB e persistência de `metric_observations`). | `DuckDB.NET.Data.Full 1.5.6.1`, `Parquet.Net 6.1.0` |
| `src/Extractors/Skyrim` | Descoberta automática de instalação sem varredura cega de disco (`SkyrimInstallationDiscoverer`), leitura binária zero-copy `BinaryOverlay` de plugins `.esm`/`.esl` (`SkyrimPluginExtractor`) e inspeção em streaming controlado (`BoundedChannel` capacidade `8`, `MaxConcurrency = 2`) de archives `.bsa`, malhas `.nif` e texturas `.dds` (`SkyrimArchiveExtractor`). | `Mutagen.Bethesda.Skyrim 0.54.4`, `Mutagen.Bethesda.Core 0.54.4`, `niflysharp 2.0.4` |
| `src/Analysis` | Orquestração da suíte científica por domínio (`assets`, `world`, `interiors`, `population`, `quests`, `lighting`, `dungeons`, `economy`, `all`) com prioridade de processo `BelowNormal`. | `Storage`, Python `.venv` |
| `src/Reporting` | Geração do dashboard HTML científico autocontido offline e consolidação da Matriz de Verificação da pesquisa anterior. | `Storage`, `Analysis` |
| `src/CLI` | Executável `world-archaeologist` expondo os comandos `discover`, `inspect`, `extract`, `analyze`, `report`, `validate`, `status` e `clean`. | Todos os módulos |

## 3. Módulos Analíticos Python (`analysis/`)

- `analysis/common.py`: Conexão DuckDB limitada (`2 threads`, `4GB` RAM) com resolução exata de *winning overrides* (`ROW_NUMBER() OVER (PARTITION BY FormKey ORDER BY LoadOrderIndex DESC)`) isolada para cada um dos 7 escopos oficiais (`vanilla`, `base-update`, `dawnguard`, `hearthfires`, `dragonborn`, `official-dlc`, `free-cc`).
- `analysis/assets/analyze_assets.py`: Censo de assinaturas por plugin, Atlas das 19 famílias semânticas, análise de coocorrência 3D de objetos cotidianos (`scipy.spatial.cKDTree`), auditoria geométrica `.nif` (triângulos, vértices, colisores, *orphans*) e auditoria `.dds` (formatos BC1/BC3/BC7, resoluções e deduplicação exata por SHA-256).
- `analysis/spatial/analyze_spatial.py`: Decomposição em 5 níveis de área de `Tamriel` e `Solstheim` (BBox, Terreno Presente, Polígono `BorderRegion`, Terreno Seco Caminhável $\le 45^\circ$ e Área Projetada Confirmada de `NAVM`), matriz de tortuosidade rodoviária via Dijkstra sobre triângulos `Preferred Path`, estatística espacial (Clark-Evans $R$, função $L(r)-r$ de Ripley, KDE 2D, Delaunay) e raycasting 3D sobre o modelo digital de elevação (`14,63 m`) para Linha de Visão (LOS), bloqueio de horizonte e ritmo real de descoberta em rotas.
- `analysis/architecture/analyze_architecture.py`: Atlas de 23 assentamentos, Anatomia de Interiores (16 categorias + 20+ estudos de caso + separação de mobília *upgradeable* `InitiallyDisabled`), Kits Modulares (quantização em `256/512 GU`, alinhamento ortogonal, papéis estruturais), Iluminação/Atmosfera (índice de calor cromático RGB, teto de 4 luzes com sombra, direção de vento em `WTHR`) e Topologia de Dungeons em grafos multi-célula (`NetworkX` ciclos ciclomáticos e atalhos *loopback*).
- `analysis/population/analyze_population.py`: Separação ontológica (`NPC_`, `LVLN`, `ACHR`), censo demográfico continente vs Solstheim vs 9 capitais, auditoria de moradia/leitos e reconstrução da curva horária de 24h dos pacotes `PACK` da Radiant AI.
- `analysis/quests/analyze_quests_economy.py`: Grafo dirigido de dependências de `QUST`, separação `Playable` vs `Radiant` vs `World Encounter` vs `System`, motivos de Doran & Parberry, auditoria de conservação de massa nas receitas `COBJ` e inventário de áudio (`.fuz`/`.xwm`) e animações (`.hkx`/`.tri`).

## 4. Decisões de Performance e Isolamento de Recursos

- **Zero extração em massa para disco:** Os ~172.000 arquivos contidos nos 22 archives `.bsa` (~16 GB) são inspecionados em memória via canal limitado (`BoundedChannel(8)`), mantendo o *Peak Working Set* em **~1,48 GiB**. Apenas `2` arquivos temporários reutilizáveis em `%TEMP%` são empregados para a interface C++ do `NiflySharp`, removidos automaticamente no bloco `finally`.
- **Cache Incremental por Hash/Stamp:** Cada plugin e archive grava um checkpoint transacional em `extraction_checkpoints`; reexecuções ou mudanças de escopo reutilizam instantaneamente as partições Parquet já extraídas.
