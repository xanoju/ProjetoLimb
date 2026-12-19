# Mapas Parallax · Montagem, clima e exportação

## Como usar

1. Monte a arena na aba **Camada**. A arte, os filtros de cada peça e os ajustes de profundidade ficam disponíveis para edição.
2. Abra **Clima e luz** no painel direito. Escolha Amanhecer, Dia, Tarde, Entardecer, Noite, Eclipse ou Tempestade. **Padrão** volta à iluminação herdada do jogo. Mudar a luz base manualmente substitui a escolha do período.
3. **Herdar do clima** acompanha a escolha do período. Uma opção manual persiste ao trocar a luz. Ajuste as cores, a densidade e a velocidade. A chuva usa duas camadas de traços inclinados com vento lateral. Escolha a direção do vento no menu da chuva. O movimento reduzido do duelo interrompe a deriva.
4. **Exportar Arena** pede uma pasta de destino e cria uma subpasta nova. Nomes repetidos recebem um número. Nenhuma arena é ativada ou substituída automaticamente.

## O que levar

- O duelo lê `parallax_manifest.json` e os PNGs da mesma pasta. Mova esses arquivos juntos. O leitor da V2 resolve os caminhos relativos.
- Para reaproveitar o período e as partículas em outra composição, escolha **Carregar clima de outro mapa…** e abra `clima.json`. As peças do mapa permanecem no lugar.
- `project.map.json` guarda a composição de autoria com referências ao Kit original. Para reutilizar o clima, guarde também o arquivo `clima.json`.
- O botão opcional **Criar perfil de prévia** grava uma cópia local da configuração do encontro em `perfil_previa.json` e altera apenas o campo `Background` dessa cópia. O caminho é absoluto. Se mover a pasta, atualize o caminho na cópia local. Esse perfil contém dados do encontro e pode ficar fora de um pacote compartilhado.

## Teste local opcional

No PowerShell, a partir da raiz da V2, indique o caminho do perfil gerado. A inicialização usa a opção existente do jogo.

```powershell
. ./Tools/Environment.ps1
$perfil = 'C:\MeusMapas\arena_custom_noite\perfil_previa.json'
& $Godot --path Game -- --duel "--cinematic-profile=$perfil"
```

## Arquivos do editor

- `MapParallaxStudioView.cs` monta as abas e as cinco camadas, o Kit, os filtros e a câmera de edição.
- `MapParallaxStudioView.Climate.cs` aplica a receita a uma cópia do mapa. Os presets são resolvidos em imagens, cores e identificadores de luz já aceitos pela V2.
- `MapParallaxStudioView.ClimatePreview.cs` limita o shader de céu e o pós-processamento a um SubViewport próprio. A câmera do duelo e as luzes dos golpes podem alterar o enquadramento e o brilho em jogo.
- `MapParallaxStudioView.Export.cs` empacota a arena e importa o clima independente. O perfil ativo e o F6 permanecem intactos.
- `MapParallaxStudioView.Audit.cs` verifica as camadas, a prévia, a exportação e o leitor do jogo com `--map-parallax-studio-audit=<pasta de teste>`.
- `GameApp.MapParallaxStudio.cs` integra o editor ao menu.
