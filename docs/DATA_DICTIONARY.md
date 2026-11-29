# Dicionário de Dados (`DATA_DICTIONARY.md`)

**Versão do Schema:** `001` (`schemas/001_analytical_schema.sql`)  
**Motor Analítico:** DuckDB `1.5.6` + Apache Parquet (compressão `ZSTD` / `Snappy`)

---

## 1. Convenções Globais e Identificadores

1. **`FormKey` Canônico (`VARCHAR`):** Formatado como `<OriginPlugin>:<LocalFormID_6Hex>` (ex.: `Skyrim.esm:00012EB7`). Independe da posição do plugin no *load order* (`00`–`FE`), garantindo estabilidade absoluta entre escopos.
2. **Separação Origem vs. Fonte (`OriginPlugin` vs. `SourcePlugin`):**
   - `OriginPlugin`: Plugin que definiu originalmente o registro (`IsOriginDefinition = true`).
   - `SourcePlugin`: Plugin que contém esta versão específica do registro. Se `OriginPlugin != SourcePlugin`, trata-se de um *override* (`IsOverride = true`), jamais contabilizado como novo objeto original.
3. **Unidades Explícitas nos Sufixos:**
   - `_m`: metros físicos ($1\text{ GU} = 0,0142875\text{ m}$).
   - `_m2` / `_km2`: metros quadrados / quilômetros quadrados.
   - `_rad` / `_deg`: radianos / graus.
   - `_bytes`: bytes exatos.
   - `_sec` / `_min`: segundos / minutos.

---

## 2. Tabelas de Proveniência, Execução e Rigor Científico

| Tabela | Chave Primária | Descrição |
| :--- | :--- | :--- |
| `schema_migrations` | `version` | Controle de versão do schema analítico. |
| `installations` | `installation_id` | Metadados da instalação descoberta (caminho, versão de `SkyrimSE.exe`, `steam_build_id`, contagem de criações CC, mods externos e overrides *loose*). |
| `source_files` | `(installation_id, relative_path)` | Inventário completo de executáveis, `.esm`/`.esl` e `.bsa` com `content_layer`, tamanho em bytes e hash SHA-256 / fingerprint. |
| `plugins` | `plugin_name` | Metadados de cabeçalho `TES4`/`HEDR` (`header_record_count`, `master_list_json`, `canonical_load_order`, `sha256_hash`). |
| `extraction_checkpoints` | `checkpoint_key` | Checkpoints transacionais por plugin/BSA permitindo retomada e reúso de cache sem reprocessamento. |
| `analysis_runs` | `run_id` | Histórico auditável de execuções (`scope`, `domain`, `elapsed_ms`, `peak_memory_mb`, configuração JSON). |
| `metric_observations` | `(run_id, metric_id, scope)` | Observações formais com definição, unidade, fonte, método, fórmula, contagem $N$, exclusões, limitações e `epistemic_category`. |
| `verification_claims` | `claim_id` | Matriz de verificação empírica das alegações quantitativas da pesquisa anterior com veredito e consulta SQL reproduzível. |

---

## 3. Tabelas Estruturais Extraídas (Parquet + DuckDB)

