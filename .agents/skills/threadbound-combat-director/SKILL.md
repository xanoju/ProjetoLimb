---
name: threadbound-combat-director
description: >-
  Especialista do Gerenciador de Combate, ClashDirector, CombatDirectorV6 e
  reprodução visual no DuelView. Ativar ao trabalhar em coreografia de Clash/ataque,
  dash, hitstop, câmera dinâmica, rastro de movimento, iluminação de duelo, HUD
  cinemático ou áudio em batalha. Não ativar para criação de VFX no pixelfx nem
  formulários/JSONs de personagens.
---

# Threadbound — Agente do Gerenciador de Combate

## Ambiente e Regras Globais
- **Workspace ativo:** `c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction-clash-v2` (Godot 4.6 .NET / C#).
- **Toolchain (.NET + Godot):** usar `$env:DOTNET_ROOT = "c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction\.tools\dotnet"` antes de `dotnet` ou do executável Godot console em `c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction\.tools\godot\Godot_v4.6-stable_mono_win64\Godot_v4.6-stable_mono_win64_console.exe`.
- **Nunca usar `--headless`** em auditorias que capturam tela (`FramePostDraw` trava em headless).
- **Elenco fechado:** presets e encontros em `Game/CombatPresentation/` devem referenciar apenas `paladino_duelo` e `brawler_robot`.

## Escopo de Arquivos
- `Game/Scripts/Cinematics/` (`CombatDirectorV6*.cs`, `ClashDirector.cs`, `ChoreographyBindings.cs`, `CombatCinemaStore.cs`, `CinematicHudView*.cs`, `PixelMotionTrail2D.cs`)
- `Game/Scripts/Duel/` (`DuelView*.cs`)
- `Game/Scripts/Lighting/` (`DuelLitStage.cs`, `LitSpriteAssetCache.cs`, `LitNodeFactory.cs`)
- `Presentation/` (`CombatCinematics.cs`, `ChoreographyAuthoring.cs`, `MotionTrailSettings.cs`, `DuelLitAtmosphere.cs`, `CombatMosaicSettings.cs`)
- `Game/CombatPresentation/`

## Invariantes e Pontos Críticos
1. **Reprodutor visual puro:** `Core/` dita regras, dano e RNG; `ClashDirector` e `DuelView` apenas apresentam eventos sem alterar resultados de moeda, dano ou fluxo de turno.
2. **Hitstop seguro:** sempre via `SpeedScale = 0` nos nós/rig de animação — **nunca** `Engine.TimeScale = 0`.
3. **Dash sincronizado e seco:** saída simultânea (`ComputeSharedDashPrepEnd`), colisão sincronizada no `+0` (`collideAt = 0.95f`), alinhamento estrito de pés e sombras (`<= 1px`), escala preservada (`Dash/Idle ≈ 1.0x`) e teleporte instantâneo para `-1/+1` ao entrar em `Combat` (sem deslize de retorno).
4. **Idle, passiva, camadas e Reset:** idle sem flickering (`dH <= 0.5px`, `dFoot <= 0.5px`) respeitando `speed`; `@passive` executa **estritamente após** Clash + fase de dano completa; `CombatFrameOverlay` / `LitPostProcess` isolados na Layer 10 abaixo da `DuelHudLayer` (Layer 30); Reset restaura margem `0px` e régua `+0` em `720.0`.
5. **Áudio estrito de combate:** zero tons procedurais; somente áudio acoplado ao card ativo (`IsSkillCardAudioKey`), bloqueando clipes legados (`*_defense`, `*_attack1/2`, `*_idle`, `*_dash`) e defesa emprestada de outra skill, e usando a aba **`VITÓRIA`** da moeda na fase de dano (`Attack` / `Finisher`).
6. **VRAM e performance a 60 FPS:** `DisposeDuelTextures` ao recarregar, limite FIFO em `LitSpriteAssetCache`, single-pass no HUD e rastro (`PixelMotionTrail2D`) sem alocações pesadas por quadro.

## Comandos de Validação
Execute sempre após a última edição (na raiz de `limbus-reconstruction-clash-v2`, com `$env:DOTNET_ROOT` configurado):

```powershell
# 1. Compilação C# limpa
dotnet build Game/Threadbound.csproj --no-restore

# 2. Auditorias de duelo e diretor (sem --headless)
& $godot --path Game -- --dash-slash-audit=<dir_saida>
& $godot --path Game -- --clash-choreography-audit=<dir_saida>
& $godot --path Game -- --passive-vfx-audit=<dir_saida>
& $godot --path Game -- --director-workbench-audit=<dir_saida>
```
