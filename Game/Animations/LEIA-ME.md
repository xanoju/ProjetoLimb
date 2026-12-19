# Biblioteca de Animações Prontas (`Game/Animations/`)

## Para que serve (explicação simples)
Funciona como uma prateleira de animações já montadas: guarda os clipes base da biblioteca de moedas do Godot e pacotes prontos (PNGs + tempos por quadro) que você pode aplicar com um clique em qualquer personagem no editor.

## Como a programação funciona aqui
1. **`Duel/CoinLibrary.tres`**: recurso `AnimationLibrary` nativo do Godot que fornece a estrutura de seções e marcadores (`reveal`, `contact`/`impact`, `transition`) usados pelo `CoinMotionRig`.
2. **`Ready/<pacote>/`**: pacotes exportados pelo `PoseRig` / `VideoSpriteStudio` no formato `"video-sprite-animation"` (contendo `animation.json`, `animation.tres`, `manifest.json`, `spritesheet.png`, `preview.gif` e `frame-*.png`). Atualmente abriga 2 pacotes prontos da BRAWLER ROBOT.
3. O botão **Escolher animação pronta** (`CharacterStudio.ReadyAnimations.cs`) e os diálogos de sprites do editor leem `animation.json` via `CharacterAnimationImport.ReadValidated(...)`.
4. **`ExtractedSprites/`**: guarda `batch_report.json` de extrações históricas.

## Arquivos principais
- `Duel/CoinLibrary.tres`: biblioteca base de clipes para sincronização de marcadores do duelo.
- `Ready/animation-*/animation.json` e `manifest.json`: pacotes prontos validáveis no editor.

## Regras de ouro (não quebrar)
- Todo pacote em `Ready/` deve passar por `CharacterAnimationImport.ReadValidated(...)` (PNG RGBA de canvas uniforme e durações válidas).
- Não misturar aqui animações de personagens fora do elenco ativo.
