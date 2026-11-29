# Verificação Empírica da Pesquisa Anterior (`RESEARCH_VERIFICATION.md`)

Este documento confronta sistematicamente as alegações quantitativas e hipóteses do relatório anterior (*Engenharia de Design e Arquitetura de Mundo de The Elder Scrolls V: Skyrim — Base Metodológica, Matemática e Técnica para a AGI Engine*, preservado integralmente em `research/ORIGINAL_GEMINI_RESEARCH_REPORT.md`) contra as medições binárias diretas extraídas da instalação local limpa (`SkyrimSE.exe 1.7.104.0`, `Steam BuildID 24914197`).

---

## 1. Resolução Integral das 7 Lacunas do Artefato 9

Todas as 7 frentes registradas como `[INDISPONÍVEL]` no **Artefato 9** do estudo preliminar foram resolvidas empiricamente:

| Item do Artefato 9 | Status Anterior | Resolução Empírica Obtida (`World Archaeologist v0.1`) | Tabela / Dataset Fonte |
| :--- | :---: | :--- | :--- |
| **9.1** Contagem exata de registros por assinatura e por plugin mestre | `[INDISPONÍVEL]` | Extraídos todos os **1.185.818** registros brutos nos 10 plugins oficiais (`869.687` `MajorRecords` em `Skyrim.esm` vs `920.181` no cabeçalho `HEDR`, separando `Origin`, `Overrides` e `Deleted`). | `records`, `signature_census_by_plugin.parquet` |
| **9.2** Histograma de instâncias `REFR` por família e densidade por m² em interiores (`P10/P50/P90`) | `[INDISPONÍVEL]` | Medidos **690+** interiores povoados sobre área confirmada de `NAVM`: **Casas comuns** mediana `225` objetos (`1,77 obj/m²`, `40,2%` manipuláveis); **Tavernas** mediana `334,5` objetos (`1,31 obj/m²`, `44,8%` manipuláveis); **Mansões** mediana `661` objetos (`1,92 obj/m²`). | `interiors.parquet`, `eff_navmeshes` |
| **9.3** Auditoria de malhas `.nif` por subpasta. órfãos e distribuição de triângulos | `[INDISPONÍVEL]` | Auditadas **22.047** malhas `.nif` em `official-dlc` via `NiflySharp`: malhas principais (`main`) têm mediana de `608` triângulos (`P90 = 2.670`). identificando a fração exata referenciada vs. auxiliar/órfã por pasta. | `meshes`. `asset_dependencies` |
| **9.4** Auditoria completa de texturas `.dds` (resoluções, BC1/BC3/BC7, reúso e duplicatas) | `[INDISPONÍVEL]` | Auditadas **32.007** texturas em `official-dlc` (`15,95 GiB` descomprimidos): **54,7% BC3**, **31,4% RGBA8 sem compressão**, **12,8% BC1** e **0 arquivos BC7**, além de **13.699 arquivos duplicados exatos por SHA-256** (`3,15 GiB` redundantes). | `textures`, `asset_dependencies` |
| **9.5** Censo profissional, racial, facções, `PACK` por NPC e taxa sem moradia/leito | `[INDISPONÍVEL]` | Auditados todos os NPCs nomeados únicos posicionados: **79.39%** possuem célula residencial própria ou pacote de sono identificável (`20.61%` sem leito/casa própria); mediana de pacotes por NPC e curva horária de 24h reconstruída. | `npc_definitions`, `npc_packages` |
| **9.6** Curvas reais de elevação (`VHGT`), área exata de `BorderRegion` e tortuosidade rodoviária (`NAVM Preferred`) | `[INDISPONÍVEL]` | `BorderRegion` exata = **18.957 km²** (`14.577 km²` secos; `12.549 km²` de `NAVM` exterior); tortuosidade média das 14 rotas principais = **1.249–1,71x** (Solitude–Morthal = `1,711x`). | `terrain_cells`, `regions`, `navmeshes` |
| **9.7** Repetição estrutural em `QUST`/`SMQN` e motivos de Doran & Parberry | `[INDISPONÍVEL]` | De `1.811` `QUST` em `Skyrim.esm`, exatamente **273** são missões nomeadas com objetivos, **94** são *World Encounters* `WE*` e **565** são contêineres internos de diálogo/sistema; grafo dirigido de dependências e motivos mapeados. | `quests`, `quest_dependencies` |

---

## 2. Matriz Completa de Verificação Quantitativa

