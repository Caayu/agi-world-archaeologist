# Limitações Metodológicas e Fronteiras Epistêmicas (`LIMITATIONS.md`)

Em cumprimento estrito aos princípios científicos do **World Archaeologist v0.1**, este documento declara explicitamente o que a inspeção estática binária resolve com exatidão e o que permanece fora de seu alcance sem instrumentação de runtime ou testes com jogadores humanos.

## 1. Limitações de Runtime e Simulação Dinâmica

1. **Execução de Scripts Papyrus (`*.pex`):**
   - O extrator contabiliza os `14.031` arquivos `.pex`/`.seq` empacotados em `Skyrim - Misc.bsa` e detecta vínculos de scripts (`VirtualMachineAdapter`) em `QUST`, `NPC_` e `REFR`, mas não executa nem decompila bytecodes Papyrus para simular mutações arbitrárias de variáveis globais em tempo de jogo.
   - *Impacto:* Algumas transições de estágios de missões complexas ou habilitações condicionais (`EnableParent`) ativadas apenas via código Papyrus não aparecem apenas nas condições declarativas `CTDA` dos registros `.esm`.
2. **Grama Procedural (`GRAS` / `LTEX`) e Instanciamento Dinâmico:**
   - A Creation Engine instancia tufos de grama (`GRAS`) proceduralmente em memória apenas dentro do raio ativo (`iGrassCellRadius`) com base nas camadas de textura de terreno (`LAND.Layers` → `LTEX`). Por isso, contabilizamos os registros `GRAS` e sua densidade paramétrica, mas **não inventamos uma contagem estática de tufos de grama no mundo**.
3. **Listas Niveladas (`LVLN` / `LVLI`) e Encontros Dinâmicos:**
   - Spawns dependentes do nível do jogador no instante da visita (bandidos, fauna, saque em baús e encontros `SMQN` na estrada) são contabilizados separadamente como pontos de geração dinâmica, sem confundi-los com habitantes nomeados permanentes.

## 2. Limitações Geométricas, Ópticas e Perceptivas

1. **Linha de Visão (LOS) sobre Terreno vs. Oclusão Completa de Cena:**
   - As análises de visibilidade de monumentos e bloqueio visual de horizonte em `analysis/spatial/analyze_spatial.py` operam sobre o Modelo Digital de Elevação (DEM) extraído diretamente de `LAND/VHGT` (resolução amostrada de $14,63\text{ m}$ e célula de $58,52\text{ m}$).
   - Essa modelagem captura com fidelidade a oclusão orográfica (montanhas, vales e cristas), mas **não rasteriza copas de árvores (`TREE`), muralhas arquitetônicas (`STAT`) nem neblina volumétrica transitória**. Logo, mede *visibilidade topográfica potencial*, e não descoberta cognitiva efetiva pelo jogador.
2. **Parâmetros RGB de Iluminação vs. Fotometria Física:**
   - Os valores RGB extraídos de `LIGH`, `CELL` e `WTHR` pertencem a um pipeline *forward* pré-PBR não calibrado em unidades radiométricas/fotométricas (`lux` ou `cd/m²`). O *Índice de Calor Cromático* calculado nos relatórios descreve a codificação cromática relativa da direção de arte, sem alegar luminância física real na tela pós-*tonemapping*/*imagespace*.
3. **Segmentação de Cômodos em Interiores:**
   - Onde a célula interior possui `NAVM` válida ($\ge 8\text{ m}^2$), utilizamos a **área horizontal projetada exata dos triângulos navegáveis (`ProjectedAreaM2`)**, que exclui vazios externos às paredes e representa fielmente o piso útil. Em raras células sem `NAVM`, o sistema recorre ao *footprint* aparado (`P05–P95`) identificado explicitamente como `TrimmedFootprintEstimate`. A estimativa de cômodos baseia-se em portas internas articuladas e portais de navegação.
4. **Submeshes (`NiShape`) vs. Draw Calls de Runtime:**
   - A contagem de blocos `NiShape`/`BSTriShape` em cada `.nif` mede submalhas geométricas armazenadas no ativo, e não *draw calls* finais na GPU (que variam conforme *culling*, *batching*, sombras multipasse e decalques em runtime).

## 3. Escopo de Conteúdo Local vs. Anniversary Upgrade Completo

- A instalação local auditada (`Steam BuildID 24914197`, `SkyrimSE.exe 1.7.104.0`) contém integralmente o jogo base, `Update.esm`, as 3 expansões oficiais (`Dawnguard`, `HearthFires`, `Dragonborn`), `_ResourcePack` e as **4 Criações Gratuitas** incluídas na SE 1.6+ (`Fishing`, `Survival Mode`, `Rare Curios`, `Saints & Seducers`), mas **não possui o DLC pago *Anniversary Upgrade* (~70 criações adicionais do Creation Club)**.
- Consequentemente, o escopo `anniversary-upgrade` completo (74 criações CC) permanece documentado como ausente nesta máquina, sem extrapolações artificiais.

## 4. Imersão como Fenômeno Humano

- Conforme estabelecido na Seção 27, correlações espaciais e estruturais extraídas de *Skyrim* (densidade de clutter, ritmo de POIs, contraste cromático de tavernas, exagero vertical de $11\%$) documentam **como o artefato foi construído**, mas não provam isoladamente causalidade psicológica. Na `AGI Engine`, toda hipótese derivada deverá ser validada com jogadores humanos via telemetria e questionários padronizados (PENS / IEQ).
