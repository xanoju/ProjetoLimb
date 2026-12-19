# Video to Sprite Studio · protocolo v1

Ferramenta local compartilhada pelo Character & Skill Editor e por agentes. Não faz downloads, instalações, chamadas de API nem upload das mídias. Não modifica o SpriteForge externo. Os originais são somente lidos.

## Uso visual

1. Abra `OpenCharacterEditor.cmd`. Escolha personagem, skill, moeda e CARA/COROA.
2. Clique **Vídeo / GIF** abaixo dos sprites, ou **VIDEO TO SPRITE STUDIO** na barra lateral. Para Idle, abra **Prévia do Idle → Importar animação de vídeo/GIF**. O destino aparece no topo do Studio.
3. Arraste do Explorador para a janela do Studio um MP4, GIF, AVI ou WebM, ou vários PNGs. Também é possível usar os botões de importação: no Windows, eles abrem o seletor nativo do sistema. PNGs arrastados são ordenados pelo nome. Confira resolução, FPS, duração e quantidade. A reprodução é dos frames decodificados, sem áudio.
4. Use o slider da timeline, as páginas de miniaturas e os botões de frame. O trecho visual usa números a partir de **1**, inclusive. A API usa índices a partir de **0**. Para PNG, a ordem é a ordem entregue pelo seletor; confira a timeline.
5. Escolha uma quantidade e use **Por movimento** ou **Por IA + movimento**, ou adicione frames/trecho manualmente. **Substituir pelo frame atual** troca o slot selecionado, preservando sua duração. As setas de ordem movem o slot. Clique em um slot para alterar duração e impacto.
6. Em **Recorte · IA**, escolha segmentação. Para fundo verde sólido, chroma key é normalmente mais apropriado. A opção de suprimir a cor do fundo é separada e pode alterar cores legítimas semelhantes. Uma região desenhada restringe o sujeito; ela é estática para o trecho inteiro. Gere sprites antes de retocar uma máscara pelo pincel.
7. Em **Canvas · pixel**, configure tamanho, origem, margem, modo A/B e pixel art. A mesma escala é usada em todos os frames. A origem por frame pode ser marcada nos pés. Alinhar Y é opcional, pois pode remover saltos.
8. Clique **PREPARAR SPRITES**, revise lado a lado, use zoom/onion skin e leia **Revisão**. Mudanças invalidam o resultado até um novo processamento.
9. **APLICAR À ANIMAÇÃO** atualiza apenas a animação de destino na ficha em memória. Use **Salvar personagem** para persistir. O editor mantém o histórico existente de fichas.

**Salvar sessão** salva seleção, ajustes e caminhos das máscaras; **Abrir sessão** permite retomar. Fechar cancela o trabalho em andamento; salve ajustes manuais antes de fechar. Importar outra mídia cria outra sessão. Não existe descarte automático dos arquivos intermediários.

## Dependências existentes

Python 3 com Pillow, NumPy, OpenCV, imageio-ffmpeg; ONNX Runtime e o arquivo U²-Net são necessários somente para IA. A validação desta instalação usou Python 3.13, Pillow 11.3, NumPy 2.2.6, OpenCV 4.11, ONNX Runtime 1.26, FFmpeg 7.1 e Godot 4.6 .NET. Nenhuma dependência foi instalada para esta entrega.

O bridge Godot executa `VSS_PYTHON`, ou `python` do PATH. O modelo padrão é `~/.u2net/u2net.onnx`, substituível por `VSS_U2NET_MODEL`. O backend não baixa modelos. Se faltar IA, escolha chroma/alpha/GrabCut ou configure explicitamente um modelo existente. U²-Net roda localmente em CPU; esse limite de threads é de processamento local e não de cota de agentes.

## Automação JSON

Na raiz do projeto:

```powershell
python Tools/VideoSpriteStudio/studio.py request.json
```

Um pedido JSON UTF-8 por execução; retorno JSON no stdout e progresso JSON no stderr. Sucesso: `ok: true`; falha: `ok: false`, `error`, código 1. Use os caminhos absolutos retornados. Não concatene comandos de shell a partir dos nomes de arquivos.

