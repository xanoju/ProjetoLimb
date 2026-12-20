# Biblioteca de Efeitos (`Game/Scripts/ShaderLibrary/`)

## Para que serve
Um **visualizador** dos shaders de efeito que podem ser usados em golpes: escolha o efeito na lista, veja-o tocando sobre o personagem de referência e ajuste **somente as variáveis que o próprio shader declara** (cores, emissão, força do brilho, espessura, quantidade…). Nada é salvo: é para conhecer e escolher efeitos.

Abrir: menu principal → **Biblioteca de Efeitos**, ou `--shader-library` na linha de comando.

## A tela
- **Esquerda:** busca, filtro por categoria e a lista (os 200 da biblioteca + 3 shaders do próprio jogo).
- **Centro:** palco com fundo (Escuro, Arena, Xadrez, Claro), personagem de referência e tamanho do efeito. **Ver em grade** mostra todos os efeitos filtrados tocando ao mesmo tempo; clique em um para abri-lo.
- **Embaixo:** tocar/pausar, reiniciar, linha do tempo (arraste para ver quadro a quadro) e velocidade.
- **Direita:** nome, categoria, tipo e arquivo; **Parâmetros do shader** gerados a partir dos `uniform` do arquivo; **Restaurar padrões**.

## Como um shader entra na biblioteca
Qualquer `.gdshader` (`shader_type canvas_item`) em `Game/Shaders/Library/` aparece sozinho. O visualizador lê:
- `// @name:`, `// @category:`, `// @desc:` no topo;
- `// @duration: 0.6` → **golpe único** (o shader tem `uniform float progress`, de 0 a 1); sem isso é **contínuo** (laço);
- o comentário no fim de cada `uniform` vira o rótulo do controle; `hint_range(min, max, passo)` vira o limite do controle; `source_color` vira seletor de cor.

Variáveis dirigidas pelo visualizador (sem controle): `progress`, `fx_time`, `time_sec`, `flow_time`.

## Usar um efeito num golpe
Aplique o shader num `ColorRect` (ou `Sprite2D`) via `ShaderMaterial` e, a cada quadro:
- efeitos contínuos: `material.SetShaderParameter("fx_time", segundos)`;
- golpes únicos: `material.SetShaderParameter("progress", 0..1)` ao longo de `@duration` segundos.
O efeito é desenhado no quadrado do retângulo (centro = meio do retângulo). Os de categoria Fumaça, Sombra e parte de Terra/Veneno usam mistura normal; os demais são aditivos (brilham).

## Os 200 efeitos
Gerados por `Tools/ShaderLibrary/gerar_biblioteca.py` (25 famílias × 8 variações: Impacto ×2, Corte, Velocidade, Explosão, Partículas, Elétrico, Aura, Feixe, Portal, Círculo mágico, Escudo, Cura e bônus, Gelo, Fumaça e poeira, Água, Sombra, Luz, Terra, Glitch e tecnologia, Vento, Veneno, Fogo, Cósmico, Golpe).
**Não edite os `.gdshader` gerados à mão**: mude o gerador (`families_a/b/c.py`, `shaderlib_core.py`) e rode
`python Tools/ShaderLibrary/gerar_biblioteca.py` (apaga e recria todos os `.gdshader` da pasta).
Para um shader feito à mão, use outro nome fora do padrão `NNN_*.gdshader`… ou guarde-o em outra pasta e copie depois — o gerador apaga todos os `.gdshader` de `Game/Shaders/Library/`.

## Conferência
`--shader-library-render=<pasta>` grava a grade inteira (50 por página, em 15 %, 40 % e 70 % do golpe) e duas capturas da tela (`tela_efeito.png`, `tela_grade.png`). Rodar **sem** `--headless`; erros de compilação aparecem no log como `SHADER ERROR`.

## Arquivos
- `ShaderLibraryCatalog.cs` — lista e lê os shaders (cabeçalho, rótulos, uniforms e padrões).
- `ShaderLibraryView.cs` — a tela, a reprodução e o painel de parâmetros.
- `ShaderLibraryView.Render.cs` — o modo de captura.
- `GameApp.ShaderLibrary.cs` — abre/fecha o visualizador sobre o jogo.
