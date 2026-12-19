# Pasta Principal do Jogo (`Game/`)

## Para que serve (explicação simples)
É o projeto Godot 4.6 .NET propriamente dito (`res://`). Tudo o que entra no jogo executável — cenas, código de interface/luta/editores, fichas dos personagens, sprites, efeitos especiais, filtros de vídeo e configurações — vive aqui dentro.

## Como a programação funciona aqui
1. `project.godot` aponta para `Scenes/Main.tscn`, que instancia `Scripts/GameApp.cs`.
2. `Threadbound.csproj` compila todos os arquivos `*.cs` em `Scripts/` e referencia os projetos puros `../Core/` e `../Presentation/`.
3. Os dados dinâmicos editáveis pelos estúdios dentro do jogo ficam em pastas dedicadas (`CharacterLibrary/`, `CombatPresentation/`, `Resources/Vfx/`, `Animations/`).
4. Todos os caminhos salvos nos arquivos JSON usam o prefixo `res://` relativo a esta pasta `Game/`.

## Mapa rápido das subpastas
- `CharacterLibrary/` — **Fichas de Personagens** (JSONs e assets dos lutadores).
- `CombatPresentation/` — **Perfis e Cenários de Combate** salvos pelo Diretor V6.
- `Resources/Vfx/` — **Almoxarifado de Efeitos VFX** exportados pelo VFX Studio.
- `Animations/` — **Biblioteca de Animações Prontas** (`Ready/`) e clipes base do duelo.
- `Art/` — **Artes Estáticas**, manequins, cenários parallax e vínculo visual do duelo.
- `Shaders/` — **Filtros de GPU** (faixas cinematográficas e onda de choque).
- `addons/` — **Extensões** (`pixelfx`, `lit`, `godot_mcp`).
- `Scripts/` — **Programação C#** do jogo e das ferramentas autorais.
- `Scenes/` — Cena raiz (`Main.tscn`).

## Regras de ouro (não quebrar)
- Não renomear subpastas referenciadas via `res://` nos JSONs (`CharacterLibrary/`, `Resources/Vfx/`, `Art/`, `addons/`) sem migração simultânea dos JSONs.
- Rodar auditorias que tiram screenshot **sem** `--headless`, mantendo `DOTNET_ROOT` configurado.
