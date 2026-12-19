# Editor de Personagens e Skills (`Game/Scripts/CharacterEditor/`)

## Para que serve (explicação simples)
É a oficina completa de criação de lutadores (`CharacterStudio`). Nela se monta a ficha (nome, HP, SP, passivas reativas e manuais), o deck V2, os cards de skills, o visual das cartas, a cor-base/aura do personagem, o enquadramento do Cut-in Cinematográfico, os frames de cada moeda (`CARA`, `COROA`, `VITÓRIA`, `DEFESA`), pontos de colisão, sons, luzes, VFX por frame e configurações de corpo/sombra.

## Como a programação funciona aqui
1. `GameApp.CharacterEditor.cs` abre o `CharacterStudio` (ou `OpenInlineSpriteModal(...)` quando chamado inline pelo Diretor V6).
2. **`CharacterStudio` (`partial class`):** separado por responsabilidade — base (`CharacterStudio.cs`), estrutura da oficina (`Workbench.cs`), edição de fichas/skills e cópia de moedas (`Editing.cs`), visual da carta (`CardVisual.cs`), cor-base e aura (`ThemeColor.cs`), Cut-in Cinematográfico (`CutIn.cs`), timeline/contatos/fantasmas da moeda (`CoinAnimationEditor.cs`), luzes (`CoinLights.cs`), VFX no sprite (`Vfx.cs`), timing (`Timing.cs`), corpo/sombras (`Body.cs`, `Shadows.cs`), cartas/passivas V2 incluindo `ClashReaction`, `PreDamageReaction` e `DestroyOpponentCoin` (`CombatV2.cs`), biblioteca/vídeo (`ReadyAnimations.cs`, `AnimationLibrary.cs`, `Video.cs`) e prévia (`SharedPreview.cs`).
3. **`CharacterLibrary.cs`:** lê, valida (`Validate`, incluindo arquivos `res://`), salva rascunhos (`SaveDraft`) com escrita atômica e backup prévio em `.preservation/CharacterLibrarySaves/`.
4. **Ponte com o combate:** `CharacterCombatV2.cs` injeta skills normais em `combat_v2.deck` e compila cards `passive`; `EditorDuelCatalog.cs` e `DuelVisualLibrary.cs` registram as fichas e chaves visuais (`CoinKey`, `VictoryKey`, `DestroyedKey`) no `DuelCatalog` do Core.

## Arquivos principais
- `CharacterStudio.cs`, `CharacterStudio.Editing.cs`, `CharacterStudio.CoinAnimationEditor.cs`, `CharacterStudio.CombatV2.cs`.
- `CharacterStudio.CardVisual.cs`, `CharacterStudio.ThemeColor.cs`, `CharacterStudio.CutIn.cs`.
- `CharacterLibrary.cs`, `CharacterCombatV2.cs`, `EditorDuelCatalog.cs`, `DuelVisualLibrary.cs`, `CharacterAnimationImport.cs`.

## Regras de ouro (não quebrar)
- **Independência total de moedas/faces:** editar `COROA` nunca altera `CARA` ou `VITÓRIA`; toda mutação passa por `EditableCoinAnimation()`.
- **Reaproveitamento explícito via `CopyAnimationContent`:** deep-clone preservando `id`/`name` do destino e regenerando IDs internos e eventos do diretor.
- **Deck V2 e rascunhos:** skills normais entram automaticamente em `combat_v2.deck` (`EnsureSkillInV2Deck`), `passive` fica fora da mão; `Salvar ficha` precisa continuar aceitando rascunhos incompletos (`SaveDraft`).
- **Enquadramento por frame:** usar `SingleFrameFitArea` para que adicionar/remover frames nunca redimensione os demais.