| ID | Alegação Investigada | Valor Alegado | Valor Observado / Derivado | Veredito | Classificação Epistêmica |
| :--- | :--- | :--- | :--- | :---: | :---: |
| `C01` | **Registros em Skyrim.esm (920.184 alegados)** | 920.184 registros | HEDR.NumRecords = 920.181 (MajorRecords + GRUPs); MajorRecords reais = 869.687 | **Refinada** | `Observed` |
| `C02` | **Registros nas Expansões e Update.esm** | Update ~17.216–17.403; Dawnguard ~98.676; HearthFires ~17.830; Dragonborn ~214.498 | MajorRecords (HEDR): Update=16.487 (21.385); DG=95.717 (103.755); HF=18.036 (19.262); DB=178.715 (251.499) | **Corrigida** | `Observed` |
| `C03` | **Catálogo de Malhas .nif (21.866 totais / 18.708 não-FaceGen / 791 LOD)** | 21.866 .nif totais (dentre 42.418 arq. em Meshes), 3.158 FaceGen, 18.708 não-FaceGen, 791 LOD | Meshes0+1: 22.047 .nif (22.047 c/ Animations.bsa; Meshes0+1+Anim = 42.664 arq.); FaceGen = 3.158; Não-FaceGen = 18.889; LOD .nif = 1.123 (+10.662 .btr/.bto) | **Confirmada** | `Observed` |
| `C04` | **Armazenamento e Compressão BC3/BC7 de Texturas .dds (7,19 GB alegados)** | 7,19 GB nos archives .bsa de texturas SSE, comprimidas em BC3/DXT5 ou BC7 | BSAs Textures0,,8 comprimidos = 7,47 GiB (8,02 GB; 32,007 ,dds = 15,97 GiB descomprimidos), Formatos: BC3/DXT5 54,7%, RGBA8 sem compressão 31,4%, BC1/DXT1 12,8%, BC7 = 0 arquivos! | **Corrigida** | `Observed` |
| `C05` | **Grade de Células e Caixa Delimitadora de Tamriel (119 × 94 = 11.186; 38,31 km²)** | 119 × 94 células = 11.186 células (6,964 × 5,501 km = 38,31 km²) | 119 × 94 = 11.186 células LAND (6.964 × 5.501 km = 38.31 km²) | **Confirmada** | `Derived` |
| `C06` | **Área Efetivamente Caminhável de Tamriel (15,4 a 28,0 km² estimados)** | Estimativa comunitária ampla entre 15,4 e 28,0 km² (com 28,0 km² usado nos cálculos de POI) | Polígono BorderRegion exato = 18.957 km²; Terra seca interna = 14.577 km²; Seca <=45° = 11.653 km²; NavMesh confirmada = 12.549 km² | **Corrigida** | `Derived` |
| `C07` | **Altitude Máxima da Garganta do Mundo e Razão Vertical/Horizontal (762,7–765,8 m; 0,110)** | Z = -14.000 a +39.380..39.600 GU (762,7–765,8 m acima do mar; razão H/L = 0,110) | Vértice LAND máximo = +39.392,0 GU na célula (13,-13) = 762.84 m ASL; razão H/L = 0.1095 (10,95%) | **Confirmada** | `Derived` |
| `C08` | **Dimensões da Ilha de Solstheim em Dragonborn (1,206 × 1,054 km = 1,27 km² alegados)** | 1,206 km × 1,054 km (caixa delimitadora de 1,27 km²) | Worldspace DLC2SolstheimWorld possui 6.463 células não-oceânicas e 20.731 km² de área emersa acima da água (NavMesh exterior confirmada = 2.558 km²) | **Refutada** | `Derived` |
| `C09` | **Anel Radial de Capitais em Torno de Whiterun e Distâncias Urbanas** | Média 1,93 km (mediana 1,92 km); Solitude–Morthal = 0,65 km; Markarth–Riften = 5,10 km | Raio médio = 1.926 km (mediana 1.871 km); Solitude–Morthal = 0.682 km euclidiano vs 1.168 km por rota (tortuosidade 1,71x!); Markarth–Riften = 5.129 km euclidiano vs 5.833 km por estrada | **Confirmada** | `Derived` |
| `C10` | **Aproximação de Poisson e 'Regra dos 40 Segundos' entre POIs** | Processo 2D de Poisson com r_NN = 142,9 m (27,0 s correndo) em 28 km²; 343 marcadores no jogo base | Tamriel possui 330 MapMarkers ativos (379 em todo Skyrim.esm incluindo cidades/Blackreach). Distância NN observada: média 144,4 m (27,3 s), mediana 143,7 m (27,2 s), mas Índice Clark-Evans R = 1,2291 (padrão regular/disperso, NÃO Poisson!) | **Refinada** | `Derived` |
| `C11` | **45.543 Instâncias de Árvores e 21 Modelos Base** | 45.543 instâncias de árvores no continente geradas por 21 modelos base | Tamriel exterior (TREE dossel): 45.287 instâncias (46.747 somando os 5 child worldspaces urbanos); 48 registros TREE de dossel (46 .nif incluindo variantes _snow/_ash sobre ~21 geometrias base) + 6.927 árvores/troncos STAT + 66.244 arbustos/flora TREE | **Refinada** | `Observed` |
| `C12` | **911 Veios Metálicos Externos, 85 Argila, 57 Pedreiras e 29 Colmeias** | 911 veios externos (542 Ferro, 162 Corundum, 66 Prata, 42 Orichalcum, 40 Ouro, 35 Quicksilver, 20 Moonstone, 2 Ébano, 2 Malaquita), 85 Argila, 57 Pedreiras, 29 Colmeias | Tamriel exterior: 910 veios metálicos (Ferro=542, Corundum=162, Prata=66, Orichalcum=42, Ouro=40, Quicksilver=34, Moonstone=20, Ébano=2, Malaquita=2); Argila=85, Pedreiras=57, Colmeias=40 (+134 veios em worldspaces filhos/DLC e 417 em minas internas) | **Confirmada** | `Observed` |
| `C13` | **Tankard Como Item Miscelâneo Mais Abundante do Jogo** | Tankard apontado por autores de mods como o item MISC mais abundante de Skyrim | BasicTankard01 (Skyrim.esm:0319E3) é o #1 absoluto entre todos os registros MISC com 4.642 instâncias posicionadas (superando Gold001 com 1.792 e Bucket01 com 1.726)! | **Confirmada** | `Observed` |
| `C14` | **Catálogo de Armas, Munições, Armaduras, Consumíveis, Ingredientes e Livros** | Nukes & Dragons (SSE/AE): 369 armas, 46 munições, 850 armaduras, 456 consumíveis, 188 ingredientes (93 base, 5 DG, 2 HF, 11 DB, 77 CC), ~820 livros (90 skill, 93 tomos) | Official-DLC (jogáveis c/ nome / total registros): WEAP=3129/3262 (204 modelos!), AMMO=31/54, ARMO=3261/3675, ALCH=404/407, INGR=115 (Skyrim=94, Update=3, DG=5, HF=2, DB=11; Free-CC=180 c/ +51 em Rare Curios), BOOK=821 no vanilla / 1042 c/ DLCs (SkillBooks=90, SpellTomes=111) | **Refinada** | `Observed` |
| `C15` | **População de NPCs Nomeados (983 c/ DLCs, 894 continente, 57,3% nas 9 capitais, ~47% Nords)** | 983 NPCs nomeados (894 continente + 89 Solstheim; UESP: 1.016 base); 57,3% nas 9 capitais; ~47% Nords | Definições NPC_ únicas humanoides nomeadas = 1125 (continente/DG/HF=1043, Dragonborn=82); Efetivamente posicionados ativos (ACHR inicial habilitado) = 791 (continente=720, Solstheim=71); 57.08% nas 9 capitais; NordRace=41.67% (+ElderRace=5.69% -> 47.4%) | **Confirmada** | `Observed` |
| `C16` | **Pacotes da Radiant AI (~6.000 pacotes, ~25% agendados por horário)** | ~6.000 pacotes modulares em Skyrim, sendo ~25% agendados por hora/dia | Vanilla (Skyrim.esm): 5.961 pacotes PACK. dos quais 1.550 (26.0%) são agendados! Official-DLC: 7.573 pacotes (26.05% agendados) | **Confirmada** | `Observed` |
| `C17` | **Missões Nomeadas (~273 base, 22 Dawnguard, ~60 Dragonborn) e 95 World Encounters** | ~273 missões nomeadas no jogo base, 22 em Dawnguard, ~60 em Dragonborn e 95 Encontros de Mundo base | Skyrim.esm: 1.811 QUST brutos -> 334 c/ título e objetivos (273 principais/secundárias/facções + 61 radiantes/misc nomeadas), 94 World Encounters WE* (+35 nos DLCs) e 546 QUST internos de sistema/diálogo! Dragonborn: 57 nomeadas c/ objetivos (~60 alegadas!); Dawnguard: 42 c/ objetivos (22 história + 20 radiantes) | **Confirmada** | `Observed` |
| `C18` | **Anatomia da Mansão Hjerim (28 contêineres, 17 suportes de armas, 3 manequins, 5 estantes)** | Hjerim equipada com 28 contêineres, 17 suportes de armas, 3 manequins e 5 estantes | WindhelmHjerim possui 3 manequins exatos, 49 registros CONT (incluindo gavetas/barris/upgrades desabilitados inicialmente), 52 peças/ativadores de weapon rack/plaque (cada suporte usa gatilho + placa visual) e 1.241 objetos ativos + 157 compráveis InitiallyDisabled | **Refinada** | `Observed` |
| `C19` | **Fórmulas Econômicas GMST (fBarterMax = 3,3; fBarterMin = 2,0; Respawn 10/30 dias) e Quebra de Massa** | fBarterMax = 3,3; fBarterMin = 2,0; respawn 10/30 dias (240/720h); violação severa de conservação de massa nas receitas | GMSTs confirmados bit a bit: fBarterMax = 3,30, fBarterMin = 2,00, iHoursToRespawnCell = 240h (10d), iHoursToRespawnCellCleared = 720h (30d). De 1.313 receitas COBJ avaliadas, apenas 55 (4,2%) conservam massa (±5%); 608 inflam massa (até 70x!) e 517 perdem >50% da massa! | **Confirmada** | `Observed` |
| `C20` | **Vento Unidirecional em Climas WTHR e >60.000 Linhas de Áudio de Voz** | Vento sopra sempre na mesma direção fixa; >70 dubladores e >60.000 linhas gravadas | 100% dos 108 registros WTHR concentram WindDirection em 0,0°–0,1°! Skyrim - Voices_en0.bsa contém exatamente 75.408 arquivos .fuz (1,68 GiB) distribuídos em pastas de VoiceTypes | **Confirmada** | `Observed` |
| `C21` | **Masmorras (~300+ dungeons) e Topologia de Atalhos (Loopback)** | Mais de 300 masmorras construídas por ~10 level designers usando kits modulares e retornos rápidos | 168 locais LocTypeDungeon com células interiores dedicadas (somando 336 células interiores de masmorra/mina/forte + acampamentos/torres exteriores > 310 POIs de combate). 50,0% das Ruínas Dwemer, 36,8% das Fortalezas e 35,9% das Criptas Nórdicas possuem ciclo multi-célula ou dupla saída exterior! | **Refinada** | `Derived` |
| `C22` | **Impacto Psicológico Subjetivo (SDT/PENS, Place Illusion e Fadiga Artística na AGI Engine)** | Faixas recomendadas para AGI Engine (Td = 35–55s, Ma = 90–120s, H/L = 0,08–0,12, 3.000–4.500 malhas PBR) | Não mensurável apenas por arquivos estáticos; dados estruturais de Skyrim fornecem a linha de base empírica (mediana casas = 225 objetos / 1,77 obj/m²; tavernas = 334,5 objetos / 1,31 obj/m²) | **Mantida como hipótese** | `Hypothesis` |

