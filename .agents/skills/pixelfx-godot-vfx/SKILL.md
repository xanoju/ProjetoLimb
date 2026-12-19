---
name: pixelfx-godot-vfx
description: >
  Cria, edita, renderiza e exporta efeitos visuais (VFX) procedurais em pixel art
  usando a arquitetura pixelfx-godot (GDScript / C# bridge, PixelFx2D, PixelFxAct2D,
  SpriteFrames e sprite sheets). ATIVE ESTA SKILL APENAS quando o usuário estiver
  trabalhando na ferramenta de VFX, solicitando criação/ajuste de efeitos visuais em
  pixel art, explosões, magias, impactos, rastros de corte, paletas de VFX ou
  exportação de sprite sheets/SpriteFrames via pfx. NÃO ative para lógica geral de
  gameplay, UI ou sistemas fora da ferramenta de VFX.
---

# PixelFX Godot — Arquitetura e Fluxo de Criação de VFX

Você está operando no módulo/ferramenta de geração procedural de VFX em pixel art baseado no `pixelfx-godot`.
Nunca gere imagens PNG manualmente nem sugira modelos de difusão para criar VFX. Todo efeito é código determinístico que preenche dois buffers (`color` + `light` aditivo) e pode ser reproduzido em tempo real (`PixelFx2D`) ou exportado como `SpriteFrames` / sprite sheet.

## 1. Regras de Ouro de Qualidade Visual (Aesthetic & Feel)

Ao escrever ou ajustar qualquer script de efeito em `addons/pixelfx/fx/<categoria>/<nome>.gd`:

1. **Silhueta e Antecipação (*Wind-up* & *Acting*):**
   - Efeitos de combate não aparecem do nada. Respeite o contrato de atuação (`windup`, momento exato de contato `t`, `freeze` / *hitstop* de até `0.2s` e `recovery`).
   - Sempre declare e sincronize `PixelFxAct2D.timing("<categoria>/<efeito>")` quando o efeito acompanhar uma animação de personagem.
2. **Impacto Visual (*Punch*):**
   - No pico do impacto (1 a 2 frames), use flash branco puro (`#ffffff`) ou o tom mais claro da paleta na camada `light` (aditiva) para criar contraste imediato antes de dissipar.
   - Evite movimentos lineares constantes. Use curvas de desaceleração (*ease-out*) para explosões/expansões e aceleração (*ease-in*) para projéteis e cortes.
3. **Determinismo Absoluto:**
   - **Proibido** usar `randf()` ou `randi()` nativos do Godot. Use exclusivamente o gerador de números aleatórios com *seed* do contexto do efeito (`rng`), garantindo que o frame `N` seja sempre idêntico.
4. **Higiene de Pixel Art:**
   - Respeite rigorosamente os limites do canvas (*bounding box*) sem vazamento de pixels nas bordas (*spills*), exceto em efeitos marcados explicitamente como *full-screen*.
   - Use *dithering* ordenado apenas nas transições de dissipação; mantenha o núcleo do efeito sólido e legível.
   - Separe pigmento sólido no buffer `color` e brilho/emissão no buffer `light`.

## 2. Integração no Projeto (GDScript e C# Bridge)

### Uso em Tempo Real (`PixelFx2D`)
- **Modo `BAKED` (Padrão):** Renderiza cada frame uma vez em memória e reutiliza entre instâncias com as mesmas opções. Use para ataques recorrentes.
- **Modo `LIVE`:** Calcula na CPU a cada frame (custo típico de `0.2 ms` a `20 ms`). Use apenas dentro da ferramenta de preview ao vivo enquanto edita parâmetros.

Exemplo de chamada em C# (para integração com nós Godot 4.6 .NET):
```csharp
var fxScene = GD.Load<GDScript>("res://addons/pixelfx/nodes/pixel_fx_2d.gd");
var fx = (Node2D)fxScene.New();
fx.Set("effect", "melee/sword-slash");
fx.Set("palette_preset", "arcane"); // fire, ice, poison, holy, arcane, shadow, gold, neon
fx.Set("flip", facingLeft);
fx.Set("free_when_done", true);
fx.Position = hitPoint;
AddChild(fx);
```

## 3. Fluxo CLI (`pfx`)

Sempre que criar ou modificar um efeito, execute a validação via terminal dentro da pasta `godot/` (garanta que a variável `GODOT` aponte para o executável do Godot 4):

- **Criar esqueleto de novo efeito:**

```bash
./pfx new <categoria>/<nome>          # efeito único
./pfx new <categoria>/<nome> --loop   # loop contínuo (auras, fogo, portais)
./pfx new <categoria>/<nome> --sim    # baseado em simulação de partículas
```

- **Validar erros técnicos (obrigatório antes de finalizar):**

```bash
./pfx check <categoria>/<nome>
```

*(Verifica vazamento de borda, uso indevido de RNG sem seed, frames lentos e erros de timing).*

- **Renderizar preview para inspeção visual:**

```bash
./pfx render <categoria>/<nome>       # gera contact.png para inspeção
./pfx act <categoria>/<nome>          # renderiza sequência com personagem e alvo
```

- **Atualizar catálogo e exportar assets prontos para o jogo:**

```bash
./pfx index
./pfx sheets <categoria>/<nome> --spriteframes
```

*(Gera PNG transparente, JSON com metadados/pivô/timing e recurso `.tres` de `SpriteFrames` para `AnimatedSprite2D`).*

## 4. Diretrizes ao Criar ou Ajustar Efeitos na Ferramenta

Quando o usuário pedir um novo efeito ou alteração na ferramenta:

1. Verifique primeiro se já existe um efeito similar no catálogo (`addons/pixelfx/fx/`) que possa ser recolorido via `palette_preset` ou derivado.
2. Caso precise criar do zero, gere o arquivo via `./pfx new` ou siga estritamente a assinatura de classe dos scripts em `addons/pixelfx/fx/`.
3. Rode `./pfx check <id>` e corrija qualquer aviso antes de entregar.
4. Se o usuário estiver usando a ferramenta interna do projeto (`tools/vfx_studio/`), conecte os parâmetros expostos (`seed`, paleta, escala, velocidade, exportação de `SpriteFrames`) diretamente à API do `PixelFx2D` e do exporter `.tres`/PNG.

