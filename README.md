# Threadbound: Expedição Zero (`limbus-reconstruction-clash-v2`)

> Atualizado em **19/12/2026** — estado real do projeto V2 (Godot **4.6 .NET** + **C# / .NET 8**).

Jogo tático **1×1 offline** de cartas, moedas (`CARA` / `COROA`), **Clashes** cinematográficos e ferramentas visuais internas integradas (estúdio de personagens, direção de combate, VFX procedural, HUD industrial IAPunk e mapas parallax).

Inspirado na apresentação de combate de *Limbus Company* e na ideia de expedição com risco de *Darkest Dungeon*, mas com regras, arquitetura, código e conteúdo próprios.

## Por onde começar

- **Humano / Visão geral completa e fluxo do combate:** [GUIA_DO_PROJETO.md](GUIA_DO_PROJETO.md)
- **Nova IA entrando no projeto:** [AI_START_HERE.md](AI_START_HERE.md)
- **Contrato exato do motor de combate V2 (incluindo Janelas A e B de reação):** [Core/Duel/COMBAT_ENGINE_V2.md](Core/Duel/COMBAT_ENGINE_V2.md)
- **Execução e atalhos históricos:** [HOW_TO_RUN.md](HOW_TO_RUN.md)

## Arquitetura em 3 camadas

1. **`Core/`** — Regras puras e matemática determinística do combate (`DuelSession`, `DuelMath`, `CombatV2Data`, `ClashTimeline`). Zero dependência de Godot.
2. **`Presentation/`** — Cérebro matemático da apresentação sem depender do Godot (`CoinAnimationDirector`, câmera dinâmica, sombras, clima/partículas, biblioteca de 17 ventos/Clash Bursts, cor tema, Cut-in, estilo de cartas e preferências).
3. **`Game/`** — Palco Godot 4.6 (`DuelView`), shaders de GPU, iluminação 2D (`addons/lit`), VFX procedural (`addons/pixelfx`), assets e todas as oficinas internas.

## Destaques atuais da V2

- **Combat Engine V2 (`threadbound-v2`):** mão de até 5 cartas (+ 6º espaço para recompensa de passiva), até `min(4, rodada)` ações, comparação de moedas 1×1 sem novo RNG na apresentação, passivas configuráveis com persistência `Battle`/`Campaign`.
- **Pausa interativa com reações (Janelas A e B):**
  - **Janela A (`Exchange` / `ClashReaction`):** pausa opcional após troca de moeda para ativar passivas reativas (ex.: `DestroyOpponentCoin`, disparando contra-ação visual; inimigo também reage).
  - **Janela B (`PreDamage` / `PreDamageReaction`):** pausa opcional após o desfecho do Clash (aura `AuraVitoriaClash` + Cut-in Cinematográfico) e antes da fase de dano (`PreDamagePowerBonus`, `Shield`, `ReduceIncomingDamage`, `PreventDefeat`, `Transform`).
- **Apresentação cinematográfica:** câmera dinâmica de 2 alvos, sombras projetadas pela silhueta, iluminação 2D + pós-processamento na Layer 10, **Cut-in Cinematográfico** do vencedor, **Partículas Atmosféricas** por clima do mapa, **cor-base + aura espiral** por personagem, **17 estilos procedurais de vento direcional / Clash Burst em 2 fases** e **HUD industrial IAPunk** com sockets quadrados e arrastar-e-soltar cartas.
- **Elenco ativo:** `paladino_duelo.json` (**BRAWLER Replicant**) e `brawler_robot.json` (**BRAWLER ROBOT**) em `Game/CharacterLibrary/`.

## Ferramentas internas incluídas no jogo

- **Character Editor** (`Game/Scripts/CharacterEditor/`) — fichas JSON, Deck V2, passivas (incluindo reações), visual das cartas, cor tema/aura, Cut-in e animações por moeda (`CARA`, `COROA`, `VITÓRIA`, `DERROTA`).
- **Combat Director V6 & Combat Manager** (`Game/Scripts/Cinematics/`) — timeline, contatos, câmera, presets, arena e HUD cinemático.
- **VFX Studio** (`Game/Scripts/VfxStudio/`) — VFX procedurais `pixelfx`, aura espiral (`AuraVitoriaClash`) e biblioteca **Battle FX · Vento** (17 presets em `Game/Resources/Vfx/BattleWindPresets/`).
- **HUD Kit Studio & Art Studio** (`Game/Scripts/HudKitStudio/`, `Game/Scripts/ArtStudio/`) — recorte de peças modulares (ilhas de alfa / SAM 3.1 opcional), filtros IAPunk e composição de HUD.
- **Map Parallax Studio** (`Game/Scripts/MapParallaxStudio/`) — montagem de arenas em camadas, clima/luz/partículas e exportação independente (`parallax_manifest.json` + `clima.json`).
- **Pose & Rig** (`Game/Scripts/PoseRig/`) e **Video to Sprite Studio** (`Game/Scripts/VideoSpriteStudio/`).

## Estrutura completa de pastas

| Pasta | Para que serve |
| --- | --- |
| `Core/` | Motor determinístico de regras, combate V2, passivas, campanha legada e validação ([Core/LEIA-ME.md](Core/LEIA-ME.md)) |
| `Presentation/` | Planejamento visual puro (.NET sem Godot): câmera, timing, VFX, clima, Cut-in, cartas, cor tema ([Presentation/LEIA-ME.md](Presentation/LEIA-ME.md)) |
| `Game/` | Projeto Godot 4.6 (`project.godot`), scripts C#, cenas, shaders, artes, personagens e recursos ([Game/LEIA-ME.md](Game/LEIA-ME.md)) |
| `Data/` | Dados de exemplo e esquemas JSON (`Data/Schemas/`) |
| `Tools/` | Scripts PowerShell/Python de ambiente, auditoria, `VideoSpriteStudio/`, `CinematicTests/` e `CinematicHudTests/` |
| `Tests/` | Suíte principal de testes .NET determinísticos e de apresentação ([Tests/LEIA-ME.md](Tests/LEIA-ME.md)) |
| `CombatV2Tests/` | Testes automatizados específicos do Combat Engine V2, Deck, passivas e Janelas A/B de reação |
| `CoinDirectorTests/` | Testes do diretor de animação por moeda (`CoinAnimationDirector`) |
| `DuelTests/` | Testes de regressão do modo duelo |
| `SimultaneousClashTests/` | Testes de sincronização simultânea de Clash |
| `CoreParity/` | Verificações de paridade do núcleo |
| `VisualTests/` | Testes visuais auxiliares |
| `CharacterTool/` | Ferramenta CLI de linha de comando para inspecionar/validar fichas JSON ([CharacterTool/README.md](CharacterTool/README.md)) |
| `TestResults/` | Saídas JSON de execução de testes |
| `Handoffs/` | Checkpoints históricos de transferência entre sessões de IA |
| `.agents/` | Skills locais de IA especializadas no Threadbound (`.agents/skills/`) |
| `pixelfx-godot-main/` | Código/referência do gerador procedural PixelFX integrado ao `Game/addons/pixelfx/` |
| `.tools/` *(local, ignorada no Git)* | Cópia portátil local do Godot 4.6, .NET 8 SDK e caches |
| `PrivateReview/` *(local, ignorada no Git)* | Capturas temporárias de auditorias visuais |

## Como rodar em outro PC (após baixar do GitHub)

A pasta `.tools/` (~1,9 GB), `Game/.godot/`, `PrivateReview/`, `bin/` e `obj/` **não** vão para o GitHub. Em outro computador:

1. Instale **Godot 4.6 .NET (Mono)** e **.NET 8 SDK**.
2. Abra `Game/project.godot` no Godot 4.6 .NET (a Engine recria o cache `Game/.godot/` automaticamente) e pressione **F5**, ou compile pelo terminal:
   ```powershell
   dotnet build Game/Threadbound.csproj
   dotnet run --project Tests/Threadbound.Tests.csproj
   dotnet run --project CombatV2Tests/CombatV2Tests.csproj
   ```
3. **Observação sobre IA local (opcional):** as ferramentas de recorte/inpaint com IA (**SAM 3.1**, **FLUX.2 Klein** e **Video to Sprite**) usam Python + ComfyUI externos configurados por variáveis de ambiente (`VSS_PYTHON`, `VSS_POSE_SAM31_COMFY_ROOT`, `VSS_POSE_FLUX_COMFY_ROOT`). Sem esses workers, todo o restante do jogo e dos editores funciona normalmente.
4. No PC original com `.tools/`, carregue o ambiente portátil antes de usar os comandos CLI: `. ./Tools/Environment.ps1`.
