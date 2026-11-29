# Aplicações Científicas e Recomendações Originais para a AGI Engine (`AGI_APPLICATIONS.md`)

> [!IMPORTANT]
> **Fronteira de Governança:** Este documento apresenta **recomendações científicas e referenciais analíticos** derivados das medições empíricas sobre *Skyrim Special Edition*, respeitando integralmente a arquitetura já implementada e testada na **AGI Engine `v0.6.0`** (`SlotMap` geracional, `DynamicAabbTree` dual, solver Sequential Impulse 6-DOF a `120 Hz` com *sleeping* por ilhas, `AssetCache`/`SceneManifest`, `ArcanaWorld` com as três lâminas antimágicas e `SwordFighter`). Nenhuma recomendação abaixo substitui subsistemas existentes nem altera unilateralmente o `MASTER_ROADMAP.md`.

---

## 1. Descobertas Empíricas Traduzidas nos 7 Eixos Científicos (Seção 29)

### D01 —World Design & Escala Perceptiva (`BorderRegion` Real = `18,96 km²`, Caminhável = `11,65–14,58 km²`)
1. **Observado em Skyrim:** A caixa delimitadora de `Tamriel` mede `38,31 km²` (`119 × 94` células), mas o polígono oficial `BorderRegion` contém apenas **`18,96 km²`**, dos quais **`14,58 km²`** são terra seca, **`11,65 km²`** têm declive $\le 45^\circ$ e **`12,55 km²`** possuem `NAVM` exterior projetada. Somada ao cume de `762,84 m` ($H_{\max}/L = 10,95\%$) e tortuosidade viária de `1,14x–1,71x` (mediana de visada desimpedida de apenas `300–700 m` nas rotas), essa área modesta sustenta centenas de horas.
2. **Por que é útil:** Prova matematicamente que a equipe não precisa construir um mapa vazio de `100+ km²` para *The Northern Valley*; `14–24 km²` secos bem esculpidos entregam escala continental percebida.
3. **Hipótese de design associada:** Manter razão vertical-horizontal em `0,08–0,12` e oclusão orográfica com horizonte local mediano de `300–650 m` multiplica a distância subjetiva sem exigir vastidão vazia.
4. **Aplicação original na AGI:** Esculpir vales glaciais inspirados em *Jotunheimen/Lofoten* com passos estreitos e marcos distantes em silhueta, usando nossa escala temporal própria e sem telas de carregamento urbanas.
5. **Sistema da AGI beneficiado:** Ferramentas de autoria de terreno / `SceneManifest` e streaming regional futuro.
6. **Como validar:** Playtest A/B em fatia de `2 × 2 km` medindo estimativa verbal de distância e tempo percebido pelos jogadores.
7. **Risco de interpretação incorreta:** Criar cânions claustrofóbicos artificiais em todo o mapa, eliminando vistas panorâmicas (*Prospect* de Appleton).

---

### D02 — Ritmo Espacial Anti-Aglomeração (`Clark-Evans R = 1,2291` + Bolsões *Ma*)
1. **Observado em Skyrim:** Os `341` marcadores de `Tamriel` têm distância mediana ao vizinho mais próximo de `143,7 m` (`27,2 s` correndo), mas **não seguem Poisson homogêneo** ($R = 1,0$): exibem $R = 1,2291$ e função de Ripley $L(100\text{ m}) - r = -39,8\text{ m}$, comprovando repulsão deliberada em curta distância, combinada a trechos de quietude `P90` de `88–105 s` ao longo das estradas.
2. **Por que é útil:** Mostra que sortear POIs aleatoriamente gera aglomerados ruidosos e desertos acidentais.
3. **Hipótese de design associada:** Distribuição tipo * Poisson-disk* com raio mínimo de exclusão (`110–160 m`) ao longo dos corredores viários, intercalada intencionalmente com vales contemplativos de `80–120 s`, maximiza curiosidade sem fadiga de parque temático.
4. **Aplicação original na AGI:** Validador espacial offline que audita $R$ e $L(r)-r$ sobre os POIs de *The Northern Valley*, exigindo reservas explícitas de quietude atmosférica.
5. **Sistema da AGI beneficiado:** Validador offline de World Design / `AGI Forge`.
6. **Como validar:** Telemetria de desvios espontâneos de rota (*detour rate*) e questionário IEQ em playtests humanos.
7. **Risco de interpretação incorreta:** Forçar um estímulo mecânico rígido a cada 30 segundos em todo lugar, destruindo a melancolia nórdica do universo.