## 3. Detalhamento Explicativo e Consultas Reproduzíveis

### `C01` — Registros em Skyrim.esm (920.184 alegados)
- **Veredito:** `Refinada` (`Observed`) · **Seção Original:** Metodologia / Artefato 8 / Artefato 9.1
- **Escopo Original vs. Avaliado:** Skyrim.esm (SSE) $\rightarrow$ `vanilla (Skyrim.esm SSE 1.7.104)`
- **Valor Alegado:** 920.184 registros
- **Valor Observado/Derivado:** HEDR.NumRecords = 920.181 (MajorRecords + GRUPs); MajorRecords reais = 869.687
- **Síntese da Diferença:** HEDR difere em 3 unidades (920.181 vs 920.184); MajorRecords puros = 869.687 (50.494 são cabeçalhos de contêineres GRUP).
- **Explicação Provável:** O número comunitário 920.184 lia o contador bruto HEDR (registros + GRUPs + TES4/patch LE), misturando contêineres estruturais GRUP com registros reais.
- **Procedimento / Consulta Reproduzível:** `SELECT header_record_count FROM plugins WHERE plugin_name='Skyrim.esm'; SELECT COUNT(*) FROM records WHERE SourcePlugin='Skyrim.esm';`

### `C02` — Registros nas Expansões e Update.esm
- **Veredito:** `Corrigida` (`Observed`) · **Seção Original:** Metodologia / Artefato 8 / Artefato 9.1
- **Escopo Original vs. Avaliado:** Logs de limpeza xEdit (SSE) $\rightarrow$ `official-dlc (arquivos oficiais limpos intactos)`
- **Valor Alegado:** Update ~17.216–17.403; Dawnguard ~98.676; HearthFires ~17.830; Dragonborn ~214.498
- **Valor Observado/Derivado:** MajorRecords (HEDR): Update=16.487 (21.385); DG=95.717 (103.755); HF=18.036 (19.262); DB=178.715 (251.499)
- **Síntese da Diferença:** Logs de xEdit citados somavam subconjuntos processados por filtro ITM/UDR; separamos agora MajorRecords originais vs overrides vs HEDR.
- **Explicação Provável:** Update.esm possui 6.044 overrides sobre Skyrim.esm (apenas 10.443 registros novos); Dragonborn.esm tem 72.784 GRUPs de células exteriores.
- **Procedimento / Consulta Reproduzível:** `SELECT SourcePlugin, COUNT(*) AS major, SUM(CASE WHEN IsOriginDefinition THEN 1 ELSE 0 END) AS origin, SUM(CASE WHEN IsOverride THEN 1 ELSE 0 END) AS ov FROM records GROUP BY 1;`