| `op` | Campos | Resultado |
|---|---|---|
| `doctor` | nenhum | Python, FFmpeg, modelo local disponível, capacidades |
| `import` / `extract` | `source` ou `sources`; `fps` opcional para PNG, padrão 24 | `session`, `data` com frames/PTS/thumbs |
| `load` | `session` | sessão e resultado, somente se receita ainda corresponder |
| `save` | `session`, `settings`, `selected` opcionais | salva com histórico; permite seleção vazia |
| `analyze` / `analyze-poses` | `session`, `count`, `method: motion ou ai`, ajustes opcionais | seleção cronológica e avisos |
| `select` | `session`, `selected` | seleção explícita validada, ordem preservada |
| `process` | `session`, ajustes opcionais | PNGs, máscaras, manifesto e avisos |
| `remove-background` / `align` / `pixel-art` | mesmos campos de `process` | aliases: executam a receita completa |
| `validate` | `manifest` | `valid`, `errors` |
| `export` | `manifest`, `destination` opcional, `columns` opcional | PNGs/sheet/GIF/SpriteFrames e manifesto |

`destination` deve ser uma **pasta nova**. O padrão cria uma subpasta única. Não sobrescreve exportações. `validate` pode retornar `ok: true, valid: false`: examine ambos os campos.

### Exemplo ponta a ponta

Cada bloco é um pedido separado. Substitua os caminhos pelos retornados na etapa anterior.

```json
{"op":"import","source":"C:/MinhaMidia/ataque.mp4"}
```

```json
{"op":"analyze","session":"C:/.../session.json","count":8,"method":"ai","settings":{"roi":[100,30,500,600]}}
```

```json
{"op":"process","session":"C:/.../session.json","settings":{"segmentation":"u2net","mode":"in_place","lock_y":false,"output_size":[128,128],"origin":[0.5,0.85],"scale":1,"padding":4,"impact_index":3,"despill":false}}
```

```json
{"op":"validate","manifest":"C:/.../animation.json"}
```

```powershell
. ./Tools/Environment.ps1
dotnet CharacterTool/bin/Debug/net8.0/CharacterTool.dll (Resolve-Path Game).Path attach-coin cavaleiro_sombrio golpe_runico 1 heads 'C:/.../animation.json'
```

`1` é a **Moeda 2**, pois o índice da API começa em 0. `heads`/`tails` são CARA/COROA. O comando usa o mesmo `CharacterAnimationImport` da interface, valida a ficha inteira, preserva IDs e cria uma cópia anterior em `CharacterLibrary/.history`. Para Idle ou qualquer outra animação, use `attach-animation <personagem> <id-da-animação> <manifesto>`. Não execute agentes e editor gravando a mesma ficha simultaneamente; recarregue após uma edição externa.

### Receita editável

`selected` é um array de `{"source_index":12,"duration_ms":95}`. Aceita ordem manual e repetição explícita. A seleção automática agrega o tempo até o próximo frame selecionado; isso preserva a duração aproximada do trecho, mas pode produzir pausas longas. Use duração individual ou Aplicar FPS para outro ritmo.

`settings` é mesclado no nível superior. Ao fornecer `pixel`, envie o objeto completo desejado:

```json
{
  "range_start":0,"range_end":71,
  "segmentation":"chroma","roi":null,
  "key_color":"#00ff00","tolerance":55,"feather":12,"despill":false,
  "mode":"in_place","lock_y":false,
  "output_size":[128,128],"origin":[0.5,0.85],"padding":4,"scale":1,
  "impact_index":-1,
  "anchors":{"12":[290,315]},
  "mask_overrides":{"12":"C:/.../manual-mask.png"},
  "pixel":{"enabled":false,"logical_width":64,"colors":24,"dither":false,"outline":false,"palette":[]}
}
```