---

### D03 — Level Design & Anatomia de Interiores Habitados (`1,3–2,3 obj/m²` e `36–48%` Físicos)
1. **Observado em Skyrim:** Sobre a área real de piso `NAVM`: **Casas comuns** possuem mediana de **`225` objetos visíveis** em `116,7 m²` (`1,77 obj/m²`, `40,2%` manipuláveis); **Tavernas** possuem **`334,5` objetos** em `272,0 m²` (`1,31 obj/m²`, `44,8%` manipuláveis); **Ferreiros/Lojas** têm `278–351` objetos (`1,83–1,88 obj/m²`). Em `4.775` pratos/tigelas medidos via `cKDTree`, a distância 3D mediana até comida/bebida é de apenas **`0,87 m`** (`52,3%` a $\le 1,0\text{ m}$), e `BasicTankard01` aparece `4.642` vezes.
2. **Por que é útil:** Quantifica pela primeira vez a receita exata de "lugar habitado": paredes limpas somadas a aglomerados densos de micro-objetos fisicamente tangíveis nas superfícies funcionais.
3. **Hipótese de design associada:** A percepção de habitação depende da **variância local** (clusters densos a `< 1,0 m` em mesas, lareiras e bancadas contra circulação livre no centro) e não de espalhamento uniforme.
4. **Aplicação original na AGI:** Regras declarativas de *cluster* funcional offline no `AGI Forge` (mesa de refeição, bancada de artesão, canto de vigília) usando nosso catálogo próprio de utensílios nórdicos em `glTF/GLB`.
5. **Sistema da AGI beneficiado:** `agi_village`, `SceneManifest` e `AGI Forge` (`RES-09`).
6. **Como validar:** Inspeção visual cega comparando cenas com mesma contagem de objetos em distribuição uniforme vs. agrupamento causal `< 1,0 m`.
7. **Risco de interpretação incorreta:** Poluir rotas de passagem de `CharacterController` e câmera em 3ª pessoa com objetos pequenos no piso.

---

### D04 — Física Interativa & Telecinese (`~33.700` Objetos Domésticos + Sleeping por Ilhas)
1. **Observado em Skyrim:** Entre `858.932` `REFR`s em `official-dlc`, mais de `70.000` itens (`MISC`, `WEAP`, `ARMO`, `ALCH`, `BOOK`, `INGR`) são corpos rígidos manipuláveis, permitindo tocar e mover quase qualquer objeto em mesas e estantes.
2. **Por que é útil:** Valida diretamente a prioridade #6 do nosso RPG e sinergiza nativamente com o `agi::physics` (`v0.5.1` *island sleeping* + `DynamicAabbTree` dual) e `agi::arcana` (`v0.6.0` telecinese por mola amortecida e campos gravitacionais locais!).
3. **Hipótese de design associada:** Tornar `35%–45%` dos objetos de interior corpos rígidos adormecidos (*sleeping*) entrega resposta física imediata à mão, combate e magia (`ArcanaWorld`, incluindo queda inercial real sob a *Espada de Anulação*!) com custo próximo de zero quando em repouso.
4. **Aplicação original na AGI:** Preservar 100% a arquitetura atual do `PhysicsWorld` (`120 Hz` SI solver + *sleeping* por ilhas, onde corpos adormecidos geram zero trabalho de broadphase/solver conforme demonstrado em `v0.5.1`), calibrando massas **fisicamente reais em quilogramas** (eliminando espadas de `27 u.` e panelas desproporcionais).
5. **Sistema da AGI beneficiado:** `agi::physics`, `agi::arcana` e `agi::assets` (metadados de massa/material).
6. **Como validar:** Stress test no `agi_benchmarks` com `350` corpos adormecidos em uma taverna + pulso gravitacional/telecinético local medindo tempo de despertar e retorno ao sono (`< 80 µs` em repouso).
7. **Risco de interpretação incorreta:** Instanciar objetos com interpenetração inicial no manifesto de cena, causando impulsos de separação no carregamento (*Havok settle bug*). Um verificador estático de penetração AABB/OBB em tempo de exportação elimina esse defeito.

