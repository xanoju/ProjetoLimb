# Direção de Combate e Editores de Cena (`Game/Scripts/Cinematics/`)

## Para que serve (explicação simples)
É a "sala de direção" das batalhas: concentra tanto os efeitos cinematográficos durante a luta (pausa dramática no impacto, tremor de tela, barras diagonais nos cantos, Cut-in Cinematográfico do vencedor, aura espiral, contra-ações de reação, rastro de movimento e VFX dentro do sprite) quanto os editores visuais (`CombatDirectorV6` e `CombatManagerView`) que permitem coreografar cenas, câmera e presets.

## Como a programação funciona aqui
1. **Execução na luta (`ClashDirector.cs`):** consome a `ClashTimeline` do `Core`, controla o `CombatFrameOverlay` (Layer 10), hitstop, screen shake, zoom punch, knockback, contra-ações das passivas reativas (`DestroyOpponentCoin`) e a fila visual de `@passive`.
2. **Efeitos visuais em cena:** `CutInBandRenderer.cs` desenha a faixa de **Cut-in Cinematográfico** do vencedor; `RisingSpiralAuraRenderer.cs` renderiza a aura espiral na cor tema do personagem; `CinematicScreenEffects.cs` centraliza efeitos de tela; `FrameVfxDrawing.cs` desenha VFX embutidos nos frames (normal/aditivo, atrás/na frente) usando cache com TTL de `0,5s`; `PixelMotionTrail2D.cs` gera rastros determinísticos sem alocar por frame; `CollisionVfxFactory.cs` permanece legado desligado (`EnableProceduralCollisionVfx = false`).
3. **HUD cinematográfico:** `CinematicHudView.cs`, `CinematicHudView.IAPunk.cs`, `CinematicHudView.Reference.cs` e `CombatManagerView.CinematicHud.cs`.
4. **Editores e persistência:** `CombatDirectorV6*.cs` (timeline, câmera, receitas e vínculo com `CharacterStudio`), `CombatManagerView*.cs` (arena, câmera, mosaico e HUD), `ChoreographyBindings.cs` (injeta receitas no duelo) e `CombatCinemaStore.cs` (lê/grava `CombatPresentation/` com backup).

## Arquivos principais
- `ClashDirector.cs`, `CombatFrameOverlay.cs`, `CutInBandRenderer.cs`, `RisingSpiralAuraRenderer.cs`, `CinematicScreenEffects.cs`, `FrameVfxDrawing.cs`, `PixelMotionTrail2D.cs`.
- `CinematicHudView.cs`, `CinematicHudView.IAPunk.cs`, `CinematicHudView.Reference.cs`, `CombatManagerView.CinematicHud.cs`.
- `CombatDirectorV6.cs`, `CombatManagerView.cs`, `ChoreographyBindings.cs`, `CombatCinemaStore.cs`.

## Regras de ouro (não quebrar)
- **Hitstop sempre via `SpeedScale = 0`:** **nunca** congelar o jogo com `Engine.TimeScale = 0`.
- **`EnableProceduralCollisionVfx = false`:** colisão amarela só dispara em pontos `contacts.offense` explícitos e VFX por frame.
- **Camadas e Reset:** `CombatFrameOverlay` opera na Layer 10 (abaixo da HUD Layer 30) e o Reset retorna margem para `0px` e régua `+0` para `720.0`.
- **Vínculo externo de build:** `Tools/CinematicTests/CinematicTests.csproj` compila diretamente `CombatCinemaStore.cs`, `DuelExpeditionStore.cs` e `ChoreographyBindings.cs`.