`roi`: x/y/largura/altura em pixels da fonte; `anchors`: origem em pixels por índice da fonte; máscara manual: PNG L8 nas dimensões da fonte, branco retém e preto remove. `impact_index` indexa a **seleção**, não a fonte; -1 significa nenhum. `scale` multiplica o encaixe uniforme, entre 0 e 1. Canvas entre 8 e 4096 por dimensão; largura lógica não deve superar o canvas. Paleta HEX compartilhada; nenhuma geração de arte ou de membros ausentes.

## Dados e preservação

- `PrivateReview/VideoSpriteSessions/session-<id>/session.json`: v1, fontes/SHA-256, propriedades, PTS, seleção, ajustes e resultado. `originals/` são cópias decodificadas; `thumbs/`, `masks/`, `manual-masks/`, `history/` são auxiliares preservados.
- `PrivateReview/VideoSpriteJobs/`: pedidos, respostas e logs do bridge Godot.
- `Game/CharacterLibrary/assets/video/<session>/render-<id>/`: novos sprites e manifesto a cada processamento. Resultados anteriores permanecem.
- Manifesto `version:1`, `kind:video-sprite-animation`: frames com `res://`, duração, índice/PTS da fonte, root motion; tamanho, origem normalizada, escala, impacto, método, hash do modelo, hash da receita e avisos.
- A ficha mantém o mesmo JSON v1. Campos opcionais de importação preservam origem/traçado/proveniência; frames/duração continuam editáveis no editor. Core/RNG/status não são alterados.
- Root motion é **metadado**, não movimento automaticamente executado pelo Duel Mode. A biblioteca do editor ainda não é carregada pelo combate atual.

Exportação: RGBA preserva alpha; GIF usa transparência binária e tempo em unidades de 10 ms. Copie a pasta exportada inteira para um projeto Godot para importar o `.tres`; ele usa texturas relativas. Origem, eventos e root motion ficam no manifesto, pois `SpriteFrames` sozinho não executa eventos ou trajetória.

## O que é IA e o que não é

