# Scripts C# do Jogo e Editores (`Game/Scripts/`)

## Para que serve (explicação simples)
É onde fica toda a programação em C# que roda no Godot: a tela inicial, o combate ao vivo, o estúdio de personagens, os editores de cinema/combate, o estúdio de VFX, a iluminação, a extração de sprites, o estúdio de HUD e o montador de mapas parallax.

## Como a programação funciona aqui
1. A cena raiz (`Game/Scenes/Main.tscn`) inicia `GameApp.cs` (`partial class GameApp`), que monta o menu principal e roteia para cada modo ou auditoria via linha de comando.
2. Cada subpasta reúne um sistema ou ferramenta inteira; a maioria das classes maiores usa `partial class` para separar layout, lógica de runtime e auditorias.
3. Quase todos os arquivos aqui estão no **namespace global** (apenas exceções pontuais em `Cinematics` e `Lighting`) e são compilados automaticamente por `Game/Threadbound.csproj`.

## Mapa das 13 subpastas
- `Duel/` — Palco da luta em tempo real (`DuelView`, 41 arquivos parciais).
- `Cinematics/` — Direção de combate, `ClashDirector`, `CombatDirectorV6`, `CombatManagerView`, `CutInBandRenderer`, `RisingSpiralAuraRenderer` e VFX por frame.
- `Lighting/` — Iluminação 2D (`Lit`), normais, sombras e pós-processamento (`Layer 10`).
- `VfxStudio/` — Estúdio de VFX procedurais (`VfxStudioView`, `PixelFxBridge`, `BattleWind` e `Aura`).
- `CharacterEditor/` — Editor de personagens, skills, moedas, cartas, cor tema, Cut-in, Deck V2 e passivas reativas (`CharacterStudio`).
- `Authoring/` — Controles de tema, escala responsiva, seletor de arquivos nativo e auditoria visual compartilhados entre editores.
- `PoseRig/` — Articulação 2D de partes do corpo e poses por juntas.
- `VideoSpriteStudio/` — Extração/recorte de sprites via vídeo e IA local (SAM 3.1 / FLUX opcionais).
- `CombatPreview/` — Janela de prévia ao vivo reutilizada nos editores (`SharedCombatPreview`).
- `IAPunk/` — Tema visual, arena parallax, cartas da HUD com sockets quadrados e medidor de SP.
- `ArtStudio/` — Motor compartilhado de recorte (ilhas de alfa / SAM 3.1), biblioteca de peças e shader de filtros IAPunk.
- `HudKitStudio/` — Estúdio para recortar e compor kits modulares de interface/HUD.
- `MapParallaxStudio/` — Montador de mapas em camadas parallax, clima/luz/partículas atmosféricas e exportação independente.

## Regras de ouro (não quebrar)
- `Game/Scripts/Cinematics/` tem arquivos referenciados em `<Compile Include>` por `Tools/CinematicTests/CinematicTests.csproj`.
- Nunca colocar cálculo de dano, chance de moeda ou regra de combate dentro destes scripts — isso pertence a `Core/`.