---

### D05 — Arquitetura Modular & `AGI Forge` (Grades `256/512 GU` e `76–94%` de Alinhamento Ortogonal)
1. **Observado em Skyrim:** Os principais kits (`nordic`, `dwemer`, `farmhouse`, `whiterun`, `solitude`, `windhelm`, `riften`, `imp`) operam com `80–350` peças por família sobre pegadas múltiplas de `3,66 m` (`256 GU`) e `7,32 m` (`512 GU`), alto alinhamento ortogonal em masmorras estruturais e famílias dedicadas de *Glue/Transição*, *Plataformas* e *Cascas Orgânicas* (`caves`). Porém, as 4 capitais menores reciclam o kit rural `farmhouse`, enfraquecendo sua identidade.
2. **Por que é útil:** Demonstra como uma equipe enxuta constrói centenas de interiores variados sem *Warehouse Cells*, ao mesmo tempo em que alerta contra reciclar kits rurais em capitais regionais.
3. **Hipótese de design associada:** Validar kits em graybox pelos testes métricos de *Loopback*, *Stack* (espessura real de laje) e *Gap* antes do detalhamento artístico elimina retrabalho de colisão e câmera.
4. **Aplicação original na AGI:** Definir nossa grade métrica nativa em metros exatos (ex.: módulo base de `2,0 m` e `4,0 m`, pé-direito livre $\ge 3,0\text{ m}$ compatível com `CharacterCamera` em 3ª pessoa) e automatizar os testes de *Loopback/Stack/Gap* + vedação contra *light leaking* (`RES-04`) no futuro `AGI Forge`.
5. **Sistema da AGI beneficiado:** `AGI Forge` (`RES-09`) e pipeline `GltfAsset`.
6. **Como validar:** Construção automatizada de circuitos fechados de 2 andares em teste de integração sem frestas geométricas nem travamento da cápsula varrida (`CharacterController`).
7. **Risco de interpretação incorreta:** Rigidez ortogonal excessiva em vilarejos orgânicos; usar *Platform Kits* e rotação livre em rochas/vegetação para quebrar a grade.

---

### D06 — Dungeon Design (Ciclos Multi-Célula e Retorno Rápido em `36%–50%` das Ruínas)
1. **Observado em Skyrim:** Nas `168` localizações `LocTypeDungeon` com interiores dedicados, cavernas naturais pequenas têm mediana de `1` célula (`727 m²`, `6` atores), Criptas Nórdicas têm `2` células (`4.627 m²`, `33` atores, `35,9%` com ciclo multi-célula ou dupla saída) e Ruínas Dwemer têm `3` células (`12.378 m²`, `53,5` atores, `50,0%` com ciclo/dupla saída).
2. **Por que é útil:** Explica por que explorar uma masmorra em Skyrim raramente exige caminhar passivamente de volta por salas vazias (*backtracking* morto).
3. **Hipótese de design associada:** Conectar o clímax da masmorra à entrada (via desnível unidirecional, porta trancada por dentro ou segunda saída panorâmica no relevo) preserva o ritmo pós-recompensa.
4. **Aplicação original na AGI:** Grafo topológico obrigatório em masmorras médias/grandes com atalho físico ou gravitacional/arcano (`ArcanaWorld`) no retorno, substituindo tochas acesas incoerentes em ruínas lacradas por fendas zenitais, fungos bioluminescentes ou iluminação portada pelo jogador.
5. **Sistema da AGI beneficiado:** Level Design de Dungeons (*First Playable* `v0.7.x` e além).
6. **Como validar:** Medição da razão tempo-pós-chefe / tempo-até-chefe (`meta < 15%`) em playtest.
7. **Risco de interpretação incorreta:** Tornar o atalho final tão padronizado e óbvio visualmente na primeira sala que estrague a surpresa espacial.