**IA efetiva:** inferência local U²-Net para saliência/segmentação; no modo de seleção IA, suas silhuetas entram como descritores. A documentação do [U²-Net](https://github.com/xuebinqin/U-2-Net) descreve detecção de objetos salientes, não reconhecimento de ações. Projeto Apache-2.0. O pré-processamento foi conferido na implementação instalada do [rembg](https://github.com/danielgatis/rembg), MIT. O modelo existente não é redistribuído aqui.

**Tradicional:** FFmpeg/Pillow, chroma key, GrabCut, seleção por erro de reconstrução visual temporal e diversidade, estimativa dos pés pela faixa inferior, escala uniforme, alpha premultiplicado, quantização com paleta comum. A seleção não é amostragem uniforme.

**Manual:** escolher a identidade em cenas complexas, marcar impacto, corrigir máscaras/pés, distinguir dash/salto de erro e decidir estilo/paleta. Não há esqueleto, reconhecimento semântico de fases de ataque, separação garantida de personagens sobrepostos ou reconstrução de partes ocultas. As métricas de área/cor/extensão/deslocamento geram alertas, não confirmam anatomia ou comprimento de arma. A seleção pode reagir a câmera/cenário; restrinja o ROI.

A estabilização usa a silhueta, e uma espada/capa abaixo dos pés pode confundir a origem. Corrija por frame. Um mesmo ROI pode não acompanhar um personagem que cruza a tela; amplie-o e corrija máscaras. U²-Net não garante consistência temporal e bordas rápidas/transparentes exigem revisão. A supressão da cor-chave é opt-in e pode afetar o personagem.

Mídias longas são decodificadas integralmente em disco; o player não faz streaming de áudio/vídeo. A última duração de vídeos é estimada pelo FPS; se PTS faltarem, toda a timeline recebe um aviso de estimativa. Não houve benchmark de filmes longos ou suporte validado a HDR. Preserve backups e use mídias autorizadas.

## Testes

`python Tools/VideoSpriteStudio/test_studio.py` cria fixtures e resultados em diretórios únicos. Requer os executáveis C# compilados; não modifica a ficha principal. `python CharacterTool/test_character_tool.py` verifica regressão da biblioteca.

```powershell
. ./Tools/Environment.ps1
dotnet build Game/Threadbound.csproj -p:NuGetAudit=false
& $Godot --path Game --resolution 1680x945 -- --character-editor --editor-smoke=EditorVideoAudit-NOVO-ID --video-studio-media=C:/MinhaMidia/demo.gif
```

A auditoria real no Godot importa, seleciona, processa, reproduz, aplica em uma ficha isolada, salva e recarrega. A evidência visual e as limitações desta entrega estão em `Reports/VIDEO_TO_SPRITE_STUDIO.md`.


## Afterimage / Motion Ghosting (02/11/2026)

A aba **AFTERIMAGE** é independente do Onion Skin. Os números de origem e destino são posições na sequência inferior (base um na UI). Prepare os sprites, selecione a origem, clique **CRIAR FANTASMA**, selecione o destino e clique **APLICAR FANTASMA**. A captura usa uma pose preparada sem fantasmas, evitando eco recursivo. A origem é uma cópia por referência a PNG imutável do projeto; alterar depois o frame principal não modifica a pose capturada.

Cada frame pode ter múltiplas camadas selecionáveis. Opacidade, X/Y em pixels de saída, Width/Height, escala, tintura e ordem ficam na aba. Ordem ≤0 desenha atrás da pose principal, ordem >0 à frente. Branco mantém as cores originais. **Arrastar / redimensionar fantasma** ativa movimento direto e uma alça no canto da caixa violeta. Desative a opção ou volte a Ajuste RESULTADO para mover o conteúdo principal. Zoom e âncora não são alterados ao mover o fantasma.

Role a aba para duplicar, remover, aplicar ao próximo/frames marcados, desfazer/refazer e gerar rastro automático. O rastro usa frames anteriores da sequência com intervalo configurável; faltando frames anteriores, eles são ignorados. Operações são aditivas; camadas geradas continuam editáveis. Undo/redo de camadas não altera a transformação principal. Mudanças na quantidade de frames invalidam a aplicação de um histórico de camadas incompatível.

**Preparar sprites** compõe camadas em novos PNGs. Salvar sessão, salvar animação pronta e exportar atualizam automaticamente um resultado pendente; se houver falha, a operação não exporta silenciosamente o render antigo. Os PNGs originais permanecem intactos. O GIF de uma animação com Afterimage utiliza cobertura de alpha por dithering ordenado: transparência fracionária real requer PNG RGBA. Quantização de GIF continua arredondando durações a 10 ms. O efeito não adiciona frames nem altera suas durações ou marcador de impacto na sessão.

Formato para agentes (campos opcionais em cada elemento de `selected`):

```json
{"source_index": 10, "duration_ms": 83, "ghosts": [{"id":"ghost_id_estavel", "source_slot":10, "sprite":"res://CharacterLibrary/assets/video/SESSAO/RENDER/base-009.png", "source_size":[512,512], "source_origin":[0.5,0.85], "source_transform":{"x":0,"y":0,"sx":1,"sy":1}, "x":-45,"y":0,"sx":1,"sy":1,"opacity":0.35,"tint":"#ffffff","order":-1}]}
```

`source_slot` é descritivo; o vínculo efetivo é `sprite`, portanto reordenar frames não quebra a pose. Width/Height são derivados dos limites alpha do PNG e das escalas. `source_transform` congela a correção da pose capturada, separada de X/Y/escala da camada. `source_size` e `source_origin` preservam o referencial quando o canvas/âncora muda. A automação usa as operações `save`, `process`, `export` e `save-ready` do mesmo backend, incluindo `selected[].ghosts`. Uma animação pronta guarda o resultado composto e metadados; as camadas continuam editáveis pela sessão de origem.

Testes: `python Tools/VideoSpriteStudio/test_ghosting.py`; auditoria Godot com `--video-sprite-studio --afterimage-audit --video-studio-session=<sessao-preparada-paladino>`. O teste de ponteiro injeta eventos no controle do Godot; não equivale a interação física com o mouse do Windows.
