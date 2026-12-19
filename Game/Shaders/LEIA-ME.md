# Filtros de Placa de Vídeo / Shaders (`Game/Shaders/`)

## Para que serve (explicação simples)
Contém os **6 programas de GPU** (`canvas_item`) que desenham efeitos rápidos diretamente na placa de vídeo: molduras/mosaico do Clash, vento direcional em 2 fases, filtros de estilo IAPunk, aura espiral, céu/luz de arena e ondas de choque.

## Shaders desta pasta
1. **`CombatFrameOverlay.gdshader`** — Lê `SCREEN_TEXTURE` com blur de 5 taps e recorta faixas superior/inferior inclináveis (`top_slope` / `bottom_slope`) em múltiplos estilos (`Limbus`, `Glass/Prism`, `SpeedBeams`, `CinematicImpact`, `PureBlur`), com *early-out* no centro limpo. Controlado por `CombatFrameOverlay.cs` (Layer 10).
2. **`BattleDirectionalWind.gdshader`** — Renderiza os **17 estilos procedurais de vento direcional / Clash Burst em 2 fases** definidos em `Presentation/BattleWindLibrary.cs` e `Game/Resources/Vfx/BattleWindPresets/` (vento lateral → efeito central no Clash).
3. **`IAPunkStyleFilter.gdshader`** — Aplica filtros de estilo industrial IAPunk (contorno, saturação, contraste, envelhecimento) usados por `ArtStudio/ArtFilterShader.cs` e `MapParallaxStudio`.
4. **`RisingSpiralAura.gdshader`** — Anima a aura espiral que sobe ao redor do personagem usando a cor-base definida em `CharacterThemeColor.cs` (`RisingSpiralAuraRenderer.cs`).
5. **`ArenaSkyLight.gdshader`** — Céu e gradiente atmosférico dinâmico usado nos presets de clima do `MapParallaxStudio` e na arena de duelo.
6. **`ShockwaveRing.gdshader`** — Anel expansivo radial controlado por `progress` (`0 → 1`), utilizado por `CollisionVfxFactory.AddShockwaveRing`.

## Regras de ouro (não quebrar)
- Os overlays cinematográficos e de vento devem operar na **Layer 10** (estritamente abaixo da `DuelHudLayer` na **Layer 30**) para nunca borrar botões ou cartas.
- Preservar o *early-out* central em `CombatFrameOverlay.gdshader` para manter 60 FPS estáveis.
- Caminhos `res://Shaders/...` são carregados diretamente pelos scripts C# em `Cinematics/`, `ArtStudio/`, `VfxStudio/` e `MapParallaxStudio/`.
