# Extensões do Godot / Addons (`Game/addons/`)

## Para que serve (explicação simples)
Guarda os plugins externos usados como motor base para duas áreas do jogo: gerar efeitos especiais em pixel art por código (`pixelfx`), iluminar personagens 2D com sombras e brilho (`lit`), e conectar ferramentas de editor (`godot_mcp`).

## Como a programação funciona aqui
1. **`pixelfx/`** (GDScript puro):
   - Motor procedural de VFX: `core/` (20 arquivos, buffer duplo `color` sólido + `light` aditivo em `PackedInt32Array`, PRNG por `seed` em `rng.gd`), `fx/` (285 efeitos em 24 categorias + `registry.gd` + `categories.gd`), `bake/baker.gd` e nós `nodes/pixel_fx_2d.gd` / `pixel_fx_act_2d.gd`.
   - Embora não esteja listado como plugin de editor em `project.godot`, é carregado em runtime pelo `PixelFxBridge.cs` (`VfxStudio`) e por `DuelView.SlashWipe.cs` via `GD.Load<GDScript>("res://addons/pixelfx/...")`.
2. **`lit/`** (habilitado em `project.godot`):
   - Nós GDScript de iluminação 2D (`LitSprite2D`, `LitPoint/Line/Spot/DirectionalLight2D`, `LitCanvasModulate` e `LitPostStack`), conectados ao C# pelo `LitNodeFactory.cs` (`Scripts/Lighting/`).
3. **`godot_mcp/`** (habilitado em `project.godot`):
   - Ponte de automação e inspeção do editor Godot.

## Arquivos principais
- `pixelfx/fx/registry.gd`, `pixelfx/bake/baker.gd`, `pixelfx/nodes/pixel_fx_2d.gd`
- `lit/nodes/` (controlados por `Game/Scripts/Lighting/LitNodeFactory.cs`)

## Regras de ouro (não quebrar)
- **Não renomear `addons/pixelfx/`**: existem 279 referências `res://addons/pixelfx` no registro e nas pontes C#.
- **Determinismo no `pixelfx`:** nunca usar `randf()`/`randi()` sem `seed` e sempre respeitar os dois buffers (`color` + `light`).
- Tratar `addons/` como código de infraestrutura compartilhada — mantenha modificações de jogo nos scripts em `Game/Scripts/`.
