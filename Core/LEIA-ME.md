# Juiz e Livro de Regras (`Core/`)

## Para que serve (explicação simples)
É o "juiz matemático" do jogo. Decide pontos de vida (HP), sanidade (SP), lançamentos de moeda (`CARA` / `COROA`), vencedor de cada choque de golpes (Clash), janelas de reação, dano final, escudos, atordoamento (stagger) e ativação de passivas — totalmente cego para gráficos, animações ou sons.

Contrato completo do combate V2: [Core/Duel/COMBAT_ENGINE_V2.md](Duel/COMBAT_ENGINE_V2.md).

## Como a programação funciona aqui
1. A tela de duelo (`DuelView`) não calcula combate sozinha: ela chama `StartResolveSelected(bool interactiveReactions)` (ou `ResolveSelected()` sem pausas) dentro de `DuelSession`.
2. `DuelSession` executa toda a rodada de forma determinística usando `IDuelRandom` e as fórmulas de `DuelMath`.
3. A saída é uma lista imutável de acontecimentos (`IReadOnlyList<DuelEvent>`: `SelectionsCommitted`, `SkillsPrepared`, `ExchangeStarted`, `CoinRolled`, `ExchangeResolved`, `CoinDestroyed`, `ClashReaction`, `PreDamageReaction`, `AttackStarted`, `DamageApplied`, `PassiveTriggered`, `RoundEnded`).
4. Nas **Janelas A (`Exchange`) e B (`PreDamage`)**, se houver passiva reativa elegível (`ClashReaction` / `PreDamageReaction`, incluindo `DestroyOpponentCoin`), o `Core` pausa em `Phase = "Reaction"` com `PendingReaction` até receber `ResolveReaction(string? passiveId)` ou `ResolveRemainingWithoutReactions()`.
5. Cada evento carrega um retrato completo do estado naquele instante (`DuelSnapshot`), que o lado visual vai revelando conforme as animações atingem os marcadores de impacto.
6. `ClashTimelineBuilder` (`Core/Duel/ClashTimeline.cs`) empacota a sequência de trocas em um contrato para o `ClashDirector`.

## Arquivos principais
- `Core/Duel/DuelSession.cs`, `DuelSession.V2.cs`, `DuelSession.V2Passives.cs`, `DuelSession.Persistence.cs`: motor da partida, regras V2, janelas de reação e persistência `Campaign`.
- `Core/Duel/CombatV2Data.cs`: modelos e validação de Deck V2, passivas reativas, `ReactionWindowView` e `DestroyOpponentCoin`.
- `Core/Duel/ClashTimeline.cs`: contrato determinístico da linha do tempo do Clash.
- `Core/Duel/DuelData.cs` e `DuelMath.cs`: definições de skills/lutadores e cálculos matemáticos.

## Regras de ouro (não quebrar)
- **Zero dependência de Godot:** nada de `Node`, `Texture2D`, `AudioStream` ou relógio visual aqui dentro.
- **Fonte única da verdade:** nenhuma tela de duelo, editor ou diretora visual pode recalcular dano, chance de moeda ou resultado fora do `Core`.
- **Determinismo:** mesma `seed` + mesmas escolhas/reações precisam gerar exatamente a mesma sequência de `DuelEvent`.