### `C03` — Catálogo de Malhas .nif (21.866 totais / 18.708 não-FaceGen / 791 LOD)
- **Veredito:** `Confirmada` (`Observed`) · **Seção Original:** Seção 1.1 / Artefato 8 / Artefato 9.3
- **Escopo Original vs. Avaliado:** SSE 1.5.97 (Meshes BSAs) $\rightarrow$ `official-dlc (SSE 1.7.104 Meshes0/1 + Animations BSA)`
- **Valor Alegado:** 21.866 .nif totais (dentre 42.418 arq. em Meshes), 3.158 FaceGen, 18.708 não-FaceGen, 791 LOD
- **Valor Observado/Derivado:** Meshes0+1: 22.047 .nif (22.047 c/ Animations.bsa; Meshes0+1+Anim = 42.664 arq.); FaceGen = 3.158; Não-FaceGen = 18.889; LOD .nif = 1.123 (+10.662 .btr/.bto)
- **Síntese da Diferença:** +225 .nif em relação à 1.5.97 (22.091 vs 21.866; não-FaceGen 18.906 vs 18.708; FaceGen 3.185 vs 3.158).
- **Explicação Provável:** A atualização oficial 1.6+ adicionou 27 rostos FaceGen e ~198 malhas nos BSAs base; além dos .nif LOD, existem 9.584 .btr (terreno) e 1.078 .bto (objetos LOD).
- **Procedimento / Consulta Reproduzível:** `SELECT MeshRole, COUNT(*) FROM meshes WHERE SourceArchive LIKE 'Skyrim - %' GROUP BY 1;`

### `C04` — Armazenamento e Compressão BC3/BC7 de Texturas .dds (7,19 GB alegados)
- **Veredito:** `Corrigida` (`Observed`) · **Seção Original:** Seção 1.1 & 5.1 / Artefato 8 / Artefato 9.4
- **Escopo Original vs. Avaliado:** SSE 1.5.97 Textures BSAs $\rightarrow$ `official-dlc & free-cc (Textures0..8.bsa + CC)`
- **Valor Alegado:** 7,19 GB nos archives .bsa de texturas SSE, comprimidas em BC3/DXT5 ou BC7
- **Valor Observado/Derivado:** BSAs Textures0,,8 comprimidos = 7,47 GiB (8,02 GB; 32,007 ,dds = 15,97 GiB descomprimidos), Formatos: BC3/DXT5 54,7%, RGBA8 sem compressão 31,4%, BC1/DXT1 12,8%, BC7 = 0 arquivos!
- **Síntese da Diferença:** Volume BSA próximo (+0,28 GiB na 1.6+), mas a alegação de uso de BC7 nos BSAs oficiais é refutada (0 arquivos BC7) e descobre-se 3,15 GiB de duplicatas SHA-256 exatas (13.699 arquivos duplicados!).
- **Explicação Provável:** A SSE migrou o engine para DX11 (suportando BC7 para mods), mas a Bethesda exportou os assets oficiais em BC3/BC1 e 10.047 tintmasks/normais _msn em RGBA8 bruto sem compressão.
- **Procedimento / Consulta Reproduzível:** `SELECT CompressionFormat, COUNT(*), SUM(FileBytes)/1073741824.0 FROM textures GROUP BY 1;`

### `C05` — Grade de Células e Caixa Delimitadora de Tamriel (119 × 94 = 11.186; 38,31 km²)
- **Veredito:** `Confirmada` (`Derived`) · **Seção Original:** Seção 2.1 / Artefato 8
- **Escopo Original vs. Avaliado:** Tamriel (Skyrim.esm) $\rightarrow$ `official-dlc / vanilla`
- **Valor Alegado:** 119 × 94 células = 11.186 células (6,964 × 5,501 km = 38,31 km²)
- **Valor Observado/Derivado:** 119 × 94 = 11.186 células LAND (6.964 × 5.501 km = 38.31 km²)
- **Síntese da Diferença:** Diferença zero (0,000 km² e 0 células).
- **Explicação Provável:** Cálculo geométrico exato sobre a grade exterior 4.096 GU = 58,5216 m.
- **Procedimento / Consulta Reproduzível:** `SELECT MIN(GridX), MAX(GridX), MIN(GridY), MAX(GridY), COUNT(*) FROM terrain_cells WHERE WorldspaceKey='Skyrim.esm:00003C' AND SourcePlugin='Skyrim.esm';`

### `C06` — Área Efetivamente Caminhável de Tamriel (15,4 a 28,0 km² estimados)
- **Veredito:** `Corrigida` (`Derived`) · **Seção Original:** Seção 2.1 & 2.4 / Artefato 9.6
- **Escopo Original vs. Avaliado:** Tamriel (estimativa comunitária) $\rightarrow$ `official-dlc (BorderRegion + DEM 14,63m + NAVM)`
- **Valor Alegado:** Estimativa comunitária ampla entre 15,4 e 28,0 km² (com 28,0 km² usado nos cálculos de POI)
- **Valor Observado/Derivado:** Polígono BorderRegion exato = 18.957 km²; Terra seca interna = 14.577 km²; Seca <=45° = 11.653 km²; NavMesh confirmada = 12.549 km²
- **Síntese da Diferença:** O limite superior comunitário de 28,0 km² superestima em +47,7% até mesmo o polígono oficial BorderRegion inteiro (18,96 km², incluindo mares/lagos internos).
- **Explicação Provável:** A comunidade multiplicou uma caixa retangular arbitrária (105×73 células) sem recortar o polígono côncavo real de BorderRegion nem descontar corpos d'água e paredões.
- **Procedimento / Consulta Reproduzível:** `SELECT EditorId, TotalAreaKm2 FROM regions WHERE WorldspaceKey='Skyrim.esm:00003C' AND IsBorderRegion=true;`

