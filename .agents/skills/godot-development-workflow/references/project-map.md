# Mapa do projeto e validação

Verificado em 2026-11-06. Use como índice de símbolos; confirme o arquivo atual antes de editar.

| Área | Entrada provável |
|---|---|
| Matemática determinística V2 | `Core/Duel/DuelSession.V2.cs`, demais parciais de `DuelSession` |
| Planos e perfis de animação | `Presentation/CharacterAnimationProfile.cs`, `Presentation/CoinAnimationDirector.cs` |
| Duelo e navegação | `Game/Scripts/Duel/DuelView*.cs`, `Game/Scripts/GameApp.cs` |
| Director por ficha | `Game/Scripts/Cinematics/CombatDirectorV6.Character*.cs` |
| Timeline/arraste | `Game/Scripts/Cinematics/CharacterFramesTimeline*.cs` |
| Director de encontros | demais parciais de `CombatDirectorV6`; manter separado da edição por personagem |
| Editor/validação/catálogo | `Game/Scripts/CharacterEditor/CharacterStudio*.cs`, `CharacterLibrary.cs`, `EditorDuelCatalog.cs` |
| Video to Sprite Studio | `Game/Scripts/VideoSpriteStudio/VideoSpriteStudioView*.cs`, `VideoSpriteBackend.cs` |
| Dados editáveis/pacotes | `Game/CharacterLibrary`, `Game/Animations/Ready`; abra somente as fichas relevantes |
| Evidências | `PrivateReview`; selecionar o relatório ligado à tarefa, não vasculhar todas as execuções |

O Git usa a raiz pai `super`; na auditoria a pasta do projeto estava não rastreada. Não interprete diff vazio como garantia de limpeza, nem crie commits/repositórios para resolver essa condição sem solicitação.

## Ambiente já instalado

Da raiz, `. ./Tools/Environment.ps1` prepara apenas o processo PowerShell para o SDK local e o `APPDATA` do projeto. `$Godot` aponta ao console Godot 4.6 .NET. Não substitua essas variáveis por instalações globais. Para API exata, procure o símbolo em `.tools/godot/Godot_v4.6-stable_mono_win64/GodotSharp/Api/Debug/GodotSharp.xml` e leia só o trecho correspondente.

De `Game`, use `.\.gdmcp\bin\gdmcp.exe --json doctor`, `--json editor state`, `--json scenes current` e `--json scenes tree --depth 2`. Esta CLI local usa o diretório atual; não presuma suporte ao `--project-path` de versões mais recentes. Confirme `--help` do comando antes de parâmetros novos.

Se 9080 não responde, verifique editor/processos e configurações existentes. O endpoint depende do editor aberto; `enabled` no Codex não prova conectividade. O editor pode ser iniciado para inspeção estática com o executável existente: `--headless --editor --path "<raiz>/Game" --log-file "<evidência nova>/editor.log" -- --mcp-server`. Não rode o jogo nessa validação. Para trabalho visual, use uma janela real e o projeto principal; não feche processos desconhecidos nem duplique servidores na mesma porta. `Tools/StartGodotEditor.ps1` já oferece abertura visual; leia-o antes de usar (ele compila salvo com `-SkipBuild`).

## Testes conforme o impacto

- Build C# quando houver mudança de código: `dotnet build Game/Threadbound.csproj --no-restore` após preparar o ambiente. Preserve a saída em um arquivo novo.
- Perfis/apresentação: `dotnet run --project Tools/CinematicTests/CinematicTests.csproj --no-restore -- <diretório-absoluto-novo>`.
- Regras/decks/passivas: `dotnet run --project CombatV2Tests/CombatV2Tests.csproj --no-restore -- <diretório-absoluto-novo>`.
- Studio/integração de sprites: examine primeiro `Tools/VideoDuelTests`; use os casos existentes pertinentes. Outras suítes estão nos diretórios `Tests`, `DuelTests`, `CoinDirectorTests`, `SimultaneousClashTests` e `VisualTests`.
- Contratos compartilhados e persistência podem exigir mais de uma suíte e salvar/reabrir/duelo real. UI deve ser usada pelo MCP e inspecionada visualmente; build não substitui isso.

Sempre passe o destino de evidências explicitamente aos programas de teste que o aceitam. Não use a raiz do repositório como pasta de resultados. Não execute a suíte completa por rotina em mudanças documentais.
