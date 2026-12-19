# Handoff / Checkpoint — Threadbound (`limbus-reconstruction-clash-v2`)

Verificado em: **2026-11-30 14:25 (-03:00, America/Sao_Paulo)**.
Raiz ativa do projeto: `c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction-clash-v2`
Projeto Godot: `c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction-clash-v2\Game\project.godot`

> **Atenção para a próxima IA:** A pasta irmã `limbus-reconstruction` existe ao lado em `super\`, mas **todas as alterações recentes deste checkpoint estão em `limbus-reconstruction-clash-v2`**. O repositório Git na pasta pai ainda não possui `HEAD`/commits (`No commits yet on master`); nunca descarte arquivos ou rode `git reset`/`git clean`.

---

## 1. Como o jogo funciona (Arquitetura)

**Threadbound** é um protótipo de combate tático **1×1** baseado em cartas, moedas (`CARA` / `COROA`), **Clashes** e coreografia cinemática em **Godot 4.6 .NET / C#** (`.NET SDK 8.0.426` fixado em `global.json`).

### Separação estrita de camadas
1. **`Core/` (`Threadbound.Core.csproj` — Determinístico, sem Godot):**
   - `Core/Duel/DuelSession.V2.cs`, `Core/Duel/ClashTimeline.cs`, `Core/Duel/BattleSession.cs`, `Core/Duel/DuelMath.cs`, `Core/Duel/DuelSession.V2Passives.cs`.
   - Calcula **toda a rodada de forma determinística** antes de qualquer animação tocar: seleção de até `min(4, rodada)` ações em uma mão de até 5 cartas (6 quando há recompensa explícita), rolagem de moedas, destruição de moedas em Clash, dano e journal imutável.
   - **Regra absoluta:** A camada visual nunca sorteia moedas nem recalcula dano ou regras.
2. **`Presentation/` (`Threadbound.Presentation.csproj` — Contratos visuais e câmeras):**
   - Planeja janelas de animação, tempos de Clash, alinhamento de contatos, câmera de dois alvos (`DynamicTwoTargetCamera.cs`), configurações da HUD (`CinematicHudSettings.cs`, `CombatHudSettings.cs`), configurações do mosaico (`CombatMosaicSettings.cs`), luzes por skill (`SkillLightDefinition.cs`), atmosfera (`DuelLitAtmosphere.cs`) e diretora cinemática (`CombatCinematics.cs`).
3. **`Game/` (`Threadbound.csproj` — Motor visual Godot 4.6):**
   - **`Game/Scripts/Duel/`**: `DuelView*.cs` reproduz o `DuelEvent` / `ClashTimeline` frame a frame (`DuelView.CinematicHud.cs`, `DuelView.ReferenceHud.cs`, `DuelView.ClashChoreography.cs`, `DuelView.ClashArena.cs`, `DuelView.DynamicCamera.cs`, `DuelView.LitAtmosphere.cs`, `DuelView.ToolPreview.cs`, `DuelView.ChoreographyV6.cs`).
   - **`Game/Scripts/IAPunk/`**: direção de arte industrial **IA Punk** (`IAPunkBattleArt.cs`, `IAPunkArt.cs`, `IAPunkTheme.cs`, `IAPunkParallaxArena.cs`).
   - **`Game/Scripts/Cinematics/`**: HUD cinemática (`CinematicHudView.cs`, `CinematicHudView.Reference.cs`), coreografia (`ClashDirector.cs`), overlay de mosaico/split-screen (`CombatFrameOverlay.cs`), gerenciador/editor visual (`CombatManagerView*.cs` e `CombatDirectorV6*.cs`), palco de posicionamento (`CombatPlacementCanvas.cs`).
   - **`Game/Scripts/Lighting/`**: integração com o plugin `lit` 2D (`DuelLitStage.cs`, `CharacterLitPreviewStage.cs`, `LitNodeFactory.cs`, `LitSpriteAssetCache.cs`).
   - **`Game/Scripts/CharacterEditor/`**: estúdio de personagens, animações, contatos, normais/luzes por coin (`CharacterStudio.CoinLights.cs`, `CharacterStudio.*.cs`, `CharacterLibrary.cs`).

### Fluxo da partida (Planejamento → Clash → Impacto → Retorno)
1. **Planejamento (`Director.Mode == "Planning"`):**
   - Jogador vê sua mão de cartas na parte inferior e escolhe a ordem nos slots de ação; o Rival exibe sua barra e cartas disponíveis no topo direito.
   - Nenhuma moldura central de Clash aparece nessa fase para manter o cenário visível.
2. **Combate / CLASH (`Busy == true`, `Director.Mode != "Planning"`):**
   - Toda a interface superior-direita e inferior-esquerda desaparece (`PlanningAlpha -> 0`).
   - O cenário expande verticalmente por baixo (`ExpandArenaInCombat`).
   - O sistema **Split-Screen / Mosaico dinâmico** (`CombatFrameOverlay` + `Game/Shaders/CombatFrameOverlay.gdshader`) aplica desfoque leve periférico e cortes diagonais que mudam conforme a ação (`Avanço 0°`, `Defesa` inclinada para quem defende, `Impacto` diagonal rápido em direção ao alvo), priorizando o centro do duelo.
   - No topo central surge apenas o **painel conectado de CLASH** escalado (`CompactTopScale`, padrão `0.72`) com a carta ativa de cada combatente conectada horizontalmente às laterais do painel central.
3. **Retorno ao Planejamento:** Ao terminar a rodada, o mosaico limpa (`ActiveBlend -> 0`), o painel central de Clash some e os docks originais retornam suavemente.

---

## 2. O que já foi feito e aprovado (Resumo histórico recente)

### A. Remoção completa da ferramenta Map 2.5D Studio
- Tudo relacionado à antiga ferramenta Map Studio / 2.5D foi removido anteriormente, mantendo o projeto limpo e compilando sem referências órfãs.

### B. Iluminação 2D e Atmosfera com `shawndeprey/lit` (`Game/addons/lit`)
- Integrada a arquitetura do plugin **`lit`** para personagens, skills e atmosfera de duelo sem exigir configuração manual por nó:
  - **`LitSpriteAssetCache.cs` + `LitNodeFactory.cs`**: cache de assets `Normal` (`_n.png`), `Specular`, `LightOccluder2D` de silhueta e `CanvasTexture`.
  - **`CharacterLitPreviewStage.cs` + `CharacterStudio.CoinLights.cs`**: no Editor de Personagem (modal de animação da coin/skill), permite adicionar presets de luzes, testar em prévia isolada com `Ctrl+Z` / `Ctrl+Y` e configurar brilho próprio em frames de golpe.
  - **`DuelLitStage.cs` + `DuelView.LitAtmosphere.cs`**: iluminação dinâmica por skill ativa no duelo (`LitPostProcess` isolado na layer `10`, estritamente abaixo da HUD na `DuelHudLayer` `30`), sombras e oclusores reais nos lutadores e painel **Atmosfera Lit** acessível no menu de ferramentas do duelo (`DuelTools -> DuelLitAtmosphereBtn`).

### C. Split-Screen / Mosaico Dinâmico (`Limbus`-like) e Gerenciador de Combate
- **`CombatFrameOverlay.cs` + `Game/Shaders/CombatFrameOverlay.gdshader`**: renderiza o mosaico dinâmico na `CanvasLayer 10` (leve desfoque fora do centro + linhas/cortes diagonais configuráveis: velocidade, transparência, espessura, inclinação por tipo de ação e brilho).
- **`CombatManagerView.Mosaic.cs` + `CombatDirectorV6.Mosaic.cs`**: aba dedicada **TRANSIÇÃO & MOSAICO** no Gerenciador de Combate e categoria **Transição & Mosaico** no `CombatDirectorV6`, com prévia ao vivo, simulador em tela cheia e botões rápidos (`Avanço 0°`, `Defesa J`, `Defesa I`, `Impacto J→I`, `Impacto I→J`, `Limpar`).

### D. Otimização de Performance (Fim dos travamentos após uso prolongado) & Troca do Aliado Padrão
- **Aliado padrão trocado para `paladino_duelo` (`BRAWLER Replicant`)** em `Game/CombatPresentation/Encounters/demo-arena--duel.json` (contra `brawler_duelo` no encontro demo e `personagem_c703aaa19b17` / `Brawler Girl` nas auditorias de duelo).
- **Correções de travamento e lentidão:**
  - Corrigido loop infinito ao avançar marcadores/seek no `ClashDirector` / `CombatDirectorV6` (`StepToolClock`, `SuppressVfxSpawn`, `RunToolSeek` com limite de 3600 passos).
  - Suspensão de `CanvasLayer`s em segundo plano ao abrir overlays (`SetSuspendedForOverlay`) e bypass de `DuelLitStage` dentro de `IsToolPreview`.
  - Cache de sprites em memória (`SharedSpriteCache` FIFO 192 em `CombatPlacementCanvas.cs`), cache de assets em `LitSpriteAssetCache.cs` / `CombatDirectorV6.AssetCache.cs`, throttle de redraw ocioso (`12 Hz`) e chamada de `CharacterCombatV2.PrepareFallbacks` antes do preparo visual.

### E. Redesign completo da HUD IA Punk (`UsesReferenceLayout`) preservando as artes originais
- Implementado em `IAPunkBattleArt.cs`, `CinematicHudView.cs`, `CinematicHudView.Reference.cs`, `DuelView.CinematicHud.cs`, `DuelView.ReferenceHud.cs`, `CombatPlacementCanvas.cs` e `CombatManagerView.Mosaic.cs`:
  - **Artes originais de `Game/Art/IAPunk/UI/oficina-referencia.png` preservadas integralmente:** as placas desenhadas à mão (`Player` com grafite roxo `"M."`, `Rival`, `ClashLeft`/`ClashMid`/`ClashRight` e `RightTray` com faixas de alerta) continuam sendo recortadas do atlas por `Cutout`, sem substituição por retângulos simples.
  - **Planejamento — Jogador (base esquerda, esquerda→direita):** `[Foto na extrema esquerda]` (`PlayerPortraitRect`) ═ `[Placa original desenhada à mão Player com nome/HP/SP vivos]` ═ `[Cartas 01..05 na horizontal]` (com slots `ActionSlot` alinhados logo acima) ═ `[Painel direito RightTray com Vel./Ferramentas/Passivas/CLASH]`.
  - **Planejamento — Rival (topo direito, esquerda→direita):** `[Cartas reais do Rival na horizontal]` ═ `[Placa original desenhada à mão Rival com nome/HP/SP vivos]` ═ `[Foto do Rival na extrema direita]` (`EnemyPortraitRect`).
  - **Retratos inteligentes (`LoadPortrait` + `ComputeBustSourceRect`):** prioriza o frame `0` da animação idle com fundo transparente (evitando thumbnails duplicadas/fundo branco), calcula o centro horizontal da cabeça nos 30% superiores da silhueta (`alpha > 0.25f`) para não desviar por causa de cachecóis/capas, espelha horizontalmente o retrato do Rival para encarar o centro e limpa perfeitamente os textos estáticos `"JOGADOR"` / `"RIVAL"` antes de desenhar os nomes reais.
  - **Combate / CLASH (somente na luta, topo central):**
    - Toda a HUD de planejamento de cima e de baixo desaparece (`CurrentPlanningAlpha <= 0.01`), ficando apenas `Pausa / Pular / Vel.` semitransparentes no canto inferior direito.
    - No centro superior aparece o **painel central desenhado à mão do Clash** (`ClashLeft` + `ClashMid` + `ClashRight` — sem os dois tambores antigos das moedas, mantendo apenas indicadores compactos `C`/`K` dentro da borda inferior do núcleo para preservar `CoinArea.Encloses(PlayerCoinRect/EnemyCoinRect)`).
    - Conectadas diretamente à esquerda e à direita desse núcleo vão as **cartas puras de IA Punk** (`IAPunkBattleArt.Card` com número real do slot `SlotIndex`, nome da skill, glifo do atlas, `PODER` e círculos vivos das moedas roladas/destruídas) — **sem fotos de personagem dentro das cartas**.

---

## 3. Onde ficam os sprites da HUD e visuais

- **`Game/Art/IAPunk/UI/`**:
  - `oficina-referencia.png` (`1672 × 941`): atlas principal contendo `Player`, `Rival`, `Clash`, `LeftTray`, `RightTray`, `CardPlate`, `SelectedPlate`, os 5 glifos das cartas (`PULSO`, `TRAVA`, `CARGA`, `ECO`, `FENDA`) e moedas. Não existem PNGs separados para `Player`, `Rival`, `Clash` ou ícones de carta; todos são recortados via polígono/região em `Game/Scripts/IAPunk/IAPunkBattleArt.cs`.
  - `cartas_moedas.png`: molduras em branco e faces grandes `Cara` / `Coroa` (usado em `Game/Scripts/IAPunk/IAPunkArt.cs`).
  - `placas.png`: barras horizontais estilizadas usadas nos painéis do editor/estúdio (`IAPunkArt.cs`).
- **`Game/Art/Cinematics/UI/`**: sequências por hash (`0000.png`, `0001.png`) para overlays cinemáticos extras.
- **`Game/CharacterLibrary/`**: fichas JSON dos lutadores (incluindo `paladino_duelo.json`, `personagem_c703aaa19b17.json`, `brawler_duelo.json`, `cavaleiro_negro_duelo.json`, `espadachim_duelo.json`, etc.) e assets em `Game/CharacterLibrary/assets/`.

---

## 4. Skills do Projeto & Addons Usados

### Skills em `.agents/skills/` (descobertas na raiz do projeto)
- **`godot-development-workflow`**: guia principal para desenvolver, compilar e validar o Threadbound em Godot 4.6 .NET/C# reaproveitando a arquitetura (`Core` / `Presentation` / `Game`) e MCP Godot.
- **`game-ui-ux`**: padrões engine-neutral de HUD, menus, hierarquia visual, navegação por foco, escalonamento responsivo e UI orientada a eventos.
- **`godot-ui-control`**: organização de `Control`, `Container`, `Theme`, âncoras e foco no Godot (lembrando que o projeto permanece estritamente em Godot **4.6 .NET** / SDK **8.0.426**, nunca atualizar para 4.7).
- **`pixelfx-godot-vfx`**: criação, edição e renderização de efeitos visuais em pixel art via `pixelfx-godot` (`PixelFx2D`, `PixelFxAct2D`, `SpriteFrames` / sprite sheets) usada exclusivamente para tarefas de VFX.
- **`create-game-assets`**: diretrizes para planejar, gerar, normalizar e validar sprites, fundos e assets visuais consistentes.
- **`project-handoff`**: protocolo seguido por este documento para gerar transferência compacta e verificável entre conversas.
- **`codex-context-optimizer`** & **`alethe`**: utilitários de economia de contexto/leitura e orquestração paralela de subagentes para refatorações grandes.
- **Documento de referência na raiz:** `SKILL_1V1_CLASH_CHOREOGRAPHY.md` (contrato `Core -> Visual`, alinhamento pelos pés, hitstop via `SpeedScale = 0` preservando `Engine.TimeScale = 1.0`, knockback cumulativo e arremesso/perseguição).

### Addons Godot ativos em `Game/addons/`
- **`lit`**: iluminação 2D sem limite de luzes, sombras suaves por `LightOccluder2D`, leitura automática de Normal/Specular em `CanvasTexture` e pós-processamento (`LitPostProcess`).
- **`pixelfx`**: geração e playback de partículas/VFX em pixel art integrados à coreografia (`CollisionVfxFactory`).
- **`godot_mcp`**: ponte MCP opcional para controle/inspeção do editor Godot.

---

## 5. Estado Atual, Ambiente e Verificações Executadas

### Como compilar e rodar no Windows (PowerShell na raiz `c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction-clash-v2`)
```powershell
. .\Tools\Environment.ps1
dotnet build Game\Threadbound.csproj --nologo
dotnet run --project Tests\Threadbound.Tests.csproj
& $Godot --headless --editor --quit
```

### Evidências verificadas na última bateria (2026-11-30, após a edição final)
- **`dotnet build Game\Threadbound.csproj --nologo`**: `Build succeeded. 0 Warning(s), 0 Error(s)`.
- **`dotnet run --project Tests\Threadbound.Tests.csproj`**: `Tests: 179 passed, 0 failed (557ms)` *(obs.: `Tests.csproj` é console `Exe`, por isso deve ser executado via `dotnet run`, não `dotnet test`)*.
- **`& $Godot --headless --editor --quit`**: saída `0`.
- **`& $Godot --path Game -- --mosaic-transition-audit=TestResults\HudRedesignV2-Mosaic`**: `MOSAIC_TRANSITION_AUDIT_PASS TestResults\HudRedesignV2-Mosaic` (`minTopScale=0.72`, arena `427px -> 672px`, `blend=1.00`, `slopeMax=0.42`, stress `244.8ms`, verificando retratos nas extremidades, planejamento sem painel central, placas `Player`/`Rival`, cartas conectadas no combate e retorno limpo).
- **`& $Godot --path Game -- --clash-choreography-audit=TestResults\HudRedesignV2-Clash`**: `CLASH_CHOREOGRAPHY_AUDIT_PASS 16`.
- **`& $Godot --path Game -- --lit-skills-audit=TestResults\HudRedesignV2-Lit`**: `LIT_SKILLS_AUDIT_PASS TestResults\HudRedesignV2-Lit`.
- **Pendências conhecidas:** nenhum bloqueio funcional nos fluxos auditados; as imagens do aviso de contato em runtime (`WARNING: Contato receptor ausente em Brawler Girl; usando centro visual do corpo`) continuam sendo comportamento esperado de fallback quando a ficha não define ponto receptor manual. `--cinematic-hud-audit` antigo não foi executado diretamente nesta última passada (coberto estruturalmente pelos mesmos contratos de `PlayerCardRect`, `EnemyCardRect`, `CoinArea` e `TotalRect`).

---

## 6. Arquivos principais em ordem de leitura (para a próxima IA)

1. **`Game/Scripts/IAPunk/IAPunkBattleArt.cs`**: geometria completa de `IAPunkHudSpace`, recortes `Cutout` (`Player`, `Rival`, `ClashLeft`, `ClashMid`, `ClashRight`, `RightTray`, `CardPlate`), `HandDrawnVitalsPlate`, `PortraitFrame`, `ConnectedClashHeader` e `Card`.
2. **`Game/Scripts/Cinematics/CinematicHudView.cs` & `CinematicHudView.Reference.cs`**: pacote `CinemaHudData`/`CinemaCardData` e renderização dos docks de Planejamento vs Clash conectado no combate.
3. **`Game/Scripts/Duel/DuelView.CinematicHud.cs` & `DuelView.ReferenceHud.cs`**: ponte entre `DuelSession.V2`, cache de retratos, posicionamento clicável dos controles e alternância entre Planejamento e Combate.
4. **`Game/Scripts/Cinematics/CombatFrameOverlay.cs` & `Game/Shaders/CombatFrameOverlay.gdshader`**: lógica e shader do Split-Screen / Mosaico dinâmico.
5. **`Game/Scripts/Lighting/DuelLitStage.cs` & `Game/Scripts/Lighting/LitSpriteAssetCache.cs`**: iluminação dinâmica 2D com `lit`.
6. **`Game/Scripts/Cinematics/CombatManagerView.Mosaic.cs` & `Game/Scripts/Cinematics/CombatDirectorV6.cs`**: ferramentas visuais, prévia em tela cheia e autor de coreografias.
7. **`Game/Scripts/GameApp.MosaicAudit.cs`, `GameApp.LitAudit.cs` & `Core/Duel/DuelSession.V2.cs`**: suítes de auditoria e regras determinísticas intocáveis.

---

## 7. Mensagem pronta para iniciar outra conversa

```text
Trabalhe em c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction-clash-v2 e leia primeiro c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction-clash-v2\Handoffs\HANDOFF-20261130-1425-checkpoint-geral.md.
Objetivo desta sessão: <descrever o próximo objetivo aqui>.
Use $godot-development-workflow (e $godot-ui-control / $game-ui-ux se mexer na UI, ou $pixelfx-godot-vfx se mexer em VFX). Dot-source `. .\Tools\Environment.ps1` antes de rodar `dotnet` ou `$Godot`. Preserve Core/RNG, fichas, saves, a arte recortada de oficina-referencia.png e as alterações em aberto. Não recarregue transcrições antigas e revalide os testes relevantes após editar.
```
