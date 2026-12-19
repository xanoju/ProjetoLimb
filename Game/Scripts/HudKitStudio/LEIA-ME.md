# HudKitStudio — Estúdio de Sprites (SAM 3.1) & Montagem de HUD / Frames

## Para qualquer pessoa (explicação simples)
Esta é a oficina onde você **desmonta uma imagem** (como `placas.png`, cartas, prédios ou árvores) em pedaços reutilizáveis e **remonta molduras, placas e ícones de interface**, ajustando desgaste, contorno e cores por sliders no estilo IAPunk.

## Para programadores (o que cada arquivo faz)
- `HudKitStudioView.cs`: tela principal com duas abas:
  - **Aba 1 (Recortar Peças):** carrega PNGs, executa fatiamento automático de ilhas (`AutoSliceIslands`), corte retangular manual ou segmentação multi-instância via **SAM 3.1** (`ArtKitStore.RunSam31Async`), salvando tudo em `Game/Art/IAPunk/KitLibrary/`.
  - **Aba 2 (Montar HUD / Frames):** monta camadas de peças recortadas + camadas procedurais (`svg`, `gradient_shape`, `pixel_grid`), aplica filtros por peça ou no frame inteiro (`ArtFilterPanel`) com validação ao vivo do Agente de Arte e exporta PNG + `.hud.json` com metadados 9-slice.
- `HudKitStudioView.Audit.cs`: auditoria automatizada (`--hud-kit-studio-audit=<dir>`) que testa fatiamento de `placas.png`, SVG, pixel grid, preset `hud_envelhecido`, compliance e exportação PNG.
- `GameApp.HudKitStudio.cs`: integra a entrada do menu principal com restauração segura de janela/escala.
