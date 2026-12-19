# Palco da Luta em Tempo Real (`Game/Scripts/Duel/`)

## Para que serve (explicação simples)
É a arena onde a batalha acontece de verdade. Desenha os dois lutadores frente a frente, as cartas em sockets quadrados para arrastar e soltar, as moedas girando, a câmera dinâmica, as auras espirais, o Cut-in cinematográfico, as partículas atmosféricas do mapa, os rastros de velocidade e os sons de cada golpe.

## Como a programação funciona aqui
1. **`DuelView`** (`Control`, dividido em **41 arquivos `partial class`**) é a tela principal de combate.
2. No `_Ready()`, carrega o catálogo (`duel.json`) + fichas de `paladino_duelo` e `brawler_robot` via `EditorDuelCatalog`, cria a sessão do `Core` (`DuelSession`), inicializa `DuelLitStage`, prepara os `CoinMotionRig`s em modo manual e monta o `ClashDirector`.
3. Ao confirmar cartas, chama `Session.StartResolveSelected(interactiveReactions)` no `Core` para obter a lista imutável de `DuelEvent`, e `StartDirectedPlayback()` transforma esses eventos em `AnimationStep` (via `Presentation`) e `ClashTimeline`.
4. A cada quadro (`_Process`), `TickDirector` avança as animações, `DuelView.RulerChoreography` posiciona os lutadores na régua (`-4/+4`, `-1/+1`, `+0`), `DuelView.DynamicCamera` enquadra ambos e `DuelView.VideoActors` exibe os frames, dispara VFX (`FrameVfxDrawing`) e toca áudio sincronizado.

## Arquivos principais
- `DuelView.cs`, `DuelView.Director.cs`, `DuelView.CombatV2.cs`: entrada da cena, ciclo de playback, Janelas A/B de reação e entrega de eventos.
- `DuelView.RulerChoreography.cs` e `DuelView.ClashChoreography.cs`: régua de distância, dash sincronizado, knockback, impactos e contra-ação visual de `DestroyOpponentCoin`.
- `DuelView.VideoActors.cs`: resolução de frames, fase de defesa/dano e roteamento de áudio por frame.
- `DuelView.ReferenceHud.cs`, `DuelView.ResponsiveHud.cs`, `DuelView.CinematicHud.cs`: HUD industrial IAPunk, sockets quadrados drag-and-drop e **Cut-in Cinematográfico**.
- `DuelView.ThemeAndAura.cs` e `DuelView.BattleAtmosphere.cs`: cor-base + aura espiral por personagem e partículas atmosféricas vindas do clima do mapa.
- `DuelView.SlashWipe.cs` e `DuelView.MotionTrail.cs`: transição em 2 fases e rastro fantasma determinístico.
- `DuelView.LitAtmosphere.cs`, `DuelView.DynamicCamera.cs`, `DuelView.Speed.cs`, `CoinMotionRig.cs`.

## Regras de ouro (não quebrar)
- **Reprodutor visual puro:** nunca alterar RNG, resultados de moeda ou dano calculados pelo `Core`.
- **Dash seco e teleporte:** ambos saem juntos (`ComputeSharedDashPrepEnd`), colidem juntos no `+0` (`collideAt = 0.95f`), mantêm pés/sombras alinhados (`<= 1px`) e escala estável (`Dash/Idle ≈ 1.0x`), e **teleportam** instantaneamente para `-1/+1` no início de `Combat`.
- **Áudio estrito do card ativo:** zero tons procedurais (`PlayTone` removido); só toca áudio acoplado ao card ativo (`IsSkillCardAudioKey`), sem clipes legados ou defesa emprestada, usando a aba **`VITÓRIA`** da moeda na fase de dano.
- **Memória e camadas:** `DisposeDuelTextures()` limpa texturas ao recarregar; `DuelHudLayer` fica na Layer 30 (acima da Layer 10).

## Duelo V2 · modo de reprodução e reações
- No planejamento, o painel do aliado fica acima do retrato inferior esquerdo e o rival abaixo do retrato superior direito; as cartas são arrastadas para até `min(4, rodada)` sockets quadrados.
- O botão de modo ou a tecla **`T`** alterna entre contínuo e pausado (`duel-presentation.json` salva a preferência e velocidade).
- **Janela A (`Exchange` / `ClashReaction`):** no modo pausado ou quando há passiva elegível, para após a comparação com as duas faces e o vencedor visíveis; permite disparar reação (ex.: `DestroyOpponentCoin`, com contra-ação extra) ou avançar com **`Espaço`** / **Seguir**.
- **Janela B (`PreDamage` / `PreDamageReaction`):** após o desfecho do Clash, dispara a **aura de vitória** (`AuraVitoriaClash`) e o **Cut-in Cinematográfico** do vencedor; se houver passiva pré-dano elegível, pausa antes da fase de dano. **`P`** mantém pausa manual e **`S`** pula o restante.
- Auditorias principais: `--capture-clash --audit-step-mode`, `--dash-slash-audit=<dir>`, `--clash-choreography-audit=<dir>`, `--passive-vfx-audit=<dir>`.
