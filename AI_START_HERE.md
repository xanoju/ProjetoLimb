# Threadbound — comece aqui (IA)

Memória técnica portátil atualizada em **19/12/2026** (`America/Sao_Paulo`). Projeto principal: `Game/project.godot` (**Threadbound: Expedição Zero — V2**). Cópias em `PrivateReview/` não são o jogo principal.

**Threadbound** é um jogo offline de combate tático **1×1** por cartas, moedas (`CARA`/`COROA`) e **Clashes**, com oficinas visuais integradas. Inspira-se na apresentação de *Limbus Company* e na ideia de expedição com risco de *Darkest Dungeon*, com regras e código próprios.

## Fontes de verdade reais neste repositório

- **Visão geral de pastas e ciclo completo do combate V2:** [GUIA_DO_PROJETO.md](GUIA_DO_PROJETO.md)
- **Contrato executável do Combat Engine V2 (incluindo Janelas A e B):** [Core/Duel/COMBAT_ENGINE_V2.md](Core/Duel/COMBAT_ENGINE_V2.md)
- **Resumo geral e como rodar em outro PC:** [README.md](README.md)
- **Coreografia 1×1:** [SKILL_1V1_CLASH_CHOREOGRAPHY.md](SKILL_1V1_CLASH_CHOREOGRAPHY.md)
- **Guias por pasta:** arquivos `LEIA-ME.md` dentro de `Core/`, `Presentation/`, `Tests/`, `Game/` e cada subpasta de `Game/Scripts/`.
- **Skills especializadas para IA:** `.agents/skills/` (`threadbound-combat-director`, `threadbound-character-studio`, `threadbound-vfx-studio`, `threadbound-art-director`, `threadbound-combat-visual-critic`, `godot-development-workflow`, `pixelfx-godot-vfx`, entre outras).

> **Nota:** o diretório antigo `Docs/AI_PROJECT_HANDOFF/` citado em versões antigas **não existe** na V2; use os links acima e o código fonte real.

## Entender em poucos minutos

- **Tecnologia:** Godot **4.6 .NET**, C# / **.NET 8**, Python opcional para mídia/IA local. Não atualizar para Godot 4.7 por sugestão de skill externa.
- **`Core/` (zero Godot):** `DuelSession.V2.cs`, `DuelSession.V2Passives.cs`, `DuelSession.Persistence.cs` e `CombatV2Data.cs` resolvem o combate normal **1×1**, com RNG e journal determinísticos.
  - Compra normal até 5 cartas (+ 6º espaço para recompensa de passiva), até `min(4, rodada)` ações.
  - Compara moedas correspondentes uma vez (`base + face + PowerModifier`); menor destruída; empate preserva ambas.
  - **Pausa interativa com reações (Janelas A e B):** `StartResolveSelected(bool interactiveReactions)`, `ResolveReaction(string? passiveId)`, `ResolveRemainingWithoutReactions()` e `PendingReaction` (`ReactionWindowView`).
    - **Janela A (`Exchange` / `ClashReaction`):** após cada troca de moeda, permite passiva reativa (inclui `DestroyOpponentCoin`, destruindo a moeda adversária sobrevivente daquela troca e gerando contra-ação visual; máx. 1 por troca por ator; inimigo também reage).
    - **Janela B (`PreDamage` / `PreDamageReaction`):** após vencedor do Clash e antes do dano (ex.: `PreDamagePowerBonus`, `Shield`, `ReduceIncomingDamage`, `PreventDefeat`, `Transform`).
  - Vencedor ataca uma vez por moeda sobrevivente (sem novo RNG); dano V2 usa resistências/defesa/escudo/stagger.
- **`Presentation/` (zero Godot):** calcula tempos, contatos, câmera dinâmica (`DynamicTwoTargetCamera.cs`), sombras (`FighterShadows.cs`), iluminação (`DuelLitAtmosphere.cs`), partículas atmosféricas (`BattleAtmosphereParticles.cs`), **17 ventos / Clash Bursts** (`BattleWindLibrary.cs`), estilo de cartas (`CardVisualStyle.cs`), Cut-in (`CharacterCutInSettings.cs`, `CutInFocus.cs`), cor tema (`CharacterThemeColor.cs`) e preferências (`DuelPlaybackPreferences.cs`).
- **`Game/` (Godot 4.6):**
  - `DuelView` (`Game/Scripts/Duel/`, 41 arquivos parciais) reproduz eventos do `Core`, Cut-in, auras espirais, partículas climáticas, sockets quadrados com drag-and-drop e modo contínuo/pausado (`T`, `Espaço`, `P`, `S`).
  - Oficinas internas: **Character Editor** (`CharacterEditor/`), **Combat Director V6 & Combat Manager** (`Cinematics/`), **VFX Studio** (`VfxStudio/`), **HUD Kit Studio** (`HudKitStudio/`), **Art Studio** (`ArtStudio/`), **Map Parallax Studio** (`MapParallaxStudio/`), **Pose & Rig** (`PoseRig/`) e **Video to Sprite Studio** (`VideoSpriteStudio/`).
  - **Elenco ativo:** `Game/CharacterLibrary/paladino_duelo.json` (BRAWLER Replicant) e `brawler_robot.json` (BRAWLER ROBOT).
- **IA local (opcional):** SAM 3.1 e FLUX.2 Klein usam Python/ComfyUI externos configurados em `VideoSpriteBackend.cs` via variáveis `VSS_*` (com caminhos locais do PC original como fallback). Sem eles, o jogo e os editores de autoria funcionam normalmente.

## Abrir, compilar e testar

No Windows, na raiz da V2 (se `.tools/` estiver presente):

```powershell
. ./Tools/Environment.ps1
& $Godot --editor --path Game
dotnet build Game/Threadbound.csproj --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
dotnet run --project Tests/Threadbound.Tests.csproj --no-restore
dotnet run --project CombatV2Tests/CombatV2Tests.csproj --no-restore
```

Em outro PC sem `.tools/`, instale **Godot 4.6 .NET** e **.NET 8 SDK** e execute os mesmos comandos `dotnet` usando o SDK do sistema (abrindo `Game/project.godot` pelo Godot instalado).

## Regras invioláveis

- **Preserve `Core/` em tarefas visuais:** nunca recalcule dano, chance de moeda ou RNG em `Presentation/` ou `Game/`.
- **Preserve dados do usuário:** fichas, saves, animações, rigs, presets em `Game/Resources/Vfx/`, mapas exportados e backups.
- **Layer 10 vs. Layer 30:** `LitPostStack`, `CombatFrameOverlay` e vento/mosaico ficam na Layer 10, estritamente abaixo da HUD (`DuelHudLayer`, Layer 30).
- **Auditorias visuais do Godot:** **não** usar `--headless`, pois `FramePostDraw` trava capturas.
- **Não** modifique arquivos originais externos do usuário, não reinicie serviços ComfyUI desconhecidos e não misture `duel-lab-v1` (`--legacy-duel`) com as regras normais de `threadbound-v2`.
