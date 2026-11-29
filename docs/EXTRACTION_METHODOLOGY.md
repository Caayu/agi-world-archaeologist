# Metodologia de Extração e Resolução (`EXTRACTION_METHODOLOGY.md`)

## 1. Descoberta Determinística e Proveniência

1. A descoberta consulta exclusivamente chaves documentadas do Registro do Windows (`Steam` `libraryfolders.vdf` + `appmanifest_489830.acf`, `Bethesda Softworks\Skyrim Special Edition` e `GOG.com\Games\1711230643`) ou o argumento explícito `--game-dir`, sem varrer discos inteiros.
2. O manifesto de proveniência (`data/manifests/provenance_<scope>.json`) registra o `BuildID` do Steam, a versão PE de `SkyrimSE.exe`, hashes `SHA-256` integrais de todos os plugins `.esm`/`.esl`, impressões digitais rápidas de cabeçalho/cauda dos archives `.bsa` (ou `SHA-256` integral sob `--full-bsa-hash`) e as versões exatas de todas as bibliotecas.

## 2. Resolução de Identificadores (`FormKey`, `FormID` e Load Order)

Na arquitetura da Creation Engine, um `FormID` de 32 bits em disco possui um byte superior (`0x00`..`0xFE`) que indexa a tabela local `MAST` (`ModHeader.MasterReferences`) daquele plugin específico, seguido de 24 bits de identificador local (ou 12 bits em plugins leves `ESL` / flag `Small`).

- Ao abrir cada plugin via `SkyrimMod.CreateFromBinaryOverlay`, o Mutagen resolve imediatamente o índice `MAST` para o nome canônico do arquivo mestre de origem (`ModKey`), produzindo o identificador composto imutável `<OriginPlugin>:<HexID>` (ex.: `Skyrim.esm:00012EB7`).
- Se `Dawnguard.esm` modifica uma célula ou NPC definido em `Skyrim.esm`:
  - `FormKey` permanece `Skyrim.esm:<ID>`.
  - `OriginPlugin = 'Skyrim.esm'` e `SourcePlugin = 'Dawnguard.esm'`.
  - `IsOriginDefinition = false` e `IsOverride = true`.
- Na camada analítica (`analysis/common.py`), cada escopo (`vanilla`, `base-update`, `dawnguard`, `hearthfires`, `dragonborn`, `official-dlc`, `free-cc`) filtra apenas seus plugins autorizados e resolve o estado efetivo (*winning override*) por:
  ```sql
  ROW_NUMBER() OVER (PARTITION BY FormKey ORDER BY LoadOrderIndex DESC) = 1
  ```
  excluindo registros com `IsDeleted = true` nas contagens ativas e preservando os deletados para auditoria forense.

## 3. Decodificação Geométrica e Espacial

### 3.1. Escala Física Exata
A Creation Engine define $128\text{ GU} = 6\text{ ft} = 2\text{ yd} = 1,8288\text{ m}$:
$$1\text{ GU} = \frac{1,8288}{128}\text{ m} = 0,0142875\text{ m}, \qquad 1\text{ Célula Exterior} = 4096\text{ GU} = 58,5216\text{ m} \implies 3.424,7777\text{ m}^2$$

### 3.2. Relevo `LAND` (`VHGT`)
Cada célula exterior contém uma malha de $33 \times 33 = 1.089$ vértices espaçados em $128\text{ GU} = 1,8288\text{ m}$. O sub-registro `VHGT` armazena um `Offset` inicial e deltas incrementais assinados multiplicados por $8\text{ GU}$:
- Na coluna $x = 0$, a cota acumula verticalmente: $H(0, y) = H(0, y-1) + 8 \cdot \Delta(0, y)$ com base inicial $8 \cdot \text{Offset}$.
- Ao longo de cada linha $x = 1 \dots 32$, acumula horizontalmente: $H(x, y) = H(x-1, y) + 8 \cdot \Delta(x, y)$.
- A declividade local em graus é derivada por diferenças finitas centrais de segunda ordem sobre a grade de $1,8288\text{ m}$, e a altitude física acima do nível do mar referencia a cota oceânica de `Tamriel` ($Z_{\text{mar}} = -14.000\text{ GU} = -200,025\text{ m}$).

### 3.3. Referências Persistentes no `TopCell` de Worldspaces
Em arquivos `.esm`, referências exteriores persistentes (incluindo `MapMarkers`, portas de carregamento `DOOR` e NPCs de missões) residem na célula topo do worldspace (`worldspace.TopCell`) sem `CellGrid` explícito. O extrator projeta deterministicamente suas coordenadas $(X_{\text{GU}}, Y_{\text{GU}})$ para a grade exterior via:
$$\text{GridX} = \lfloor X_{\text{GU}} / 4096 \rfloor, \qquad \text{GridY} = \lfloor Y_{\text{GU}} / 4096 \rfloor$$

### 3.4. Malhas Navegáveis (`NAVM`)
Para cada registro `NAVM`, calcula-se a área exata 3D e a área horizontal projetada 2D de todos os triângulos:
$$A_{3\text{D}} = \frac{1}{2}\|(B - A) \times (C - A)\|, \qquad A_{2\text{D}} = \frac{1}{2}|(B_x - A_x)(C_y - A_y) - (B_y - A_y)(C_x - A_x)|$$
separando os triângulos marcados com a flag `Preferred` (estradas e rotas preferenciais de pathfinding).

## 4. Inspeção de Archives `.bsa`, Malhas `.nif` e Texturas `.dds`

- **Archives `.bsa`:** Lidos sequencialmente via `Mutagen.Bethesda.Archives` sem extração em lote para o disco.
- **Malhas `.nif`:** Processadas por `NiflySharp 2.0.4` (`nifly.NifFile`), extraindo versão (`20.2.0.7`, `UserVersion`, `StreamVersion = 100` SSE), blocos `bhk*` de colisão Havok, contagem de `NiShape`/`BSTriShape`, soma exata de vértices e triângulos, caixa delimitadora (AABB) sobre os vértices reais e slots de textura `0..8`.
- **Texturas `.dds`:** Inspecionadas por parser determinístico dos primeiros `148 bytes` (`DDS_HEADER` + extensão `DX10`) aliado ao hash `SHA-256` sobre o payload completo em memória para detecção exata de duplicatas binárias.
