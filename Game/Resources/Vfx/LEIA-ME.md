# Almoxarifado de Efeitos VFX (`Game/Resources/Vfx/`)

## Para que serve (explicação simples)
É onde ficam salvos os efeitos visuais (explosões, faíscas, raios, cortes) gerados no **VFX Studio**, já transformados em imagens quadro a quadro prontas para serem coladas dentro dos golpes dos personagens e exibidas no duelo sem pesar na placa de vídeo.

## Como a programação funciona aqui
1. **`Exports/<pacote>/`**: saída bruta de `PixelFxBridge.ExportSpriteSheet(...)`, contendo o spritesheet completo (`.png`) e os metadados (`.json`) gerados pelo `pixelfx/bake/baker.gd`.
2. **`Frames/<pacote>/`**: PNGs individuais fatiados frame a frame (`000.png`, `001.png`...). Sempre que um pacote é exportado (ou ao abrir o seletor de VFX no `CharacterStudio.Vfx.cs`), `PixelFxBridge.EnsureExportedFramesSliced(...)` garante que os frames individuais existam aqui.
3. **`Presets/`**: criada automaticamente quando o usuário salva receitas personalizadas (`VfxPresetData`) dentro do VFX Studio.
4. No jogo e no editor, `FrameVfxDrawing.cs` carrega esses PNGs com cache de TTL curto (`0,5s`), enquanto as fichas JSON em `CharacterLibrary/` guardam os caminhos `res://Resources/Vfx/Frames/<pacote>/NNN.png`.

## Arquivos principais
- `Frames/impacts_subtle-jab-pop/000..004.png`: efeito padrão carregado por `FrameVfxDrawing.LoadDefaultYellowCollisionFrames()` para colisões amarelas explícitas no duelo.
- `Exports/<pacote>/` e `Frames/<pacote>/`: os 19 pacotes procedurais prontos para uso nas skills.

## Regras de ouro (não quebrar)
- **Não apagar pacotes usados nas fichas:** `brawler_robot.json` e `paladino_duelo.json` referenciam diretamente caminhos `res://Resources/Vfx/Frames/...`.
- **Origem 100% procedural:** novos VFX devem nascer do pipeline `pixelfx` + `ExportSpriteSheet`, nunca de PNGs desenhados à mão ou por difusão.
- **Sempre manter `Frames/` fatiada:** é dela que o seletor do Editor de Personagens e o `FrameVfxDrawing` no duelo leem.