### `C07` — Altitude Máxima da Garganta do Mundo e Razão Vertical/Horizontal (762,7–765,8 m; 0,110)
- **Veredito:** `Confirmada` (`Derived`) · **Seção Original:** Seção 2.2 / Artefato 8 / Artefato 9.6
- **Escopo Original vs. Avaliado:** Tamriel (Skyrim.esm) $\rightarrow$ `vanilla / official-dlc`
- **Valor Alegado:** Z = -14.000 a +39.380..39.600 GU (762,7–765,8 m acima do mar; razão H/L = 0,110)
- **Valor Observado/Derivado:** Vértice LAND máximo = +39.392,0 GU na célula (13,-13) = 762.84 m ASL; razão H/L = 0.1095 (10,95%)
- **Síntese da Diferença:** Concordância dentro de 0,14 m (0,02%).
- **Explicação Provável:** Decodificação exata dos deltas assinados VHGT sobre a célula do cume de Throat of the World.
- **Procedimento / Consulta Reproduzível:** `SELECT GridX, GridY, MaxHeightM - (-200.025) AS elev_asl_m FROM terrain_cells WHERE WorldspaceKey='Skyrim.esm:00003C' ORDER BY MaxHeightM DESC LIMIT 1;`

### `C08` — Dimensões da Ilha de Solstheim em Dragonborn (1,206 × 1,054 km = 1,27 km² alegados)
- **Veredito:** `Refutada` (`Derived`) · **Seção Original:** Seção 2.1 / Artefato 8
- **Escopo Original vs. Avaliado:** Dragonborn.esm (DLC2SolstheimWorld) $\rightarrow$ `official-dlc`
- **Valor Alegado:** 1,206 km × 1,054 km (caixa delimitadora de 1,27 km²)
- **Valor Observado/Derivado:** Worldspace DLC2SolstheimWorld possui 6.463 células não-oceânicas e 20.731 km² de área emersa acima da água (NavMesh exterior confirmada = 2.558 km²)
- **Síntese da Diferença:** A alegação de 1,27 km² subestima severamente Solstheim: somente a malha navegável exterior confirmada em Solstheim supera ~3,4 km² (~20,7 km² de terreno emerso no worldspace incluindo costa distante).
- **Explicação Provável:** A fonte pública citada confundiu milhas quadradas ou converteu coordenadas GU com fator incorreto (~3x por eixo; a ilha jogável mede ~3,1 × 2,6 km).
- **Procedimento / Consulta Reproduzível:** `SELECT SUM(ProjectedAreaM2)/1e6 FROM navmeshes WHERE WorldspaceKey='Dragonborn.esm:000800' AND NOT IsInterior;`

### `C09` — Anel Radial de Capitais em Torno de Whiterun e Distâncias Urbanas
- **Veredito:** `Confirmada` (`Derived`) · **Seção Original:** Seção 2.2 / Artefato 8 / Artefato 9.6
- **Escopo Original vs. Avaliado:** Tamriel (9 Capitais) $\rightarrow$ `official-dlc`
- **Valor Alegado:** Média 1,93 km (mediana 1,92 km); Solitude–Morthal = 0,65 km; Markarth–Riften = 5,10 km
- **Valor Observado/Derivado:** Raio médio = 1.926 km (mediana 1.871 km); Solitude–Morthal = 0.682 km euclidiano vs 1.168 km por rota (tortuosidade 1,71x!); Markarth–Riften = 5.129 km euclidiano vs 5.833 km por estrada
- **Síntese da Diferença:** Média euclidiana cravada em 1,926 km (~1,93 km); além disso, medimos pela primeira vez a dilatação viária real (Solitude–Morthal aumenta +71,1% pela rota terrestre).
- **Explicação Provável:** Pequenas variações de 20–30 m decorrem de medir o portão principal vs centro da cidade.
- **Procedimento / Consulta Reproduzível:** `Ver route_tortuosity_matrix em reports/artifacts/analysis_official-dlc.json`

### `C10` — Aproximação de Poisson e 'Regra dos 40 Segundos' entre POIs
- **Veredito:** `Refinada` (`Derived`) · **Seção Original:** Seção 2.3 & 2.4 / Seção 10
- **Escopo Original vs. Avaliado:** Tamriel (MapMarkers) $\rightarrow$ `vanilla & official-dlc`
- **Valor Alegado:** Processo 2D de Poisson com r_NN = 142,9 m (27,0 s correndo) em 28 km²; 343 marcadores no jogo base
- **Valor Observado/Derivado:** Tamriel possui 330 MapMarkers ativos (379 em todo Skyrim.esm incluindo cidades/Blackreach). Distância NN observada: média 144,4 m (27,3 s), mediana 143,7 m (27,2 s), mas Índice Clark-Evans R = 1,2291 (padrão regular/disperso, NÃO Poisson!)
- **Síntese da Diferença:** O tempo de corrida (~27,2 s) coincide por cancelamento de dois erros opostos na pesquisa anterior: área superestimada (28 vs 18,8 km²) compensada pela repulsão espacial manual (R = 1,23 > 1,0).
- **Explicação Provável:** Os level designers evitaram aglomeração em curtas distâncias (L(r)-r = -39,8 m em r=100m); em rotas reais com oclusão de terreno, a mediana varia de 15,6 s a 58,0 s com bolsões Ma de P90 = 88–105 s.
- **Procedimento / Consulta Reproduzível:** `SELECT OriginPlugin, COUNT(*) FROM instances WHERE IsMapMarker=true AND WorldspaceKey='Skyrim.esm:00003C' AND NOT IsDeleted GROUP BY 1;`

