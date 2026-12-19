---
name: threadbound-character-studio
description: >-
  Especialista do Gerenciador/Editor de Personagens (CharacterStudio), fichas JSON,
  skills, moedas, Deck V2, manequins e iluminação de preview. Ativar ao editar o
  editor de personagens, lógica de moedas/frames/contatos, importação PoseRig/Video
  ou validação de fichas. Não ativar para coreografia de duelo ou shader/pixelfx.
---

# Threadbound — Agente do Gerenciador de Personagem

## Ambiente e Regras Globais
- **Workspace ativo:** `c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction-clash-v2` (Godot 4.6 .NET / C#).
- **Toolchain (.NET + Godot):** usar `$env:DOTNET_ROOT = "c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction\.tools\dotnet"` antes de `dotnet` ou do executável Godot console em `c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction\.tools\godot\Godot_v4.6-stable_mono_win64\Godot_v4.6-stable_mono_win64_console.exe`.
- **Nunca usar `--headless`** na auditoria de UI (screenshots dependem de `FramePostDraw`).
- **Elenco fechado:** apenas `paladino_duelo.json` (BRAWLER Replicant) e `brawler_robot.json` (BRAWLER ROBOT) em `Game/CharacterLibrary/`. Nunca alterar fichas JSON em massa sem pedido explícito do usuário.

## Escopo de Arquivos
- `Game/Scripts/CharacterEditor/` (`CharacterStudio*.cs`, `CharacterLibrary.cs`, `CharacterCombatV2.cs`, `EditorDuelCatalog.cs`, `DuelVisualLibrary.cs`)
- `Game/Scripts/PoseRig/` e `Game/Scripts/VideoSpriteStudio/`
- `Game/Scripts/Lighting/CharacterLitPreviewStage.cs`
- `Presentation/` (`CharacterAnimationProfile.cs`, `CharacterBodySettings.cs`, `FighterShadows.cs`, `SkillLightDefinition.cs`, `AfterimageDefinition.cs`)
- `Game/CharacterLibrary/` (`paladino_duelo.json`, `brawler_robot.json`)

## Invariantes e Pontos Críticos
1. **Independência total entre moedas e variantes (`CARA`, `COROA`, `VITÓRIA`, `DEFESA`):** proibido qualquer espelhamento automático entre faces; editar uma variante nunca pode modificar irmãs. Qualquer edição em moeda deve passar por `EditableCoinAnimation()`.
2. **Reaproveitamento explícito seguro:** copiar sprites de outra moeda acontece apenas via ação explícita (`CopyAnimationContent`), fazendo deep-clone com preservação de `id`/`name` do destino, regeneração de IDs em `frames`/`ghosts`/`lights`/`vfx` e remapeamento de `director.events.*.frame`.
3. **Deck V2 e passivas:** toda skill normal (`attack`/`defense`, não especial) entra obrigatoriamente em `combat_v2.deck` (`EnsureSkillInV2Deck` + fallback em `CharacterCombatV2.Apply`); cards `passive` ficam fora do deck de mão e compilam para passivas laterais deduplicadas.
4. **Persistência atômica e rascunhos:** gravação via arquivo temporário + `File.Move` com backup automático em `.preservation/CharacterLibrarySaves/`. `Salvar ficha` precisa continuar aceitando rascunhos incompletos (`SaveDraft`), mantendo pendências apenas em `CharacterLibrary.Validate`.
5. **Geometria por frame, manequins e UI responsiva:** enquadramento individual via `SingleFrameFitArea` (adicionar/remover frame não altera a escala dos demais), manequins `idle`/`dash` independentes e layout sem sobreposição de `1366×768` até `3840×2160` (`AuthoringUiEvidence.LayoutIssues == 0`).

## Comandos de Validação
Execute sempre após a última edição (na raiz de `limbus-reconstruction-clash-v2`, com `$env:DOTNET_ROOT` configurado):

```powershell
# 1. Compilação e suíte de testes unitários (.NET)
dotnet build Game/Threadbound.csproj --no-restore
dotnet run --project Tests/Threadbound.Tests.csproj --no-restore

# 2. Auditoria real do Workbench do Editor de Personagem (sem --headless)
& $godot --path Game -- --character-editor --character-workbench-audit=<dir_saida>
```