---

### D07 — Asset Pipeline, PBR & Compressão (`608` Triângulos Medianos, `0` BC7 e `3,15 GiB` Duplicados!)
1. **Observado em Skyrim:** Malhas `.nif` principais possuem mediana enxuta de **`608` triângulos** (`P90 = 2.670`). Em contrapartida, nos `32.007` arquivos `.dds` dos BSAs base (`15,95 GiB` descomprimidos), **nenhum arquivo usa BC7** (`54,7%` BC3, `31,4%` RGBA8 totalmente descomprimido e `12,8%` BC1), e **`13.699` arquivos são duplicatas binárias idênticas por SHA-256**, desperdiçando **`3,15 GiB`**!
2. **Por que é útil:** Revela onde Skyrim foi extremamente eficiente (geometria contida e alto reúso de trim/tile textures, com Gini = `0,72+`) e onde desperdiçou gigabytes por falta de empacotamento *content-addressed* e compressão moderna BC7/BC5.
3. **Hipótese de design associada:** Combinar empacotamento *content-addressed* por SHA-256 (estendendo o conceito já existente no `AssetCache` da AGI Engine!) com compressão `BC7` (albedo/cor) + `BC5` (normais) + `BC4` (máscaras escalares) reduz o armazenamento em disco e VRAM em `40%–60%` para qualidade visual superior.
4. **Aplicação original na AGI:** No futuro *AGI Compression Lab*, proibir texturas RGBA8 descomprimidas fora de LUTs minúsculas, deduplicar todo sub-recurso por hash criptográfico no *cook* offline e gerar variação de material por semente de instância + máscaras climáticas em shader PBR.
5. **Sistema da AGI beneficiado:** `agi::assets`, `agi::renderer` (D3D12) e futuro *AGI Compression Lab*.
6. **Como validar:** Gate automático de build verificando `0 bytes` duplicados por SHA-256 e orçamento de VRAM na RX 7700 XT (`12 GB`).
7. **Risco de interpretação incorreta:** Comprimir mapas de normais em BC1/BC3 (causando artefatos em bloco em superfícies metálicas/úmidas); usar sempre `BC5` de 2 canais reconstruindo $Z$ no shader.

---

### D08 — Iluminação, Clima & Paisagem Sonora (`4` Sombras Máx., Contraste Quente/Frio e Vento `0°`)
1. **Observado em Skyrim:** Interiores acolhedores (Tavernas/Casas) concentram luzes com índice de calor cromático positivo (laranja/âmbar) e mediana de apenas `1–2` luzes projetoras de sombra por célula (`P90 ≤ 4`, refletindo o limite duro do forward renderer de Skyrim), contra índice mais frio e neblina curta em cavernas/criptas. Nos `108` registros `WTHR`, `100%` fixam direção de vento em `0,0°–0,1°`. No áudio, `75.408` `.fuz` (`1,68 GiB`) e `6.198` sons `.wav`/`.xwm` (`1,43 GiB`) sustentam a atmosfera com pegada modesta frente aos `15,95 GiB` de texturas.
2. **Por que é útil:** Demonstra o poder emocional do contraste térmico-luminoso (*Prospect-Refuge*: exterior frio azulado vs. interior âmbar acolhedor) e o altíssimo retorno imersivo por gigabyte investido em áudio ambiental.
3. **Hipótese de design associada:** Superar o vento estático unidirecional e o limite de 4 sombras — preservando intencionalmente o contraste cromático entre nevasca externa e refúgio interno — fortalece drasticamente a atmosfera nórdica (`RES-04`, `RES-05`, `RES-06`).
4. **Aplicação original na AGI:** Acoplar direção/força do vento a um campo vetorial regional em `AGI Weather`, integrar oclusão acústica por portais/geometria (`RES-06`) e manter sombras estáveis e luz indireta controlada sem exigir Ray Tracing obrigatório.
5. **Sistema da AGI beneficiado:** `agi::renderer`, `AGI Radiance` (`RES-04`), `AGI Weather` (`RES-05`) e `AGI Resonance` (`RES-06`).
6. **Como validar:** Capturas comparativas e telemetria GPU P50/P95 na RX 7700 XT + teste de legibilidade furtiva (`< 10%` divergência Low vs. Ultra).
7. **Risco de interpretação incorreta:** Iluminar excessivamente todos os cantos só porque o motor moderno suporta muitas luzes, destruindo a penumbra dramática que dá profundidade aos interiores.

