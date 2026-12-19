# Cérebro Matemático da Apresentação (`Presentation/`)

## Para que serve (explicação simples)
É a camada que traduz os números frios do combate e as fichas dos personagens em planos visuais exatos — calculando quando o golpe acerta, onde a sombra fica no chão, como a câmera se mexe, qual preset de vento/aura/cut-in usar e como os frames escalam — sem precisar abrir a janela do Godot.

## Como a programação funciona aqui
1. Projeto .NET puro (`Threadbound.Presentation.csproj`) que referencia apenas `Threadbound.Core` e **não** referencia o Godot.
2. **Sequenciamento do duelo:** `CoinAnimationDirector` e `SimultaneousClashPresenter` transformam `IReadOnlyList<DuelEvent>` do `Core` em `List<AnimationStep>`, agrupando trocas simultâneas, suportando contra-ações de reação e empurrando `@passive` para depois da fase de dano.
3. **Leitura de fichas e frames:** `CharacterAnimationProfile` e `AnimationUsagePlan` garantem que Editor, CLI e Duelo leiam exatamente os mesmos recortes (`start_frame`..`end_frame`), sons por fase (`sound_clash`/`sound_damage`), múltiplos impactos, eventos do diretor e deep-clone entre moedas (`CopyAnimationContent`).
4. **Contratos de efeitos, HUD e estética:** câmera (`DynamicTwoTargetCamera`), posicionamento (`DuelPositionController`), direção de Clash (`ClashChoreographyController`), clima/partículas (`BattleAtmosphereParticles`), biblioteca de 17 ventos/Clash Bursts (`BattleWindLibrary`), estilo visual das cartas (`CardVisualStyle`), Cut-in (`CharacterCutInSettings`, `CutInFocus`), cor tema (`CharacterThemeColor`), preferências de playback (`DuelPlaybackPreferences`), sombras (`FighterShadows`), luzes (`SkillLightDefinition`), fantasmas (`AfterimageDefinition`), VFX (`FrameVfxDefinition`), atmosfera (`DuelLitAtmosphere`), mosaico (`CombatMosaicSettings`), rastro (`MotionTrailSettings`), HUD cinemático (`CinematicHudSettings`), corpo/máscara/contatos (`CharacterBodySettings`, `SpriteMaskRefinement`, `VisualContactAlignment`) e modelos do Art Studio (`ArtStudioModels`).

## Arquivos principais
- `CharacterAnimationProfile.cs` e `AnimationUsagePlan.cs`: perfil de animações, variantes de moeda, eventos e cálculo tempo ↔ frame.
- `CoinAnimationDirector.cs`, `SimultaneousClashPresenter.cs`, `AnimationDefinitions.cs`: fila de etapas (`AnimationStep`) e definições de clipes.
- `CombatCinematics.cs`, `ChoreographyAuthoring.cs`, `ClashChoreographyController.cs`, `DynamicTwoTargetCamera.cs`, `DuelPositionController.cs`: câmera, arena, receitas, régua e atores.
- `BattleWindLibrary.cs`, `BattleAtmosphereParticles.cs`, `CharacterCutInSettings.cs`, `CutInFocus.cs`, `CharacterThemeColor.cs`, `CardVisualStyle.cs`, `DuelPlaybackPreferences.cs`.
- `FrameVfxDefinition.cs`, `SkillLightDefinition.cs`, `AfterimageDefinition.cs`, `MotionTrailSettings.cs`, `FighterShadows.cs`, `ArtStudioModels.cs`.

## Regras de ouro (não quebrar)
- **Zero dependência de Godot:** isso permite validar tudo em sub-segundo no projeto `Tests/` e nos projetos auxiliares de teste.
- **Mesmo contrato no Editor e no Duelo:** nunca duplicar regras de leitura de ficha JSON no `DuelView` ou no `CharacterStudio` — centralize e valide aqui.
- **Passivas no fim da fila:** `@passive` só entra após a resolução de Clash e fase de dano, e somente se o ator estiver vivo.