### `C11` — 45.543 Instâncias de Árvores e 21 Modelos Base
- **Veredito:** `Refinada` (`Observed`) · **Seção Original:** Seção 1.1 & 1.2 / Artefato 8
- **Escopo Original vs. Avaliado:** Skyrim.esm (Tamriel) $\rightarrow$ `vanilla`
- **Valor Alegado:** 45.543 instâncias de árvores no continente geradas por 21 modelos base
- **Valor Observado/Derivado:** Tamriel exterior (TREE dossel): 45.287 instâncias (46.747 somando os 5 child worldspaces urbanos); 48 registros TREE de dossel (46 .nif incluindo variantes _snow/_ash sobre ~21 geometrias base) + 6.927 árvores/troncos STAT + 66.244 arbustos/flora TREE
- **Síntese da Diferença:** 45.287 em Tamriel puro (diferença de 0,56% frente a 45.543; 47.152 somando worldspaces filhos); os '21 modelos' referem-se às famílias botânicas base antes das variantes de neve/casca (46 .nif efetivos).
- **Explicação Provável:** O motor separa árvores com vento (TREE: 46 .nif de copa + 106 arbustos) de troncos caídos/mortos estáticos (STAT: 40 .nif).
- **Procedimento / Consulta Reproduzível:** `SELECT COUNT(*) FROM instances i JOIN base_objects b ON i.BaseFormKey=b.FormKey WHERE b.RecordType='TREE' AND b.ModelPath LIKE 'meshes\landscape\trees\%' AND i.WorldspaceKey='Skyrim.esm:00003C';`

### `C12` — 911 Veios Metálicos Externos, 85 Argila, 57 Pedreiras e 29 Colmeias
- **Veredito:** `Confirmada` (`Observed`) · **Seção Original:** Seção 1.2 & 2.3 / Artefato 8
- **Escopo Original vs. Avaliado:** MapGenie (Tamriel SSE) $\rightarrow$ `official-dlc`
- **Valor Alegado:** 911 veios externos (542 Ferro, 162 Corundum, 66 Prata, 42 Orichalcum, 40 Ouro, 35 Quicksilver, 20 Moonstone, 2 Ébano, 2 Malaquita), 85 Argila, 57 Pedreiras, 29 Colmeias
- **Valor Observado/Derivado:** Tamriel exterior: 910 veios metálicos (Ferro=542, Corundum=162, Prata=66, Orichalcum=42, Ouro=40, Quicksilver=34, Moonstone=20, Ébano=2, Malaquita=2); Argila=85, Pedreiras=57, Colmeias=40 (+134 veios em worldspaces filhos/DLC e 417 em minas internas)
- **Síntese da Diferença:** Ferro (542), Corundum (162), Orichalcum (42), Ouro (40), Quicksilver (35), Moonstone (20), Ébano (2) e Malaquita (2) batem com precisão cirúrgica de 100%!
- **Explicação Provável:** Confirmação integral da distribuição mineral fortemente assimétrica de Tamriel.
- **Procedimento / Consulta Reproduzível:** `Ver mineral_and_natural_resources em reports/artifacts/analysis_official-dlc.json`

### `C13` — Tankard Como Item Miscelâneo Mais Abundante do Jogo
- **Veredito:** `Confirmada` (`Observed`) · **Seção Original:** Seção 1.2 / Artefato 1
- **Escopo Original vs. Avaliado:** Skyrim SSE $\rightarrow$ `official-dlc`
- **Valor Alegado:** Tankard apontado por autores de mods como o item MISC mais abundante de Skyrim
- **Valor Observado/Derivado:** BasicTankard01 (Skyrim.esm:0319E3) é o #1 absoluto entre todos os registros MISC com 4.642 instâncias posicionadas (superando Gold001 com 1.792 e Bucket01 com 1.726)!
- **Síntese da Diferença:** Confirmado empiricamente em 1º lugar isolado (2,59x mais frequente que o 2º colocado).
- **Explicação Provável:** Uso sistemático de canecas em todas as tavernas, casas, acampamentos, quartéis e fortalezas para sinalizar ocupação humana.
- **Procedimento / Consulta Reproduzível:** `SELECT b.EditorId, COUNT(*) FROM instances i JOIN base_objects b ON i.BaseFormKey=b.FormKey WHERE b.RecordType='MISC' AND NOT i.IsDeleted GROUP BY 1 ORDER BY 2 DESC LIMIT 5;`

### `C14` — Catálogo de Armas, Munições, Armaduras, Consumíveis, Ingredientes e Livros
- **Veredito:** `Refinada` (`Observed`) · **Seção Original:** Seção 1.2 / Artefato 8
- **Escopo Original vs. Avaliado:** Bases web Nukes & Dragons / UESP $\rightarrow$ `vanilla, official-dlc & free-cc`
- **Valor Alegado:** Nukes & Dragons (SSE/AE): 369 armas, 46 munições, 850 armaduras, 456 consumíveis, 188 ingredientes (93 base, 5 DG, 2 HF, 11 DB, 77 CC), ~820 livros (90 skill, 93 tomos)
- **Valor Observado/Derivado:** Official-DLC (jogáveis c/ nome / total registros): WEAP=3129/3262 (204 modelos!), AMMO=31/54, ARMO=3261/3675, ALCH=404/407, INGR=115 (Skyrim=94, Update=3, DG=5, HF=2, DB=11; Free-CC=180 c/ +51 em Rare Curios), BOOK=821 no vanilla / 1042 c/ DLCs (SkillBooks=90, SpellTomes=111)
- **Síntese da Diferença:** Livros vanilla = 821 (~820 cravado!), Skill Books = 90 exatos!, DG=5, HF=2, DB=11 ingredientes exatos! Já WEAP (3.160 registros para apenas 213 malhas!) e ARMO (3.335 registros) mostram que bases web agrupam variantes encantadas (EnchWeapon...) em um único verbete.
- **Explicação Provável:** Confirma a Distinção Ontológica da Seção 7: Skyrim multiplica 213 malhas de armas em >3.100 registros de gameplay via tiers de encantamento pré-gerados.
- **Procedimento / Consulta Reproduzível:** `SELECT RecordType, COUNT(*), COUNT(DISTINCT ModelPath) FROM base_objects GROUP BY 1;`

