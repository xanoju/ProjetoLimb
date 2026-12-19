# Estúdio de Extração de Sprites e Vídeo (`Game/Scripts/VideoSpriteStudio/`)

## Para que serve (explicação simples)
Transforma vídeos (`.mp4`) ou pastas de imagens em sequências de sprites recortados com fundo transparente. Permite escolher os melhores quadros, remover o fundo com IA local, limpar bordas com pincel, adicionar fantasmas (afterimages), abrir o `PoseRig` e enviar a animação pronta direto para a ficha do personagem.

## Como a programação funciona aqui
1. Abre de forma autônoma pelo menu (`GameApp.SpriteStudio.cs`) ou acoplado ao `CharacterStudio` (retornando `Applied(manifestPath)` para `CharacterAnimationImport.Apply`).
2. `VideoSpriteBackend.cs` grava jobs JSON em `PrivateReview/VideoSpriteJobs/` e executa scripts Python em `Tools/VideoSpriteStudio/` (`studio.py`, `pose_sam.py`, `pose_sam31.py`, `pose_inpaint.py`), lendo progresso via `stderr` e resultado via `stdout`.
3. `VideoSpriteStudioView*.cs` gerencia sessão (`session.json`), seleção de frames, timeline, alinhamento (`Transform.cs`), fantasmas (`Ghosting.cs`, `AfterimageDrawing.cs`) e pilha de Undo.
4. `SpriteEnginePanel.cs` faz o recorte não-destrutivo via IA local (ComfyUI em `localhost/127.0.0.1` portas 8188–8192 ou modelos locais) e aplica refino/contorno em CPU via `Threadbound.Presentation.SpriteMaskRefinement`.

## Arquivos principais
- `VideoSpriteStudioView.cs` e `VideoSpriteCanvas.cs`: janela principal e canvas interativo.
- `VideoSpriteBackend.cs`: ponte assíncrona C# ↔ scripts Python locais.
- `SpriteEnginePanel.cs`: remoção de fundo e refino de máscara não-destrutivo.

## Regras de ouro (não quebrar)
- `VideoSpriteBackend` nunca pode encerrar um ComfyUI externo do usuário (somente helpers efêmeros).
- `SpriteEnginePanel` só pode conectar em `localhost` / `127.0.0.1`.
- Refinos de borda/contorno nunca devem alterar máscara base nem deslocar âncoras ou pés.
