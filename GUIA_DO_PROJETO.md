# Guia do Projeto — Threadbound (`limbus-reconstruction-clash-v2`)

> **Resumo simples (atualizado em 19/12/2026):** Este projeto é um jogo de duelo **1×1** com cartas, moedas (`CARA` / `COROA`), **Clashes** com pausa interativa para reações, animações por quadros, Cut-in cinematográfico, auras, partículas atmosféricas, efeitos procedurais (VFX) e iluminação 2D feito em **Godot 4.6 .NET (C# / .NET 8)**.  
> Toda a organização segue uma regra clara: **quem decide as regras da luta (`Core/`) não sabe nada de gráficos, e quem desenha (`Game/`) nunca altera o resultado matemático da luta.**

---

## Como o projeto funciona em 3 camadas

```mermaid
flowchart LR
    Core["1. Core/ (Juiz e Regras V2)"] -->|"DuelEvent + DuelSnapshot + PendingReaction"| Pres["2. Presentation/ (Cerebro Visual Puro)"]
    Pres -->|"AnimationStep + Contratos"| Game["3. Game/ (Palco no Godot 4.6)"]
    Chars["Game/CharacterLibrary/ (Fichas JSON)"] --> Pres
    Chars --> Game
    Vfx["Game/Resources/Vfx/ (Frames e Wind Presets)"] --> Game
```

1. **`Core/` (Juiz e Livro de Regras):** Calcula vida (HP), sanidade (SP), compra/embaralhamento de cartas, lançamentos de moeda, vencedor de cada Clash, Janelas A e B de reação, dano final, escudo, stagger e passivas. Zero dependência do Godot.
2. **`Presentation/` (Cérebro Matemático da Apresentação):** Lê as regras e fichas JSON sem depender do Godot. Planeja sequência de golpes, câmera dinâmica de 2 alvos, sombras, clima/partículas, Cut-in, cor tema, estilo das cartas e biblioteca de 17 ventos/Clash Bursts.
3. **`Game/` (Palco no Godot + Editores):** Mostra o duelo (`DuelView`), aplica shaders de GPU (`Shaders/`), iluminação 2D (`Lighting/`), efeitos procedurais (`VfxStudio/`) e reúne todas as oficinas internas (`CharacterEditor/`, `Cinematics/`, `HudKitStudio/`, `ArtStudio/`, `MapParallaxStudio/`, `PoseRig/`, `VideoSpriteStudio/`).

---

## Ciclo Completo do Combate V2 (Passo a Passo)

Contrato técnico completo em [Core/Duel/COMBAT_ENGINE_V2.md](Core/Duel/COMBAT_ENGINE_V2.md).

1. **Planejamento (`Phase = "Planning"`):**
   - Cada lado compra até **5 cartas** (`DRAW_PILE` → `HAND`). Recompensa de passiva pode ocupar um **6º espaço** (sem dar ação extra).
   - Limite de ações na rodada: `min(4, rodada)`.
   - Na HUD industrial (`DuelView.ReferenceHud.cs`), o jogador arrasta as cartas da mão para **sockets quadrados** de ação (1 frame no turno 1, 2 no turno 2, até 4), com feedback visual de encaixe.
   - Passivas `Manual` só podem ser ativadas nesta fase (`ActivatePassive`).
   - As listas ordenadas de ambos os lados são congeladas antes da resolução (`StartResolveSelected`).
2. **Transição e Dash Sincronizado:**
   - O `SlashWipe` faz a transição planejamento → combate.
   - Na régua horizontal (`-4/+4` → `+0`), os lutadores correm juntos, colidem no centro com zoom/hitstop e **teleportam** instantaneamente para `-1/+1` para iniciar a troca de moedas.
   - O modo **Contínuo / Pausado** pode ser alternado com o botão da HUD ou tecla **`T`** (`DuelPlaybackPreferences`).
3. **Clash moeda-a-moeda (`Exchange`):**
   - Compara ordinais `1×1`, `2×2`... uma única vez.
   - Valor da moeda: `base + modificador da face (CARA/COROA) + PowerModifier ativo`.
   - Menor valor é destruído (`CoinDestroyed`). Empate preserva ambas (sem relançar). Moeda sem par é lançada uma vez e preservada.
   - No modo pausado, a cena para com as duas faces e o vencedor visíveis (`Espaço` / `Seguir` libera; `P` pausa manual; `S` pula o restante).
4. **Janela A — Pausa de Reação no Clash (`Window = "Exchange"` / `ClashReaction`):**
   - Se o modo interativo estiver ligado e houver passiva elegível (`OnExchangeLost`, `OnExchangeWon`, `OnExchangeTie`, `Any`), o `Core` entra em `Phase = "Reaction"` com `PendingReaction`.
   - Caso clássico: **`DestroyOpponentCoin`** — após perder a troca, o jogador (ou inimigo) ativa a passiva para destruir também a moeda adversária sobrevivente daquela troca, disparando uma contra-ação visual extra no palco (`ClashDirector` / `DuelView.ClashChoreography`).
   - Limite atual: no máximo **1 reação por troca por ator**. Sem passiva elegível, o jogo não pausa desnecessariamente.
5. **Desfecho do Clash e Janela B — Pausa Pré-Dano (`Window = "PreDamage"` / `PreDamageReaction`):**
   - Definido o vencedor pela soma das moedas sobreviventes (empate final = sem ataques), o vencedor exibe a **aura espiral (`AuraVitoriaClash`)** e o **Cut-in Cinematográfico** (`CutInBandRenderer`, na cor tema do personagem).
   - Se houver passiva `PreDamageReaction` elegível (`OnClashWon`, `OnClashLost`, `Any`), ocorre uma pausa **antes da fase de dano** para ativar efeitos como `PreDamagePowerBonus` (soma nas moedas sobreviventes sem relançar RNG), `Shield`, `ReduceIncomingDamage`, `PreventDefeat` ou `Transform`.
   - Inimigos também podem disparar reações nas Janelas A e B.
6. **Fase de Dano, Passivas Pós-Dano e Retorno:**
   - O vencedor executa **1 golpe por moeda sobrevivente**, na ordem original, com face e poder já definidos no `Core` (zero novo RNG).
   - Fórmula V2: `floor(max(0, poder) * max(0, 1 + grupo_estático) * max(0, 1 + grupo_dinâmico) * (1 - redução))`, aplicando escudo e limite de HP. Se HP chegar a `0`, encerra sem finisher contra lutador derrotado.
   - Passivas de pós-dano (`@passive`) rodam após a fase de dano apenas se o ator estiver vivo.
   - Cartas usadas/não usadas vão para `DISCARD_PILE` (exceto retenção explícita ou `EXHAUSTED`), e inicia-se a próxima rodada.

### Recursos Visuais de Combate (Layer 10 abaixo da HUD Layer 30)
- **Vento Direcional & Clash Burst (`BattleWindLibrary`):** 17 presets procedurais em `Game/Resources/Vfx/BattleWindPresets/` (`original`, `classic_wind`, `cinematic_wind`, `ink_wind`, `pressure_wind`, `industrial_wind`, `clash_burst` + **10 variantes de Clash Burst em 2 fases** — vento lateral e depois efeito central).
- **Aura Espiral & Cor-Base por Personagem:** `CharacterThemeColor.cs` + `RisingSpiralAuraRenderer.cs` + `DuelView.ThemeAndAura.cs` sincronizam a cor da aura, fantasma, vento e cut-in a partir do Editor de Personagens.
- **Cut-in Cinematográfico:** `CharacterCutInSettings.cs`, `CutInFocus.cs`, `CutInBandRenderer.cs`, `DuelView.CinematicHud.cs`.
- **Sombras Projetadas & Iluminação:** `FighterShadows.cs`, `DuelLitStage.cs`, `ArenaSkyLight.gdshader`.
- **Partículas Atmosféricas:** `BattleAtmosphereParticles.cs` e `DuelView.BattleAtmosphere.cs`, gerenciáveis pelo clima no **Map Parallax Studio** (incluindo cores quentes e frias / chuva com vento).

---

## Mapa Completo de Pastas (Função × Nome Técnico)

### Pastas da raiz do repositório

| O que é na prática (Função) | Pasta no disco | Guia / Observação |
| :--- | :--- | :--- |
| **Juiz e Regras da Batalha** | `Core/` | [Core/LEIA-ME.md](Core/LEIA-ME.md) · [COMBAT_ENGINE_V2.md](Core/Duel/COMBAT_ENGINE_V2.md) |
| **Cérebro Matemático Visual (.NET puro)** | `Presentation/` | [Presentation/LEIA-ME.md](Presentation/LEIA-ME.md) |
| **Pasta Principal do Jogo (Godot 4.6)** | `Game/` | [Game/LEIA-ME.md](Game/LEIA-ME.md) |
| **Esquemas e Dados JSON de exemplo** | `Data/` | `Data/Schemas/` |
| **Scripts de Ambiente, Auditoria e IA local** | `Tools/` | `Environment.ps1`, `VideoSpriteStudio/`, `CinematicTests/`, `CinematicHudTests/` |
| **Testes Automatizados Principais (.NET)** | `Tests/` | [Tests/LEIA-ME.md](Tests/LEIA-ME.md) |
| **Testes do Combat Engine V2 e Reações** | `CombatV2Tests/` | Testa Deck V2, passivas, Janelas A/B e `DestroyOpponentCoin` |
| **Testes do Diretor de Moedas** | `CoinDirectorTests/` | Valida `CoinAnimationDirector` |
| **Testes do Modo Duelo** | `DuelTests/` | Regressão de duelo |
| **Testes de Clash Simultâneo** | `SimultaneousClashTests/` | Sincronização de trocas simultâneas |
| **Testes de Paridade do Núcleo** | `CoreParity/` | Compatibilidade/paridade do Core |
| **Testes Visuais Auxiliares** | `VisualTests/` | Verificações visuais separadas |
| **Ferramenta CLI de Personagens** | `CharacterTool/` | [CharacterTool/README.md](CharacterTool/README.md) |
| **Saídas JSON de Testes** | `TestResults/` | Resultados automatizados (`.png` ignorados no Git) |
| **Checkpoints entre sessões de IA** | `Handoffs/` | Registros históricos de retomada |
| **Skills de IA do projeto** | `.agents/` | `.agents/skills/` (guia para agentes especializados) |
| **Referência do motor PixelFX** | `pixelfx-godot-main/` | Biblioteca de VFX procedural integrada a `Game/addons/pixelfx/` |
| **Godot / .NET portáteis *(local, fora do Git)*** | `.tools/` | Criada apenas no ambiente local (~1,9 GB) |
| **Evidências temporárias *(local, fora do Git)*** | `PrivateReview/` | Capturas de auditoria visual |

### Subpastas dentro de `Game/`

| O que é na prática (Função) | Pasta no disco | Guia detalhado |
| :--- | :--- | :--- |
| **Fichas de Personagens (Elenco)** | `Game/CharacterLibrary/` | [Game/CharacterLibrary/LEIA-ME.md](Game/CharacterLibrary/LEIA-ME.md) |
| **Perfis e Cenários de Combate** | `Game/CombatPresentation/` | [Game/CombatPresentation/LEIA-ME.md](Game/CombatPresentation/LEIA-ME.md) |
| **Almoxarifado de Efeitos VFX e Wind Presets** | `Game/Resources/Vfx/` | [Game/Resources/Vfx/LEIA-ME.md](Game/Resources/Vfx/LEIA-ME.md) |
| **Presets de Direção de Arte** | `Game/Resources/ArtDirection/` | [Game/Resources/ArtDirection/LEIA-ME.md](Game/Resources/ArtDirection/LEIA-ME.md) |
| **Biblioteca de Animações Prontas** | `Game/Animations/` | [Game/Animations/LEIA-ME.md](Game/Animations/LEIA-ME.md) |
| **Artes Estáticas, Cenários, HUD e Manequins** | `Game/Art/` | [Game/Art/LEIA-ME.md](Game/Art/LEIA-ME.md) |
| **Referências Oficiais IAPunk** | `Game/Art/IAPunk/References/` | [Game/Art/IAPunk/References/LEIA-ME.md](Game/Art/IAPunk/References/LEIA-ME.md) |
| **Filtros de Placa de Vídeo (6 Shaders)** | `Game/Shaders/` | [Game/Shaders/LEIA-ME.md](Game/Shaders/LEIA-ME.md) |
| **Extensões do Godot (PixelFX, Lit, MCP)** | `Game/addons/` | [Game/addons/LEIA-ME.md](Game/addons/LEIA-ME.md) |
| **Índice de Scripts C# (13 subpastas)** | `Game/Scripts/` | [Game/Scripts/LEIA-ME.md](Game/Scripts/LEIA-ME.md) |
| **Palco da Luta em Tempo Real** | `Game/Scripts/Duel/` | [Game/Scripts/Duel/LEIA-ME.md](Game/Scripts/Duel/LEIA-ME.md) |
| **Direção de Combate e Editores de Cena** | `Game/Scripts/Cinematics/` | [Game/Scripts/Cinematics/LEIA-ME.md](Game/Scripts/Cinematics/LEIA-ME.md) |
| **Iluminação 2D e Pós-Processamento** | `Game/Scripts/Lighting/` | [Game/Scripts/Lighting/LEIA-ME.md](Game/Scripts/Lighting/LEIA-ME.md) |
| **Estúdio de VFX Procedural** | `Game/Scripts/VfxStudio/` | [Game/Scripts/VfxStudio/LEIA-ME.md](Game/Scripts/VfxStudio/LEIA-ME.md) |
| **Editor de Personagens e Skills** | `Game/Scripts/CharacterEditor/` | [Game/Scripts/CharacterEditor/LEIA-ME.md](Game/Scripts/CharacterEditor/LEIA-ME.md) |
| **Base Compartilhada dos Editores** | `Game/Scripts/Authoring/` | [Game/Scripts/Authoring/LEIA-ME.md](Game/Scripts/Authoring/LEIA-ME.md) |
| **Articulação de Poses 2D (Boneco)** | `Game/Scripts/PoseRig/` | [Game/Scripts/PoseRig/LEIA-ME.md](Game/Scripts/PoseRig/LEIA-ME.md) |
| **Extração de Sprites e Vídeo (IA Local)** | `Game/Scripts/VideoSpriteStudio/` | [Game/Scripts/VideoSpriteStudio/LEIA-ME.md](Game/Scripts/VideoSpriteStudio/LEIA-ME.md) |
| **Prévia Compartilhada de Combate** | `Game/Scripts/CombatPreview/` | [Game/Scripts/CombatPreview/LEIA-ME.md](Game/Scripts/CombatPreview/LEIA-ME.md) |
| **Tema Visual, HUD e Arena Parallax** | `Game/Scripts/IAPunk/` | [Game/Scripts/IAPunk/LEIA-ME.md](Game/Scripts/IAPunk/LEIA-ME.md) |
| **Motor Compartilhado de Arte e SAM** | `Game/Scripts/ArtStudio/` | [Game/Scripts/ArtStudio/LEIA-ME.md](Game/Scripts/ArtStudio/LEIA-ME.md) |
| **Estúdio de Sprites & HUD (SAM 3.1)** | `Game/Scripts/HudKitStudio/` | [Game/Scripts/HudKitStudio/LEIA-ME.md](Game/Scripts/HudKitStudio/LEIA-ME.md) |
| **Montador de Mapas em Parallax e Clima** | `Game/Scripts/MapParallaxStudio/` | [Game/Scripts/MapParallaxStudio/LEIA-ME.md](Game/Scripts/MapParallaxStudio/LEIA-ME.md) |

---

## Elenco Ativo e Agentes Especializados

- **Elenco ativo:** `paladino_duelo.json` (**BRAWLER Replicant**) e `brawler_robot.json` (**BRAWLER ROBOT**) em `Game/CharacterLibrary/`.
- **Skills de IA (`.agents/skills/`):**
  - `threadbound-vfx-studio` — geração procedural determinística, fatiamento de frames, auras e overlays de VFX.
  - `threadbound-combat-director` — coreografia do duelo, régua `-4/+4`, dash sincronizado, hitstop, iluminação, áudio e HUD cinemático.
  - `threadbound-character-studio` — criação de personagens, independência de moedas/faces, cópia explícita, Deck V2, cartas, cor tema, Cut-in e persistência atômica.
  - `threadbound-art-director` — Bíblia IAPunk, recortes modulares via SAM 3.1/ilhas de alfa, presets/guardrails em `iapunk_style_presets.json`, HUDs e Mapas Parallax.
  - `threadbound-combat-visual-critic` — auditoria visual real da apresentação de combate no Godot.

---

## Comandos Rápidos para Desenvolvedores

```powershell
# Na raiz da V2 (carrega .tools/ local quando presente)
. ./Tools/Environment.ps1

# Compilar e rodar testes unitários puros (.NET)
dotnet build Game/Threadbound.csproj --no-restore
dotnet run --project Tests/Threadbound.Tests.csproj --no-restore
dotnet run --project CombatV2Tests/CombatV2Tests.csproj --no-restore

# Auditorias visuais reais no Godot (NÃO usar --headless, pois FramePostDraw trava capturas)
& $Godot --path Game -- --character-editor --character-workbench-audit=..\PrivateReview\audit-ui
& $Godot --path Game -- --dash-slash-audit=..\PrivateReview\audit-dash
& $Godot --path Game -- --clash-choreography-audit=..\PrivateReview\audit-clash
& $Godot --path Game -- --capture-clash --audit-step-mode
& $Godot --path Game -- --battle-wind-preview=..\PrivateReview\audit-wind
& $Godot --path Game -- --passive-vfx-audit=..\PrivateReview\audit-passive
& $Godot --path Game -- --vfx-studio-audit=..\PrivateReview\audit-vfx
& $Godot --path Game -- --hud-kit-studio-audit=..\PrivateReview\audit-hud-kit
& $Godot --path Game -- --map-parallax-studio-audit=..\PrivateReview\audit-map-parallax
```

> Em outro PC sem `.tools/`, instale **Godot 4.6 .NET** e **.NET 8 SDK** e substitua `& $Godot` pelo caminho do executável console do Godot instalado. Ferramentas de IA local (`SAM 3.1`, `FLUX.2 Klein`, `VideoSpriteStudio`) requerem Python + ComfyUI configurados pelas variáveis `VSS_*`.