---

### D09 — Vegetação, População, Radiant AI, Economia e Missões (`57,1%` Urbano, `26%` PACK Agendados, `95,8%` Quebra de Massa)
1. **Observado em Skyrim:**
   - **Vegetação:** `46` `.nif` de árvores `TREE` geram `45.287` instâncias em `Tamriel` (`~984` instâncias/malha) usando variação contínua de escala (`0,5x–2,2x`) e rotação `Z`.
   - **Demografia & IA:** `57,08%` dos NPCs nomeados únicos do continente concentram-se nas 9 capitais; `20,61%` não possuem casa/cama identificável; `5.961` pacotes `PACK` no jogo base (`26,0%` agendados por hora) bastam para criar um ciclo visível de sono (00h–07h), trabalho/comércio (08h–19h) e taverna/lazer (19h–23h).
   - **Economia & Missões:** `95,8%` das `1.313` receitas `COBJ` violam conservação de massa; `fBarterMax = 3,3` / `fBarterMin = 2,0` impedem comércio regional; e de `1.811` `QUST` em `Skyrim.esm`, `546` são contêineres técnicos invisíveis e `1.170` envolvem estruturas repetíveis/radiantes desconectadas do estado econômico.
   - **Animações:** `7.699` arquivos `.hkx` ocupam apenas **`103 MiB`** descomprimidos (`35,7%` combate/magia, `8,2%` locomoção, `5,7%` social/descanso, `2,7%` estações de trabalho) + `569` morphs faciais `.tri` (`37 MiB`).
2. **Por que é útil:** Confirma que um repertório enxuto de animações de atividades cotidianas (`~640` clipes sociais + trabalho ocupando `< 20 MiB`!) combinado a rotinas horárias claras produz a sensação de sociedade viva sem mocap cinematográfico hipercomplexo — enquanto expõe exatamente onde modernizar: demografia rural realista, conservação física de massa, memória local não-onisciente e missões causais.
3. **Hipótese de design associada:** Alinhar `pace-matching` de velocidade NPC–jogador, conservar massa física em quilogramas nas receitas, dar leito/abrigo real aos habitantes de cada vila e acoplar oportunidades de missão a perturbações reais de rota/estoque gera plausibilidade sistêmica superior com baixo custo de CPU.
4. **Aplicação original na AGI:** Implementar nas fases `v0.6.4`–`v0.9.x` o modelo de conhecimento local sem onisciência global (já previsto em `GAME_DESIGN.md` Seção 6.1), IA híbrida auditável com LOD sistêmico fora da bolha ativa e repertório focado em gestos reconhecíveis de trabalho/convívio + expressividade facial contextual.
5. **Sistema da AGI beneficiado:** `AGI Cognitive`, `AGI Economy`, `AGI Quest` e `AGI Animation`.
6. **Como validar:** Simulação determinística acelerada de 365 dias verificando estabilidade econômica, zero NPCs desabrigados acidentais e zero propagação telepática de crimes sem testemunhas.
7. **Risco de interpretação incorreta:** Super-simular micro-necessidades sem invariantes morais estritos (repetindo o colapso emergente do protótipo de *Oblivion*).

