# Definições Formais de Métricas (`METRIC_DEFINITIONS.md`)

Todas as métricas registradas na tabela `metric_observations` e apresentadas no *Skyrim World Archaeology Atlas* seguem o contrato científico da Seção 27, classificadas em uma das seis categorias epistêmicas:

- **`Observed` (Observado):** Contagem ou valor binário lido diretamente de registros `.esm`/`.esl` ou cabeçalhos `.bsa`/`.nif`/`.dds`.
- **`Derived` (Derivado):** Transformação matemática determinística e exata sobre dados observados (áreas geométricas, distâncias euclidianas/grafos, razões de reúso, conservação de massa).
- **`Estimated` (Estimado):** Aproximação quantitativa com hipótese explícita e erro delimitado (ex.: área de piso por *footprint* aparado P05–P95 apenas quando `NAVM` está ausente; linha de visão sobre grade DEM de $14,63\text{ m}$ sem oclusão de copa vegetal).
- **`Inferred` (Inferido):** Classificação funcional ou social fundamentada em regras determinísticas auditáveis (`SemanticClassifier`, finalidade de edifícios sem keyword explícita, setor socioeconômico de NPCs).
- **`Hypothesis` (Hipótese):** Proposta explicativa de percepção humana ou parâmetro-alvo recomendado para validação experimental na `AGI Engine`.
- **`Unavailable` (Indisponível):** Propriedade dependente exclusivamente de execução dinâmica de scripts Papyrus em runtime ou telemetria de jogadores reais.

---

## Catálogo das Métricas Principais

| ID da Métrica | Nome | Unidade | Fórmula / Método | Categoria Epistêmica | Exclusões e Limitações |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `records.skyrim_esm.hedr_count` | Registros Totais no Cabeçalho `HEDR` | `records+grups` | `ModHeader.Stats.NumRecords` | `Observed` | Soma `MajorRecords` + contêineres `GRUP` internos ao arquivo. |
| `records.skyrim_esm.major_count` | `MajorRecords` em `Skyrim.esm` | `records` | `COUNT(*)` sobre `EnumerateMajorRecords()` | `Observed` | Exclui cabeçalhos de grupos `GRUP`. |
| `world.tamriel.bbox_km2` | Área da Caixa Delimitadora de `Tamriel` | `km^2` | $(\Delta X_{\text{cel}})(\Delta Y_{\text{cel}}) \times 3424,7777 / 10^6$ | `Derived` | Inclui células oceânicas e fora das fronteiras. |
| `world.tamriel.border_shoelace_km2` | Área Interna ao Polígono `BorderRegion` | `km^2` | $\frac{1}{2}\left|\sum (x_i y_{i+1} - x_{i+1} y_i)\right| / 10^6$ | `Derived` | Inclui lagos/mares internos às fronteiras e picos íngremes. |
| `world.tamriel.border_dry_walkable_km2` | Área Terrestre Caminhável ($\le 45^\circ$) em `Tamriel` | `km^2` | Amostragem DEM $14,63\text{ m}$ em `BorderRegion` com $Z \ge Z_{\text{água}}$ e $\theta \le 45^\circ$ | `Derived` | Não desconta obstáculos rochosos `STAT` sobrepostos ao terreno. |
| `world.tamriel.navmesh_confirmed_km2` | Área Projetada Confirmada de `NAVM` Exterior | `km^2` | $\sum A_{2\text{D}}(\triangle_{\text{NAVM}}) / 10^6$ | `Derived` | Exclui os 5 *child worldspaces* murados e escaladas fora da malha de IA. |
| `world.tamriel.poi_clark_evans_r` | Índice de Agregação Espacial de Clark-Evans ($R$) | `ratio` | $\bar{r}_{\text{NN, obs}} / \frac{1}{2\sqrt{N / A_{\text{border}}}}$ | `Derived` | $R < 1$ indica agrupamento ao longo de vales/corredores; $R = 1$ indica Poisson homogêneo. |
| `world.routes.mean_tortuosity` | Razão Média de Tortuosidade Rodoviária ($\tau$) | `ratio` | $L_{\text{Dijkstra, PreferredPath, 3D}} / D_{\text{Euclidiana, 2D}}$ | `Derived` | Calculada sobre grafo 8-conexo de células ponderado por triângulos `Preferred`. |
| `interiors.<cat>.objects_count` | Objetos Físicos Visíveis por Interior | `objects` | `COUNT(REFR)` ativo excluindo `Marcadores técnicos` | `Observed` | Exclui `XMarker`, `RoomMarker`, `CollisionMarker` e props `InitiallyDisabled`. |
| `interiors.<cat>.objects_per_m2` | Densidade Superficial de Objetos em Interiores | `objects/m^2` | `visible_objects / ProjectedAreaM2(NAVM)` | `Derived` | Calculada sobre células com `NAVM >= 8 m²` confirmada. |
| `clutter.<pair>.median_dist_m` | Proximidade 3D de Coocorrência Cotidiana | `m` | Mediana de $\min_{j \in B} \|p_i - q_j\|_2$ via `cKDTree` por célula | `Derived` | Mede distância centro-a-centro das origens das malhas na mesma `CELL`. |
| `meshes.main.triangles_distribution` | Triângulos por Malha Principal (`.nif`) | `triangles` | Soma de `NiShape.GetNumTriangles()` por `.nif` (`MeshRole = 'main'`) | `Observed` | Exclui malhas `FaceGen`, `LOD`, `1stperson` e marcadores invisíveis. |
| `lighting.warmth_index` | Índice Normalizado de Calor Cromático RGB | `index [-1,1]` | $(R - B) / \max(1, R + G + B)$ | `Derived` | Índice paramétrico de cor de motor; não equivale a temperatura correlata física em Kelvin/lux sem calibração fotométrica. |
| `population.named_humanoids.total_placed` | Habitantes Humanoides Nomeados Únicos Posicionados | `NPCs` | `COUNT(DISTINCT NPC_)` ativo em `ACHR` com `HasDisplayName & IsUnique & !IsRespawn & !IsGhost` | `Observed` | Exclui listas niveladas `LVLN`, guardas genéricos, criaturas e células de teste `WIDeadBodyCleanupCell`. |
| `population.mainland.capital_concentration_pct` | Concentração Urbana nas 9 Capitais | `%` | $100 \times N_{\text{9 capitais}} / N_{\text{continente}}$ | `Derived` | Vinculada recursivamente pela árvore `ParentLocationKey` e *child worldspaces* urbanos. |
| `ai.packages.scheduled_pct` | Fração de Pacotes `PACK` Agendados por Horário/Data | `%` | $100 \times N_{\text{scheduled}} / N_{\text{PACK}}$ | `Observed` | Pacotes com hora/dia fixos podem conter condições adicionais de missão. |
| `quests.playable.count` | Missões Efetivamente Jogáveis | `quests` | `QUST` com `HasDisplayName` ou `ObjectiveCount > 0` fora de containers internos de sistema/diálogo | `Derived` | Parte do fluxo de gatilho depende de scripts Papyrus em runtime. |
| `economy.recipe.mass_ratio` | Razão de Conservação de Massa em Receitas (`COBJ`) | `ratio` | $(m_{\text{produto}} \cdot n_{\text{out}}) / \sum (m_{\text{insumo}, k} \cdot n_k)$ | `Derived` | Baseada no campo `Weight` de inventário definido nos registros base. |