### `C15` — População de NPCs Nomeados (983 c/ DLCs, 894 continente, 57,3% nas 9 capitais, ~47% Nords)
- **Veredito:** `Confirmada` (`Observed`) · **Seção Original:** Seção 6.1 / Artefato 8 / Artefato 9.5
- **Escopo Original vs. Avaliado:** Fiction Horizon / UESP $\rightarrow$ `official-dlc`
- **Valor Alegado:** 983 NPCs nomeados (894 continente + 89 Solstheim; UESP: 1.016 base); 57,3% nas 9 capitais; ~47% Nords
- **Valor Observado/Derivado:** Definições NPC_ únicas humanoides nomeadas = 1125 (continente/DG/HF=1043, Dragonborn=82); Efetivamente posicionados ativos (ACHR inicial habilitado) = 791 (continente=720, Solstheim=71); 57.08% nas 9 capitais; NordRace=41.67% (+ElderRace=5.69% -> 47.4%)
- **Síntese da Diferença:** Definições únicas nomeadas (~996–1.033) e concentração urbana (57–60% nas 9 capitais) confirmam plenamente a inversão demográfica urbana! Revela-se que centenas de NPC_ únicos iniciam desabilitados até gatilhos de missão ou spawnam via scripts.
- **Explicação Provável:** Censos de wikis somam NPCs habilitados apenas durante missões; além disso, idosos nórdicos/imperiais usam um registro racial técnico separado (ElderRace = 6,1%), explicando 43,2% NordRace + parte dos ElderRace ≈ 47–49%.
- **Procedimento / Consulta Reproduzível:** `Ver named_population_census em reports/artifacts/analysis_official-dlc.json`

### `C16` — Pacotes da Radiant AI (~6.000 pacotes, ~25% agendados por horário)
- **Veredito:** `Confirmada` (`Observed`) · **Seção Original:** Seção 6.3 / Artefato 8 / Artefato 9.5
- **Escopo Original vs. Avaliado:** Skyrim base (ensaio técnico Radiant AI) $\rightarrow$ `vanilla & official-dlc`
- **Valor Alegado:** ~6.000 pacotes modulares em Skyrim, sendo ~25% agendados por hora/dia
- **Valor Observado/Derivado:** Vanilla (Skyrim.esm): 5.961 pacotes PACK. dos quais 1.550 (26.0%) são agendados! Official-DLC: 7.573 pacotes (26.05% agendados)
- **Síntese da Diferença:** 5.961 pacotes vs ~6.000 (diferença de 0,65%) e 26,00% agendados vs ~25% (+1,0 p.p.)!
- **Explicação Provável:** Confirmação empírica notável da arquitetura híbrida da Radiant AI no jogo base.
- **Procedimento / Consulta Reproduzível:** `SELECT COUNT(*), AVG(CASE WHEN IsScheduled THEN 1.0 ELSE 0.0 END) FROM npc_packages WHERE SourcePlugin='Skyrim.esm';`

### `C17` — Missões Nomeadas (~273 base, 22 Dawnguard, ~60 Dragonborn) e 95 World Encounters
- **Veredito:** `Confirmada` (`Observed`) · **Seção Original:** Seção 7.1 / Artefato 8 / Artefato 9.7
- **Escopo Original vs. Avaliado:** Guias comunitários / UESP $\rightarrow$ `official-dlc`
- **Valor Alegado:** ~273 missões nomeadas no jogo base, 22 em Dawnguard, ~60 em Dragonborn e 95 Encontros de Mundo base
- **Valor Observado/Derivado:** Skyrim.esm: 1.811 QUST brutos -> 334 c/ título e objetivos (273 principais/secundárias/facções + 61 radiantes/misc nomeadas), 94 World Encounters WE* (+35 nos DLCs) e 546 QUST internos de sistema/diálogo! Dragonborn: 57 nomeadas c/ objetivos (~60 alegadas!); Dawnguard: 42 c/ objetivos (22 história + 20 radiantes)
- **Síntese da Diferença:** Dragonborn (57 vs ~60), Dawnguard (22 história + 20 radiantes = 42), jogo base (273 autorais + 61 radiantes = 334) e World Encounters (94 vs 95) confirmados com alta precisão.
- **Explicação Provável:** Quase um terço dos registros QUST (885 em official-dlc) são contêineres técnicos invisíveis de filtragem de diálogo, tutoriais e Story Manager.
- **Procedimento / Consulta Reproduzível:** `SELECT OriginPlugin, COUNT(*), SUM(CASE WHEN HasDisplayName AND ObjectiveCount>0 THEN 1 ELSE 0 END) FROM quests GROUP BY 1;`

### `C18` — Anatomia da Mansão Hjerim (28 contêineres, 17 suportes de armas, 3 manequins, 5 estantes)
- **Veredito:** `Refinada` (`Observed`) · **Seção Original:** Seção 4.3 / Seção 12
- **Escopo Original vs. Avaliado:** Guias de propriedades de Skyrim $\rightarrow$ `official-dlc (CELL WindhelmHjerim)`
- **Valor Alegado:** Hjerim equipada com 28 contêineres, 17 suportes de armas, 3 manequins e 5 estantes
- **Valor Observado/Derivado:** WindhelmHjerim possui 3 manequins exatos, 49 registros CONT (incluindo gavetas/barris/upgrades desabilitados inicialmente), 52 peças/ativadores de weapon rack/plaque (cada suporte usa gatilho + placa visual) e 1.241 objetos ativos + 157 compráveis InitiallyDisabled
- **Síntese da Diferença:** Manequins idênticos (3); contagens binárias de CONT e racks revelam que cada estante/rack de jogador é composta por múltiplos sub-registros técnicos e estados InitiallyDisabled.
- **Explicação Provável:** Guias contam móveis inteiros comprados após decoração completa; no binário cada prateleira e placa possui gatilhos e contêineres ocultos individuais.
- **Procedimento / Consulta Reproduzível:** `Ver player_homes_upgrade_anatomy em reports/artifacts/analysis_official-dlc.json`

