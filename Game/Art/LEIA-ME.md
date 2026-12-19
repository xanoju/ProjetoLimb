# Artes Estáticas, Cenários e Manequins (`Game/Art/`)

## Para que serve (explicação simples)
Guarda as imagens fixas que constroem o visual do jogo: os fundos da arena em camadas 3D falsas (parallax), os moldes metálicos de botões e cartas da interface, os manequins cinzentos atrás do editor de animação e a configuração que liga quais lutadores entram no duelo padrão.

## Como a programação funciona aqui
1. **`IAPunk/`**:
   - `Environments/`: cenários `oficina.png`, `patio.png` e `ParallaxArena/` (`layer_0..4` + `parallax_manifest.json`), lidos por `IAPunkArt.cs` e `IAPunkParallaxArena.cs`.
   - `UI/`: atlases recortados pelo tema (`placas.png`, `cartas_moedas.png`, `oficina-referencia.png`).
2. **`PoseRig/`**: `mannequin_idle.png` e `mannequin_dash.png`, exibidos atrás dos frames no `CharacterStudio` como guia de escala e posição dos pés.
3. **`VideoDuel/library.json`**: mapeamento padrão de `player` (`"paladino_duelo"`) e `enemy` (`"brawler_robot"`), lido por `DuelVisualLibrary.Load(...)` (`clips.json` é o histórico legado).
4. **`Cinematics/UI/`** e **`Direction/`** e **`VisualLab/`**: frames de UI cinemática, fundos originais e arquivos de proveniência (`provenance.json`, `pose-provenance.json`).

## Arquivos principais
- `VideoDuel/library.json`: define `player` = `paladino_duelo` e `enemy` = `brawler_robot`.
- `IAPunk/Environments/ParallaxArena/parallax_manifest.json`: define profundidade e trava de chão da arena.
- `PoseRig/mannequin_idle.png` e `mannequin_dash.png`: guias visuais dos perfis de manequim.

## Regras de ouro (não quebrar)
- **Não mover `Art/IAPunk/`**: caminhos `res://Art/IAPunk/...` são referenciados em código (`IAPunkArt.cs`) e em presets JSON de `CombatPresentation/`.
- `VideoDuel/library.json` deve apontar sempre para lutadores existentes em `CharacterLibrary/`.
- Os sprites de personagens antigos foram removidos; não reintroduzir pastas de lutadores obsoletos aqui.
