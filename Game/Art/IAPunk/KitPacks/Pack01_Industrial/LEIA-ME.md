# Pack01_Industrial — Kit Modular de Sprites & Arenas 2D (65% / 25% / 10%)

Conjunto de **10 imagens 2D (`1376×768`)** geradas no estilo oficial **IAPunk Industrial Ink-Comic** e aprovadas pelo Agente de Direção de Arte (`threadbound-art-director`).

## Divisão das Imagens

### 1. Folhas de Sprites Modulares e Desmontáveis (`01` a `07`)
Todas têm fundo branco limpo (`#FFFFFF`) e espaçamento largo para separar peça por peça dentro do estúdio **Sprites & HUD (SAM)** usando **SAM 3.1** (com `Separar todas as instâncias` marcado):

1. `01_kit_vehicles_cars.png` — 4 veículos 2D laterais (caminhonete osso/ciano, cupê amarelo/magenta, van coral/creme, utilitário oliva). Prompt sugerido no SAM 3.1: `truck`, `car`, `van`.
2. `02_kit_buildings_industrial.png` — 4 prédios industriais frontais (galpão, fábrica, torre de oficina, depósito). Prompt sugerido: `hangar`, `building`, `tower`.
3. `03_kit_houses_shacks.png` — 4 casas/abrigos modulares (contêiner empilhado, casa coral/creme, guarita de perigo, módulo magenta). Prompt sugerido: `container house`, `house`, `guardhouse`.
4. `04_kit_trees_props_street.png` — 8 objetos de cenário/rua (2 pinheiros estilizados, poste de luz, caixa chanfrada, tambores, barreira de perigo, caixa elétrica, tubulação). Prompt sugerido: `pine tree`, `streetlamp`, `crate`, `oil drum`, `barrier`, `pipe`.
5. `05_kit_modular_borders_corners.png` — Kit desmontável de bordas e HUD (4 cantos `L`, 4 barras retas, 2 fechos, 2 grades laterais, 2 placas chanfradas de perigo, 2 moedas dentadas). Prompt sugerido: `corner bracket`, `horizontal bar`, `metal plate`, `coin`, `vent`.
6. `06_kit_gantries_frames_trusses.png` — Estruturas de aço reutilizáveis tanto em mapas quanto como bordas/arcos de HUD. Prompt sugerido: `truss beam`, `steel pillar`, `doorway arch`, `pipes`.
7. `07_kit_floor_platforms_curbs.png` — 4 faixas horizontais de piso 2D (deck metálico, asfalto industrial, calçada chanfrada e calha escura de primeiro plano para os 10% inferiores). Prompt sugerido: `metal platform`, `street floor`, `sidewalk`, `dark steel curb`.

> **Dica rápida no editor:** Como essas 7 folhas usam fundo branco sólido (não transparente), use **Rodar SAM 3.1** ou **SAM Caixa** na aba *1. Recortar Peças* — ele já remove o fundo branco e salva cada peça recortada com transparência direta na `KitLibrary`!

### 2. Arenas 2D Completas na Regra `65% / 25% / 10%` (`08` a `10`)
- **65% superiores:** céu, casas, prédios, veículos estacionados, árvores e pontes metálicas.
- **25% centrais (faixa de luta):** pista/deck plano, limpo e sem obstáculos para o duelo 2D.
- **10% inferiores:** borda/calha metálica escura reservada para encaixar sprites de primeiro plano ou HUD no futuro.

Arquivos:
- `08_arena_industrial_street_65_25_10.png`
- `09_arena_freight_depot_65_25_10.png`
- `10_arena_skyline_overpass_65_25_10.png`
