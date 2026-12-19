# Iluminação 2D e Pós-Processamento (`Game/Scripts/Lighting/`)

## Para que serve (explicação simples)
É o setor que coloca luzes dinâmicas, relevo (normal maps), sombras projetadas e brilho pós-processado nos personagens e na arena 2D — funcionando igual tanto dentro da luta ao vivo quanto na prévia do Editor de Personagens.

## Como a programação funciona aqui
1. `LitNodeFactory.cs` cria e configura em C# os nós GDScript do addon `res://addons/lit/nodes/*.gd` (`LitSprite2D`, luzes pontuais/linha/spot/direcional, `LitCanvasModulate` e `LitPostStack`).
2. `LitSpriteAssetCache.cs` gera e guarda em memória (com teto FIFO de 256 entradas) e em disco (`user://lit_normal_cache`) as `CanvasTexture` (difuso + normal map + specular) e os polígonos oclusores `OccluderPolygon2D`.
3. `DuelLitStage.cs` atualiza a cena iluminada a cada quadro (`BeginFrame`), aplicando luz ambiente, direcional, luzes das skills/frames e o `LitPostStack` na `Layer = 10`.
4. `CharacterLitPreviewStage.cs` replica o mesmo estágio dentro do Editor de Personagens.

## Arquivos principais
- `DuelLitStage.cs` e `CharacterLitPreviewStage.cs`: gerentes de iluminação no duelo e no editor.
- `LitNodeFactory.cs`: ponte tipada C# ↔ GDScript `addons/lit`.
- `LitSpriteAssetCache.cs`: geração e cache FIFO limitado de normal maps e oclusores.

## Regras de ouro (não quebrar)
- **Layer 10 isolada:** `LitPostStack` fica na Layer 10, estritamente abaixo da `DuelHudLayer` (Layer 30), para não afetar cartas nem botões.
- **Limite de VRAM:** preservar os tetos FIFO (`256` entradas) em `LitSpriteAssetCache` e descartar `Image`s temporários com `using`.
- **Limpeza ao sair (`_ExitTree`):** restaurar `LitCanvasModulate` (branco, energia `1f`) para que o escurecimento da arena não vaze para outras telas.