| Tabela | Granularidade | Campos Principais e Papel Ontológico |
| :--- | :--- | :--- |
| `records` | 1 linha por versão de `MajorRecord` em cada plugin | `FormKey`, `OriginPlugin`, `SourcePlugin`, `LoadOrderIndex`, `RecordType` (assinatura de 4 letras), `EditorId`, `IsOriginDefinition`, `IsOverride`, `IsDeleted`, `IsInitiallyDisabled`, `IsPersistent`. |
| `record_overrides` *(View)* | 1 linha por override | Filtra `records WHERE IsOverride = true` para auditoria direta de conflitos e modificações de DLCs/patches. |
| `worldspaces` | 1 linha por `WRLD` por plugin | `FormKey`, `EditorId`, `ParentWorldspaceKey`, `ClimateKey`, `WaterKey`, `DefaultLandHeightM`, `DefaultWaterHeightM`. |
| `cells` | 1 linha por `CELL` por plugin | `FormKey`, `EditorId`, `IsInterior`, `IsPublic`, `HasWater`, `WorldspaceKey`, `GridX`, `GridY`, `LocationKey`, `OwnerKey`, `LightingTemplateKey`, `AcousticSpaceKey`, RGB ambiente/direcional/neblina e `FogNearM`/`FogFarM`. |
| `terrain_cells` | 1 linha por célula exterior `LAND` | Estatísticas por célula sobre os $33 \times 33 = 1.089$ vértices `VHGT`: `MinHeightM`, `MaxHeightM`, `MeanHeightM`, `StdHeightM`, `MeanSlopeDeg`, `P90SlopeDeg`, `MaxSlopeDeg`, `RoughnessTriM`, `SubmergedFraction`, `TextureLayerCount`. |
| `terrain_samples` | Amostra DEM $4 \times 4$ por célula exterior ($14,63\text{ m}$) | `WorldspaceKey`, `GridX`, `GridY`, `XM`, `YM`, `ZM`, `SlopeDeg`, `IsSubmerged` (~178.976 pontos em `Tamriel` para raycasting de LOS e interseção exata com `BorderRegion`). |
| `navmeshes` | 1 linha por `NAVM` | `CellKey`, `WorldspaceKey`, `IsInterior`, `VertexCount`, `TriangleCount`, `TotalAreaM2` (área 3D), `ProjectedAreaM2` (área horizontal de piso), `PreferredTriangleCount` e `PreferredAreaM2` (malha viária `Preferred Path`), `DoorPortalCount`, `ExternalLinkCount`. |
| `locations` | 1 linha por `LCTN` | `FormKey`, `EditorId`, `ParentLocationKey`, `KeywordsCsv` (`LocTypeCity`, `LocTypeDungeon`, etc.), `WorldLocationMarkerRefKey`. |
| `regions` | 1 linha por `REGN` | `FormKey`, `EditorId`, `WorldspaceKey`, `IsBorderRegion`, `PolygonCount`, `TotalAreaKm2` (Shoelace), `TotalPerimeterKm`, `PolygonsJson`. |
| `base_objects` | **Definição Lógica** (`STAT`, `MISC`, `WEAP`, `ARMO`, `FURN`, `BOOK`, `INGR`, `TREE`, etc.) | `FormKey`, `RecordType`, `EditorId`, `ModelPath`, `SemanticFamily` (19 famílias), `SemanticSubfamily`, `ModularKitFamily`, `ModularPieceRole`, `ClassificationRule`, `ClassificationConfidence`, `Weight`, `GoldValue`, `IsPlayable`, `IsManipulable`, `BoundWidthM`/`DepthM`/`HeightM`. |
| `instances` | **Instância Posicionada** (`REFR` e `ACHR`) | `FormKey`, `InstanceKind`, `BaseFormKey`, `CellKey`, `WorldspaceKey`, `IsInterior`, `GridX`, `GridY`, `XM`, `YM`, `ZM`, `RotXRad`..`RotZRad`, `Scale`, `IsPersistent`, `IsInitiallyDisabled`, `IsDeleted`, `OwnerKey`, `TeleportDestDoorKey`, `IsMapMarker`, `MapMarkerType`, `MapMarkerCanTravel`. |
| `lights` | Definições `LIGH` | `LightType`, `RadiusM`, `ColorR`/`G`/`B`, `FadeValue`, `FovDeg`, `CastsShadows`, `IsFlicker`, `IsPulse`, `IsPortalStrict`, `CanCarry`. |
| `weathers` | Registros `WTHR` e `CLMT` | `WindSpeed`, `WindDirectionDeg`, distâncias de neblina diurna/noturna em metros e horários de nascer/pôr do sol. |
| `npc_definitions` | Definições `NPC_` e `LVLN` | `HasDisplayName`, `IsUnique`, `IsEssential`, `IsProtected`, `IsRespawn`, `IsChild`, `RaceEditorId`, `NpcCategory`, `ClassEditorId`, `SocioEconomicSector`, `InferredProfession`, `CrimeFactionKey`, `PackageCount`. |
| `npc_factions` | Vínculos NPC ↔ Facção | `NpcFormKey`, `FactionFormKey`, `Rank`. |
| `npc_packages` | Definições `PACK` | `PackageCategory` (14 classes), `InterruptOverride`, `IsScheduled`, `ScheduleHour`, `ScheduleDurationMinutes`, `ConditionCount`, `ProcedureTypesCsv`. |
| `npc_package_links` | Pilha ordenada de IA por NPC | `NpcFormKey`, `PriorityOrder`, `PackageFormKey`. |
| `npc_relationships` | Grafo social `RELA` | `ParentNpcKey`, `ChildNpcKey`, `RankLevel`, `AssociationTypeKey`, `IsSecret`. |
| `factions` | Registros `FACT` | `IsVendor`, `VendorChestRefKey`, `VendorStartHour`/`EndHour`, `VendorBuysStolen`, `TracksCrime`. |
| `quests` | Registros `QUST` (sem textos proprietários) | `QuestTypeRaw`, `QuestCategory`, `IsPlayableQuest`, `IsRadiantOrRepeatable`, `IsWorldEncounter`, `StageCount`, `ObjectiveCount`, `AliasCount`, `SceneCount`, `DialogueInfoCount`, `DoranParberryMotive`. |
| `quest_stages` / `quest_objectives` / `quest_dependencies` | Estrutura e DAG de missões | Estágios, metas e arestas `PrerequisiteQuest`, `StoryManagerNode`, `SpecificLocationAlias` e `ForcedReferenceAlias`. |
| `recipes` | Receitas `COBJ` | `BenchKeywordKey`, `CreatedObjectKey`, `CreatedCount`, `IngredientsJson`. |
| `archives` / `archive_files` | Inventário completo de `.bsa` | Tamanho comprimido e descomprimido, extensão, `AssetDomain`, `Sha256Hash`, `IsLooseOverride`. |
| `meshes` | **Recurso Geométrico** `.nif` (`NiflySharp`) | `MeshPath`, `MeshRole` (`main`, `lod`, `facegen`, `first_person`, `marker`, `auxiliary`), `NumBlocks`, `NumShapes`, `TotalVertices`, `TotalTriangles`, `HasSkinning`, `HasCollision`, `CollisionTypesCsv`, `BboxWidthM`/`DepthM`/`HeightM`, `Sha256Hash`. |
| `textures` | **Aparência** `.dds` (`DdsHeaderParser`) | `TexturePath`, `Width`, `Height`, `MipCount`, `CompressionFormat`, `DxgiFormat`, `BitsPerPixel`, `FunctionalChannel`, `ResolutionTier`, `Sha256Hash`. |
| `asset_dependencies` | Grafo `ESM → NIF → DDS` e `TXST → DDS` | `SourceKind` (`record_to_mesh`, `mesh_to_texture`, `txst_to_texture`), `SourceId`, `TargetPath`, `SlotName`. |
| `interiors` / `buildings` / `dungeons` / `asset_families` | Tabelas analíticas derivadas | Métricas consolidadas por interior, edificação de assentamento, topologia de dungeon e família semântica. |
