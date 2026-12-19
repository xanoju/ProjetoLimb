# Base Compartilhada dos Editores (`Game/Scripts/Authoring/`)

## Para que serve (explicação simples)
É a caixa de ferramentas padrão usada por todos os editores visuais do jogo (Personagem, VFX, Vídeo/Sprite e Diretor de Combate). Garante que botões, fontes, seletores de arquivo e o redimensionamento de tela funcionem direito desde notebooks (`1366×768`) até monitores 4K (`3840×2160`).

## Como a programação funciona aqui
1. `AuthoringWorkbench.cs`: contêiner raiz que calcula `UiScale = max(0.88, min(W/1920, H/1080))` ao redimensionar a janela.
2. `AuthoringUiStyle.cs`: aplica estilo consistente, altura mínima clicável (`>= 44px`), quebra automática de texto nos botões (`WrapButton`) e **ignora** tudo dentro de `SubViewport` para nunca interferir na prévia real do jogo.
3. `NativeFilePicker.cs`: abre o diálogo nativo do Windows e salva o último diretório por escopo em `<user_data>/picker-directories.json` com gravação atômica.
4. `AuthoringUiEvidence.cs`: copia a biblioteca para pasta temporária isolada (`CopyLibrary`), simula cliques/digitação reais, checa sobreposições/cortes (`LayoutIssues`) e captura screenshots nas resoluções de auditoria.

## Arquivos principais
- `AuthoringWorkbench.cs` e `AuthoringUiStyle.cs`: escala responsiva e estilização uniforme dos editores.
- `NativeFilePicker.cs`: seletor de arquivos com memória de pasta.
- `AuthoringUiEvidence.cs`: motor automatizado de auditoria real de UI.

## Regras de ouro (não quebrar)
- `AuthoringUiStyle` nunca pode estilizar controles dentro de `SubViewport`.
- Auditorias de layout devem passar com `LayoutIssues == 0` de `1366×768` até `3840×2160`, sempre rodando **sem** `--headless`.
