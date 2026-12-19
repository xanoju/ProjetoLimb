# Fichas de Personagens (`Game/CharacterLibrary/`)

> **Nota para humanos:** Esta é a pasta fixa que guarda **todos os personagens jogáveis**, suas cartas/skills e seus sprites/áudios.

## Para que serve (explicação simples)
É o "arquivo de fichas" dos lutadores do jogo. Cada arquivo `.json` na raiz desta pasta guarda tudo sobre um personagem: nome, vida (HP), cartas/skills, moedas (`CARA`, `COROA`, `VITÓRIA`, `DEFESA`), passivas, frames, pontos de colisão, luzes, efeitos VFX e sons.

## Como a programação funciona aqui
1. **Elenco ativo fechado:**
   - `paladino_duelo.json` — **BRAWLER Replicant**
   - `brawler_robot.json` — **BRAWLER ROBOT**
2. **`assets/`** guarda os PNGs de sprites/retratos e os arquivos de áudio (`.wav` e subpasta `assets/audio_luta/`) usados pelas fichas via caminhos `res://CharacterLibrary/assets/...`.
3. **Leitura compartilhada:** tanto o Editor de Personagens (`CharacterStudio`), quanto o Diretor V6 (`CombatDirectorV6`) e o Duelo (`DuelView` / `EditorDuelCatalog`) leem os mesmos arquivos via `CharacterLibrary.Read(root, id)`.
4. **Gravação e segurança:** ao salvar, `CharacterStudio` grava backup automático em `../.preservation/CharacterLibrarySaves/` e usa arquivo `.tmp` + `File.Move` atômico; edições anteriores também mantêm histórico em `.history/`.

## Arquivos principais
- `paladino_duelo.json` e `brawler_robot.json`: fichas oficiais dos dois lutadores atuais.
- `assets/`: somente os sprites e áudios referenciados pelos dois personagens ativos.

## Regras de ouro (não quebrar)
- **Elenco fechado:** não recriar nem importar outros personagens além de BRAWLER Replicant e BRAWLER ROBOT sem pedido explícito.
- **Todo `res://` precisa existir:** `CharacterLibrary.Validate()` rejeita qualquer sprite, retrato ou fantasma ausente em `Game/`.
- **Não alterar fichas manualmente em massa:** use o Editor de Personagens ou edições cirúrgicas validadas por `Tests/` e auditorias.
