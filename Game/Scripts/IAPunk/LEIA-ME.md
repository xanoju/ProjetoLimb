# Tema Visual, HUD e Arena Parallax (`Game/Scripts/IAPunk/`)

## Para que serve (explicação simples)
Define a identidade visual do jogo (estilo oficina industrial): desenha os cenários em camadas que dão sensação de profundidade quando a câmera se mexe, as molduras metálicas dos botões, os sockets quadrados de encaixe das cartas, a composição de HUD customizado e a barra de sanidade (SP) no duelo.

## Como a programação funciona aqui
1. `IAPunkArt.cs`: carrega e faz cache das arenas estáticas (`oficina.png`, `patio.png`), do manifesto parallax e dos recortes dos atlases (`placas.png`, `cartas_moedas.png`).
2. `IAPunkParallaxArena.cs`: lê `parallax_manifest.json` (incluindo arenas exportadas pelo `MapParallaxStudio`) e posiciona as camadas `Background` (com chão travado 1:1 no mundo) e `Foreground`, integrado ao `DuelView` e ao `DuelLitStage`.
3. `IAPunkTheme.cs` e `IAPunkWorkshopTheme.cs`: fornecem fontes, paleta de cores e `StyleBox` padronizados para o duelo e editores.
4. `IAPunkBattleArt.cs` e `IAPunkBattleArt.Industrial.cs`: calculam layout responsivo do HUD (`1672×941` de referência), carregam peças compostas de `Game/Art/IAPunk/UI/Composed/` (ex.: `hud_custom.hud.json`), desenham cartas, **sockets quadrados** e feedback visual de encaixe drag-and-drop.
5. `IAPunkWorkshopCard.cs` reaproveita essa arte como botão de skill no editor; `DuelSpMeter.cs` desenha a barra segmentada de SP (`-45` a `+45`).

## Arquivos principais
- `IAPunkArt.cs` e `IAPunkParallaxArena.cs`: carregamento de arena e cálculo de camadas parallax.
- `IAPunkBattleArt.cs` e `IAPunkBattleArt.Industrial.cs`: cartas, sockets quadrados e componentes industriais da HUD.
- `IAPunkTheme.cs`, `IAPunkWorkshopTheme.cs`, `IAPunkWorkshopCard.cs`, `DuelSpMeter.cs`.

## Regras de ouro (não quebrar)
- Preservar os caminhos `res://Art/IAPunk/...` usados pelos atlases, composições `UI/Composed/` e manifestos de arena.
- O chão do parallax mantém trava 1:1 com o plano dos lutadores (`IsWorldFloorLocked`) para não desalinhar pés e sombras durante zoom/pan.
- `DuelSpMeter` apenas reflete o SP vindo do snapshot do `Core`.