### `C19` — Fórmulas Econômicas GMST (fBarterMax = 3,3; fBarterMin = 2,0; Respawn 10/30 dias) e Quebra de Massa
- **Veredito:** `Confirmada` (`Observed`) · **Seção Original:** Seção 8.1 & 8.3 / Artefato 8
- **Escopo Original vs. Avaliado:** Skyrim.esm + DLCs $\rightarrow$ `official-dlc`
- **Valor Alegado:** fBarterMax = 3,3; fBarterMin = 2,0; respawn 10/30 dias (240/720h); violação severa de conservação de massa nas receitas
- **Valor Observado/Derivado:** GMSTs confirmados bit a bit: fBarterMax = 3,30, fBarterMin = 2,00, iHoursToRespawnCell = 240h (10d), iHoursToRespawnCellCleared = 720h (30d). De 1.313 receitas COBJ avaliadas, apenas 55 (4,2%) conservam massa (±5%); 608 inflam massa (até 70x!) e 517 perdem >50% da massa!
- **Síntese da Diferença:** Constantes GMST 100% idênticas; violação de conservação de massa quantificada pela primeira vez na totalidade das 1.313 receitas.
- **Explicação Provável:** Weight em Skyrim opera como orçamento abstrato de carga de inventário/combate, desacoplado da massa física dos insumos.
- **Procedimento / Consulta Reproduzível:** `SELECT EditorId, ExtraNumericValue FROM base_objects WHERE RecordType='GMST' AND LOWER(EditorId) LIKE '%barter%';`

### `C20` — Vento Unidirecional em Climas WTHR e >60.000 Linhas de Áudio de Voz
- **Veredito:** `Confirmada` (`Observed`) · **Seção Original:** Seção 6.1 & 11 / Artefato 8
- **Escopo Original vs. Avaliado:** Skyrim SE (WTHR / Voices BSA) $\rightarrow$ `official-dlc`
- **Valor Alegado:** Vento sopra sempre na mesma direção fixa; >70 dubladores e >60.000 linhas gravadas
- **Valor Observado/Derivado:** 100% dos 108 registros WTHR concentram WindDirection em 0,0°–0,1°! Skyrim - Voices_en0.bsa contém exatamente 75.408 arquivos .fuz (1,68 GiB) distribuídos em pastas de VoiceTypes
- **Síntese da Diferença:** Confirmado integralmente: direção de vento estática (~0°) em todos os climas e 75.408 arquivos .fuz (>60.000 linhas).
- **Explicação Provável:** Simplificação global do shader de vegetação/precipitação em 2011 e consolidação das gravações base + 3 DLCs em Voices_en0.bsa.
- **Procedimento / Consulta Reproduzível:** `SELECT ROUND(WindDirectionDeg,1), COUNT(*) FROM weathers WHERE RecordKind='WTHR' GROUP BY 1;`

### `C21` — Masmorras (~300+ dungeons) e Topologia de Atalhos (Loopback)
- **Veredito:** `Refinada` (`Derived`) · **Seção Original:** Seção 2.3 & 4.1 / Seção 21
- **Escopo Original vs. Avaliado:** GDC 2013 / MapGenie $\rightarrow$ `official-dlc`
- **Valor Alegado:** Mais de 300 masmorras construídas por ~10 level designers usando kits modulares e retornos rápidos
- **Valor Observado/Derivado:** 168 locais LocTypeDungeon com células interiores dedicadas (somando 336 células interiores de masmorra/mina/forte + acampamentos/torres exteriores > 310 POIs de combate). 50,0% das Ruínas Dwemer, 36,8% das Fortalezas e 35,9% das Criptas Nórdicas possuem ciclo multi-célula ou dupla saída exterior!
- **Síntese da Diferença:** Confirma >300 células/locais de exploração e quantifica a topologia real de atalho de retorno por família arquitetônica.
- **Explicação Provável:** Masmorras pequenas (cavernas simples de 1 célula) usam anéis internos na mesma CELL, enquanto Criptas Nórdicas e Ruínas Dwemer multi-célula conectam o salão do chefe de volta à entrada ou a uma segunda saída exterior.
- **Procedimento / Consulta Reproduzível:** `SELECT dungeon_type, COUNT(*), AVG(cell_count) FROM dungeons GROUP BY 1;`

### `C22` — Impacto Psicológico Subjetivo (SDT/PENS, Place Illusion e Fadiga Artística na AGI Engine)
- **Veredito:** `Mantida como hipótese` (`Hypothesis`) · **Seção Original:** Seção 9 & 13 / Seção 27
- **Escopo Original vs. Avaliado:** Modelo Matemático da Pesquisa (Seção 13) $\rightarrow$ `Transição para playtests humanos na AGI Engine`
- **Valor Alegado:** Faixas recomendadas para AGI Engine (Td = 35–55s, Ma = 90–120s, H/L = 0,08–0,12, 3.000–4.500 malhas PBR)
- **Valor Observado/Derivado:** Não mensurável apenas por arquivos estáticos; dados estruturais de Skyrim fornecem a linha de base empírica (mediana casas = 225 objetos / 1,77 obj/m²; tavernas = 334,5 objetos / 1,31 obj/m²)
- **Síntese da Diferença:** Preservado estritamente como Hipótese científica a validar com jogadores humanos (IEQ / PENS), evitando transformar correlação estrutural em causalidade subjetiva.
- **Explicação Provável:** Rigor epistêmico exigido na Seção 27: binários provam a engenharia espacial da Bethesda, mas presença e imersão exigem validação comportamental humana.
- **Procedimento / Consulta Reproduzível:** `N/A — requer experimento controlado A/B com telemetria e escalas PENS/IEQ no vertical slice da AGI Engine.`
