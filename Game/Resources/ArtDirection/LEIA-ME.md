# Direção de Arte — Presets e Regras IAPunk

Esta pasta guarda a **verdade única de estilo** (`iapunk_style_presets.json`) compartilhada entre:

1. O agente de direção de arte (`.agents/skills/threadbound-art-director/SKILL.md`);
2. O estúdio **Sprites & HUD (SAM)** (`Game/Scripts/HudKitStudio/`);
3. O estúdio **Mapas Parallax** (`Game/Scripts/MapParallaxStudio/`);
4. O shader não-destrutivo `Game/Shaders/IAPunkStyleFilter.gdshader`.

## O que tem dentro do `iapunk_style_presets.json`

- **Paleta oficial (`palette`):** os 12 tons industriais alinhados com `IAPunkTheme.cs` e as 11 artes de referência.
- **Faixas recomendadas (`guardrails`):** limites mínimo e máximo para cada slider em 6 contextos (`hud_frame`, `hud_aged`, `icon_coin`, `map_far_bg`, `map_midground`, `map_foreground`). Quando um slider sai dessa faixa na interface, o painel exibe aviso imediato de consistência.
- **Presets de 1 clique (`presets`):** combinações prontas de contorno, envelhecimento, saturação, contraste, temperatura, posterização e meio-tom.
