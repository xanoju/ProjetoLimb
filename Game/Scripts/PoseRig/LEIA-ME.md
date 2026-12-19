# Articulação de Poses 2D (`Game/Scripts/PoseRig/`)

## Para que serve (explicação simples)
É um editor de "boneco articulado 2D" dentro do estúdio de sprites. Permite pegar uma imagem parada do personagem, recortar as partes do corpo (braços, pernas, torso, cabeça — na mão ou com IA SAM/FLUX), marcar juntas e criar poses animadas para exportar novos frames.

## Como a programação funciona aqui
1. `RigDocument.cs` define o modelo imutável (`RigDocument`, `RigPart`, `PartTransform`, `RigPose`, `RigKey`) com árvore pai-filho de partes (`Matrices()` com detecção de ciclo), interpolação linear/angular (`Sample(ms)`) e amostragem por FPS (`FrameTimes()`).
2. `RigPixels.cs` manipula buffers RGBA e recortes (`RigRaster`/`RigCutout`); `RigJointPlanner.cs` planeja e preenche áreas atrás das juntas.
3. `RigStore.cs` salva/carrega `rig.json`, `source.png` e `layer-<id>.png` em `PrivateReview/PoseRigStudio/` verificando hashes SHA-256.
4. `PoseRigEditor*.cs` e `RigCanvas*.cs` fornecem pintura, recorte, pivôs, timeline e desfazer/refazer, acionando `VideoSpriteBackend` (`op = pose-rig-sam` / `pose-rig-inpaint`) quando o usuário pede recorte/preenchimento por IA local.

## Arquivos principais
- `PoseRigEditor.cs` e `RigCanvas.cs`: interface da janela de rig e interação no canvas.
- `RigDocument.cs`, `RigStore.cs`, `RigPixels.cs`: modelo hierárquico, persistência SHA-256 e pixels RGBA.

## Regras de ouro (não quebrar)
- A hierarquia de ossos precisa ser sempre acíclica (`Matrices()` valida ciclos).
- Verificar hashes SHA-256 no `RigStore` para não corromper camadas ao reabrir.
- Chamadas de IA (`SAM`/`FLUX`) devem passar pelo lock exclusivo do `VideoSpriteBackend`.
