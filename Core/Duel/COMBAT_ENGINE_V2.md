# Combat Engine V2 — contrato executável

`threadbound-v2` é o modo normal do Duel Mode. `duel-lab-v1` permanece disponível somente por `--legacy-duel`, para compatibilidade e regressão. BattleSession/campanha antiga não usam estas novas regras automaticamente.

## Rodadas e cartas

- Compra normal até 5; a recompensa de passiva pode ocupar um sexto espaço, conforme a decisão posterior do usuário. Não há sétimo espaço: recompensas excedentes ficam AVAILABLE.
- Limite de ações: `min(4, rodada)`. A sexta carta não concede ação adicional.
- As duas listas ordenadas de instâncias são congeladas antes de resolver. Oponente automático prioriza recompensas já disponíveis e depois a ordem da mão; todas as escolhas ocorrem no Core.
- Estados: DRAW_PILE, HAND, SELECTED, RESOLVING, DISCARD_PILE, AVAILABLE e EXHAUSTED. Cópias de uma skill têm IDs de instância diferentes.
- Embaralhamento Fisher–Yates usa IDuelRandom do Core; compras/reciclagens não criam instâncias. RESOLVING nunca é reciclado.
- Ao encerrar, usadas e não usadas vão ao cemitério; retenção explícita volta à mão. EXHAUSTED só é usado se a recompensa assim foi configurada.
- Recompensa recebida após as seleções não interrompe a resolução. Configure retenção se uma carta adicionada durante a resolução deve sobreviver ao descarte final.
- Carta sem par: resolve sem oposição, com guarda e condições existentes. Empate na soma final: sem ataques. Ambas as decisões foram confirmadas pelo usuário.
- Stagger pode impedir uma carta previamente selecionada: registra CardSkipped, não CARD_PLAYED. Não se inventam regras de interrupção adicionais.

## Comparação e ataque

Cada moeda: `base + modificador da face + PowerModifier explicitamente ativo`. Sem modificadores passivos, é exatamente `base + modificador da face`.

Compare ordinais 1×1, 2×2… uma única vez. Menor valor é destruído. Empate preserva ambas, sem relançar. Moeda sem par é lançada uma vez e preservada. Soma final inclui apenas sobreviventes, incluindo as de uma carta que perdeu.

O vencedor executa um golpe por sobrevivente, em ordem original, com a face e o valor já determinados. CoinAction reapresenta o resultado: não chama RNG. Cada Hit é entregue à apresentação no marcador de impacto. HP zero encerra as ações; não se agenda finisher contra um morto.

Dano V2 mantém os grupos defensivos já definidos (resistências, defesa/ofensa, escudo, stagger e modificadores explícitos). Retira o bônus automático de 3% por troca e o dano mínimo do perfil V1. Resultado: `floor(max(0,poder) * max(0,1+grupo_estático) * max(0,1+grupo_dinâmico) * (1-redução))`; depois escudo e limite do HP. Não aplica bônus de Clash/ofensa ao cálculo da comparação.

## Animação por resultado — atualização solicitada

A configuração editável por moeda é:

| Slot | Utilização |
|---|---|
| heads / CARA | Golpe pós-Clash daquela moeda, se sua face real foi CARA |
| tails / COROA | Golpe pós-Clash daquela moeda, se sua face real foi COROA |
| victory / VITÓRIA | Ataque durante a comparação vencida; também usado nos dois lados de um empate |
| destroyed / DERROTA | Defesa/falha/reação na comparação perdida; alias CLI `defeat` |

A face real é preservada mesmo quando a animação é escolhida pelo resultado. Três moedas permitem 12 associações independentes após a atualização de vitória/derrota. Os nove slots anteriores continuam compatíveis; destroyed não foi apagado nem renomeado no arquivo.

Cada slot aceita biblioteca Ready e seu próprio `<slot>_timing`: speed, duration_seconds, start_frame, end_frame, impact_frame, pause_seconds, scale, offset_x, offset_y. No Clash, o trecho anterior ao impacto é sincronizado ao contato comum; cada cauda posterior usa seu tempo local e pode terminar/ficar no último frame antes da outra. A duração compartilhada acomoda ambas. O combo pós-Clash usa o timing próprio sem um novo preparo.

Ausência de victory usa ataque CARA como fallback; ausência de defesa usa pose segura. Esses reparos são em memória, com avisos; não sobrescrevem a ficha original. O editor permite substituir os fallbacks.

## Passivas suportadas

Eventos públicos: COIN_ROLLED, COIN_HEADS, COIN_TAILS, COIN_DESTROYED, COIN_SURVIVED, CLASH_WON, CLASH_LOST, CLASH_TIED, DAMAGE_DEALT, DAMAGE_TAKEN, CARD_PLAYED, TURN_STARTED, TURN_ENDED, CHARACTER_DEFEATED.

A face original usa estado PENDING. O estado final usa DESTROYED/SURVIVED nos eventos correspondentes. Para contar caras preservadas, assine COIN_SURVIVED e filtre Face=HEADS. Isso também funciona para o perdedor do Clash. Assinar dois eventos distintos pode contar duas ocorrências; não há deduplicação semântica inventada.

Condições ALL/ANY, Eq/NotEq/Gte/Lte. Campos: Actor/Target (Self/Enemy), Element, Face, CoinState, CoinValue, CoinIndex, Survivors, CardId, ClashOutcome, Amount, Round, Hp, Sp. Sem Actor explícito, conta eventos do dono da passiva. Elemento de fogo é Ember na representação pública.

Ações realmente executadas:

- UnlockCard e StoreCard: guardam uma instância, trazida à mão por escolha do usuário.
- AddCardToHand: adiciona imediatamente, inclusive no sexto espaço; se os seis estiverem ocupados, guarda para quando houver espaço.
- Shield, Sanity.
- ReduceIncomingDamage: última regra correspondente define a redução, sem multiplicação implícita.
- PowerModifier: substitui o modificador ativo; valores já lançados não são reescritos retroativamente.
- Transform: troca o Idle por uma animação da própria ficha; não reconstrói automaticamente um conjunto inteiro de ataques nem altera atributos implicitamente.
- PreventDefeat: cargas ativas antes do golpe mantêm 1 HP em vez de derrota; não é cura arbitrária nem recuperação após morte.

Modificadores aceitam duração Clash, Turn ou Battle. Contadores têm Goal, Increment, Repeatable, Activation (Automatic/Manual), Consume, ConsumeOn (Activation/CardPlayed/Never), Reset e Persistence (Battle/Campaign). Operações, eventos e comparações desconhecidos são rejeitados. Não há suporte universal a scripts arbitrários, transformação completa de forma, reações recursivas ou interrupções.

Persistência Campaign salva contadores e recompensas pendentes, por personagem, em Game/CombatProgression; arquivos anteriores recebem backup. Restauração ocorre antes de TURN_STARTED. A campanha antiga permanece separada.

## Dados compartilhados

Character Library continua no documento v1, com extensão opcional combat_v2. `combat_v2.deck` contém `{id, skill_id}` referindo skills da mesma ficha. `passives[].rules` contém a definição tipada validada por CombatV2Validation; nomes/descrições externos continuam editáveis. IDs de carta nas condições e recompensas são traduzidos para IDs do catálogo automaticamente.

Skills adicionam heads_modifier, tails_modifier, element, physical, retain, special, effects e evolution. `evolution` é metadado: não inventa níveis, custos ou regras de campanha. Novos campos não apagam referências de animação, frames, timings, lore, sombras ou corpo.

A migração em memória de uma ficha antiga cria uma instância por carta normal e traduz a passiva especial antiga para regra genérica. Abrir DECK/PASSIVAS materializa defaults editáveis; Salvar persiste. Não se criam cópias extras para completar cinco artificialmente.

Use o Character Editor visual: DECK · V2; DADOS DA CARTA; CARA/COROA/VITÓRIA/DERROTA; Timing; PASSIVAS. Em DECK, HP/SP/DEFESA abre atributos e limiares. O mesmo CharacterLibrary/CharacterCombatV2 valida o CLI e o jogo.

## Pausa interativa e janelas de reação (Janelas A e B)

Implementado em `Core/Duel/CombatV2Data.cs`, `DuelSession.V2.cs` e `DuelSession.V2Passives.cs`. Permite interromper o Clash de forma determinística para ativar passivas reativas (jogador e inimigo), sem alterar o RNG nem reabrir a escolha de cartas.

### API de resolução passo a passo
- `StartResolveSelected(bool interactiveReactions = true)`: congela as seleções e inicia a resolução; quando `interactiveReactions == true`, para nas janelas elegíveis com `Phase = "Reaction"` e `PendingReaction` preenchido.
- `ResolveSelected()`: atalho legado sem pausas interativas (`interactiveReactions: false`).
- `ResolveReaction(string? passiveId)`: aplica a passiva elegível (ou `null` para pular) e retoma a resolução até a próxima janela ou fim da rodada.
- `ResolveRemainingWithoutReactions()`: pula todas as janelas restantes e conclui a rodada.
- `PendingReaction` (`ReactionWindowView`): informa `Window` (`"Exchange"` ou `"PreDamage"`), `CardIndex`, `Exchange`, `WinnerActor`, `PlayerCoinId`, `EnemyCoinId` e `EligiblePlayerPassives`.

### Modos de ativação e gatilhos
- `Activation`: `"Automatic"`, `"Manual"` (somente no planejamento via `ActivatePassive`), `"ClashReaction"` (Janela A) ou `"PreDamageReaction"` (Janela B).
- `ReactionTrigger`: `"Any"`, `"OnExchangeLost"`, `"OnExchangeWon"`, `"OnExchangeTie"`, `"OnClashWon"`, `"OnClashLost"`.

### Janela A — Reação durante a troca de moedas (`Exchange` / `ClashReaction`)
- Dispara **após** cada comparação `1×1`, `2×2`... ser resolvida, se houver passiva `ClashReaction` elegível (no máximo 1 reação por troca por ator).
- Nova operação suportada: **`DestroyOpponentCoin`** — destrói a moeda adversária ainda viva daquela troca (`CoinDestroyed` + evento `COIN_DESTROYED`), recalcula a soma das moedas sobreviventes e agenda uma contra-ação visual extra no palco (`ClashDirector` / `DuelView.ClashChoreography`).
- Inimigos também avaliam e disparam passivas reativas automaticamente na mesma janela.

### Janela B — Reação pré-dano (`PreDamage` / `PreDamageReaction`)
- Dispara **após** a definição do vencedor do Clash (momento da aura de vitória e do Cut-in Cinematográfico) e **antes** da fase de dano.
- Suporta `PowerModifier` com efeito imediato em **`PreDamagePowerBonus`** nas moedas sobreviventes (sem relançar RNG), além de `Shield`, `ReduceIncomingDamage`, `PreventDefeat`, `Sanity`, `Transform` e ações de carta.

### Modo contínuo vs. pausado
- Se o ator não tiver nenhuma passiva reativa elegível na janela, ou se `interactiveReactions == false` (modo automático/contínuo), a resolução segue sem pausar.