---

## 2. Referências Quantitativas para Planejamento de Produção de Conteúdo (Seção 30)

As faixas abaixo sintetizam os percentis empíricos medidos pelo **World Archaeologist v0.1** como **referências analíticas** (não metas engessadas) para orientar artistas, especificações técnicas e validadores offline:

| Categoria / Domínio | Medição Empírica em Skyrim SE (`P10` · **Mediana** · `P90`) | Faixa Analítica de Referência para o Mundo Original (AGI) |
| :--- | :--- | :--- |
| **Cabana Simples** | `88` · **`94`** · `174` objetos (`~102 m²`; `1,91 obj/m²`; `28,7%` manipuláveis) | `80–160` objetos visíveis (`45–90 m²`; `25%–35%` utensílios físicos sleeping) |
| **Casa Comum** | `110` · **`225`** · `726` objetos (`116,7 m²`; `1,77 obj/m²`; `40,2%` manipuláveis) | `150–320` objetos visíveis (`80–150 m²`; `35%–45%` manipuláveis em mesas/prateleiras) |
| **Taverna / Estalagem** | `204` · **`334,5`** · `672` objetos (`272,0 m²`; `1,31 obj/m²`; `44,8%` manipuláveis) | `260–500` objetos visíveis (`200–350 m²`; lareira central + clusters de refeição a `< 1,0 m`) |
| **Ferreiro / Oficina** | `271` · **`351`** · `492` objetos (`189,6 m²`; `1,88 obj/m²`; `36,0%` manipuláveis) | `220–380` objetos visíveis + estação externa coberta e ferramentas a `< 2,5 m` |
| **Loja / Alquimista** | `130–189` · **`278–304`** · `573–585` objetos (`143–167 m²`; `1,83–2,29 obj/m²`) | `200–360` objetos visíveis com estoque físico coerente com o inventário comercial |
| **Mansão / Sede Nobre** | `176` · **`661`** · `1.087` objetos (`340,7 m²`; `1,92 obj/m²`; `37,8%` manipuláveis) | `400–750` objetos visíveis distribuídos em 2–3 pavimentos integrados ao streaming |
| **Masmorra Pequena (Caverna)** | Área `NAVM` mediana **`727 m²`**, `1` célula, `6` atores, `10` contêineres | `600–1.200 m²` navegáveis, `5–12` oponentes, `1` vinheta narrativa ambiental muda |
| **Masmorra Média/Grande (Ruína)** | Área `NAVM` mediana **`4.627–12.378 m²`**, `2–3` zonas, `33–54` atores | `2.500–8.000 m²` navegáveis com retorno/atalho físico ou arcano garantido |
| **Peças por Kit Arquitetônico** | `65–340` peças distintas por família principal (`40–120x` reúso médio) | `45–90` peças estruturais/Glue validadas por kit regional + `3–5x` variação PBR |
| **Fontes de Luz em Interiores** | Mediana `5–14` luzes (`1,3–5,5 luzes / 100 m²`; `1–2` com sombra ativa) | `2–5` emissores diegéticos reais por `100 m²` (fogo, óleo, frestas solares, runas) |
| **Reúso de Vegetação de Dossel** | `46` `.nif` (`21` espécies base) $\rightarrow$ `45.287` instâncias (`~984x` por `.nif`) | `12–24` malhas botânicas por bioma multiplicadas por escala/rotação/vento/neve |
| **Proporção de Armazenamento** | Texturas `72,7%`, Áudio/Vozes `15,2%`, Geometria `.nif` `10,1%`, Animações `0,5%` | Orçamento enxuto com deduplicação SHA-256 + `BC7/BC5`, investindo pesado em som e variedade comportamental (que custam `< 2%` do disco!). |
