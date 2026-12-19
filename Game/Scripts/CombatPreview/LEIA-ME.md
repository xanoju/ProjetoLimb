# Prévia Compartilhada de Combate (`Game/Scripts/CombatPreview/`)

## Para que serve (explicação simples)
É uma "TV de teste ao vivo" embutida dentro dos editores. Permite testar skills, escolher quem vence ou empata nas moedas (`HHHTT`), pausar, voltar no tempo quadro a quadro e conferir exatamente como vai ficar na luta sem precisar abrir uma partida inteira toda hora.

## Como a programação funciona aqui
1. `SharedCombatPreview.cs` (`VBoxContainer`) cria um `SubViewport` (`1280×720`) contendo um `DuelView` real configurado com `IsToolPreview = true` (mudo por padrão).
2. Quando o usuário escolhe skills, inimigo ou um script de resultados de moeda, dispara a sessão real de `Core` dentro desse `DuelView` isolado.
3. Controles de reprodução usam `SeekToolPreview` e `StepToolFrame`, colocando o `SubViewport` em `UpdateMode.Once` quando pausado para economizar GPU.
4. Exibe lista clicável dos marcadores emitidos durante a prévia para pular direto ao ponto desejado.

## Arquivos principais
- `SharedCombatPreview.cs`: único arquivo da pasta, usado por `CharacterStudio` e editores de combate.

## Regras de ouro (não quebrar)
- **Mesmo motor do jogo real:** a prévia deve sempre instanciar o `DuelView` e o `Core` reais — nunca criar um reprodutor paralelo simplificado que possa divergir da batalha verdadeira.
- Manter o `SubViewport` em `UpdateMode.Once` quando pausado e ignorado pelo `AuthoringUiStyle`.
