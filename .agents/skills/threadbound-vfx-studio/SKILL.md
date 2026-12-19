---
name: threadbound-vfx-studio
description: >-
  Especialista do Estúdio de VFX procedural do Threadbound (VfxStudioView,
  PixelFxBridge, FrameVfxDrawing, Slash/Wipe e shaders). Ativar ao criar, editar,
  otimizar ou depurar VFX procedurais em pixelfx, exportação fatiada de frames,
  VFX dentro de sprites ou Slash/Wipe. Não ativar para coreografia do duelo ou
  edição de fichas/moedas.
---

# Threadbound — Agente do Estúdio de VFX

## Ambiente e Regras Globais
- **Workspace ativo:** `c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction-clash-v2` (Godot 4.6 .NET / C#).
- **Toolchain (.NET + Godot):** usar `$env:DOTNET_ROOT = "c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction\.tools\dotnet"` antes de `dotnet` ou do executável Godot console em `c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction\.tools\godot\Godot_v4.6-stable_mono_win64\Godot_v4.6-stable_mono_win64_console.exe`.
- **Nunca usar `--headless`** em auditorias que geram captura de tela (trava em `RenderingServer.FramePostDraw`).
- **Fronteira estrita:** `Core/` dita matemática e RNG; nunca editar `Core/` para resolver efeito visual.
- **Elenco fechado:** apenas `paladino_duelo` (BRAWLER Replicant) e `brawler_robot` (BRAWLER ROBOT).

## Escopo de Arquivos
- `Game/addons/pixelfx/fx/**` (complementar com `.agents/skills/pixelfx-godot-vfx/SKILL.md`)
- `Game/Scripts/VfxStudio/VfxStudioView.cs`
- `Game/Scripts/VfxStudio/PixelFxBridge.cs`
- `Game/Scripts/Cinematics/FrameVfxDrawing.cs`
- `Game/Scripts/Duel/DuelView.SlashWipe.cs`
- `Presentation/FrameVfxDefinition.cs`
- `Game/Shaders/` e `Game/Resources/Vfx/`

## Invariantes e Pontos Críticos
1. **Somente procedural determinístico:** zero PNGs manuais e zero modelos de difusão para VFX. Dois buffers obrigatórios (`color` sólido + `light` aditivo) com RNG exclusivamente via `seed` (`randf()` / `randi()` nativos sem seed são proibidos).
2. **Exportação fatiada obrigatória:** `PixelFxBridge.ExportSpriteSheet` deve gerar e manter PNGs individuais em `res://Resources/Vfx/Frames/<pack>/000.png...`, pois são consumidos diretamente pelo seletor de VFX do Editor de Personagem e por `FrameVfxDrawing` no duelo.
3. **Proibido VFX procedural automático em colisões:** `ClashDirector.EnableProceduralCollisionVfx` permanece estritamente `false`; a colisão amarela só dispara em `contacts.offense` explícitos e VFX inseridos por frame.
4. **Higiene de GPU / memória a 60 FPS:** cache com TTL em `FrameVfxDrawing` (sem stat de disco por quadro), uso obrigatório de `using` em qualquer `Image` temporário e respeito a `blend` (`normal` / `add`), `order` e `CanvasLayer` abaixo da `DuelHudLayer` (Layer 30).

## Comandos de Validação
Execute sempre após a última edição (na raiz de `limbus-reconstruction-clash-v2`, com `$env:DOTNET_ROOT` configurado):

```powershell
# 1. Validação do efeito PixelFX (dentro de Game/)
./pfx check <categoria>/<id>

# 2. Compilação C# limpa
dotnet build Game/Threadbound.csproj --no-restore

# 3. Auditorias visuais do estúdio de VFX e passiva/VFX (sem --headless)
& $godot --path Game -- --vfx-studio-audit=<dir_saida>
& $godot --path Game -- --passive-vfx-audit=<dir_saida>
```
