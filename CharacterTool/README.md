# Character & Skill Editor

## Integração atual — 03/11/2026

O formato público da ficha continua `version: 1`; `combat_v2`, `passives.rules`, slots e timings opcionais preservam fichas anteriores. A mesma ficha validada entra no Character Editor, no Duel Mode e na campanha V2. A prévia executa o motor de apresentação do duelo.

Cada moeda aceita `heads`, `tails`, `victory` e `destroyed`, com seus respectivos objetos `*_timing`. `victory` é o ataque da comparação, `destroyed` é a defesa de derrota, e empates usam ataque para ambos. Nos golpes posteriores, o Core reutiliza a face original para selecionar `heads`/`tails`.

`attach-coin` aceita esses slots; `defeat` é alias de `destroyed`. Impacto deve estar dentro de `start_frame`/`end_frame`; `impact_frame: -1` usa um contato automático. Durações individuais dos frames, duração total, pausa, escala e offsets são compartilhados pela prévia e pelo runtime. Fonte de reserva sem override mantém os tempos autorados existentes.

Os comandos `put`, `delete` e `attach-*` preservam a versão anterior em `CharacterLibrary/.history`. A interface visual conserva também seu histórico de salvamentos em `.preservation`. Nenhum desses backups é uma instrução para apagar mídia original.

[Fluxo, testes e capacidades disponíveis](../Docs/INTEGRACAO_FERRAMENTAS.md). As seções antigas abaixo devem ser lidas com esse contrato atual.


Abra `OpenCharacterEditor.cmd` ou escolha **Editor de personagens** no menu do jogo. A tela usa o mesmo documento JSON v1 e o mesmo validador `CharacterLibrary` que o CharacterTool CLI.

## Interface visual

- **Ficha:** nome, lore, retrato substituível e seletor da quantidade de frames Idle. Clique em um slot para substituir seu PNG ou em Adicionar sprite para importar. A prévia do Idle fica no botão abaixo da faixa.
- **Passivas:** botão no cabeçalho abre nome e descrição/condição. Os efeitos ainda não são executados no combate.
- **Criar skill / Nova skill:** criam uma habilidade editável no painel da direita. Nome, tipo, moedas, poder base e descrição são dados reais da ficha.
- **Sprites da skill:** escolha a moeda e a face CARA ou COROA. Cada variante tem seu próprio contador e faixa de sprites. Nenhuma face significa automaticamente sucesso ou falha.
- **Ajustar animação:** prévia, seleção e ordem dos frames, duração em ms, velocidade e frame de impacto. A interface usa impacto 0 para nenhum e 1 para o primeiro frame; o JSON usa -1 e 0, respectivamente.
- **Cards inferiores:** clique para selecionar a skill. O menu `···` permite duplicar ou excluir a skill. Duplicar cria IDs de animação independentes.
- **Salvar personagem / Salvar skill:** ambas as ações validam e gravam a ficha inteira, incluindo todas as skills e animações. Slots vazios impedem a gravação.
- **Dados / Codex:** permite editar e validar o JSON da mesma ficha. As mudanças aplicadas continuam editáveis pelos formulários visuais.

Importações copiam PNGs para `Game/CharacterLibrary/assets` com nomes únicos. Fontes e originais não são sobrescritos. Exclusão de slots e moedas exige confirmação; os PNGs continuam preservados. Salvar/excluir fichas existentes pelo editor mantém uma cópia em `.preservation/CharacterLibrarySaves`. O CLI mantém sua semântica explícita de `put` e `delete` e não cria esses backups automaticamente.

## Sombras dos personagens

O botão **SOMBRAS** no cabeçalho da ficha configura ativação, medidas, opacidade e offsets com prévia. Salvar a ficha persiste os mesmos campos usados pelo Duel Mode e pelo CLI. Fichas v1 existentes continuam válidas: a ausência de `presentation` ativa os valores automáticos. Largura/altura zero usam 42% e 7,5% de `body_height`; o padrão é uma referência corporal de 300 unidades. Espada, capa e dimensões variáveis dos frames não definem o tamanho da sombra.

```json
"presentation": {
  "body_height": 300,
  "shadow": {"enabled": true, "width": 140, "height": 26, "opacity": 0.42, "offset_x": 7, "offset_y": 4}
}
```

Omitir `opacity` herda a opacidade do encontro. O Gerenciador de Combate também pode desligar todas as sombras, multiplicar sua escala e deslocá-las verticalmente. As medidas individuais são multiplicadas pela escala corporal do participante. O deslocamento vertical da animação não levanta a sombra do chão.

Consulte a ficha com `get`, edite esses campos no documento público e use `validate`/`put` para a mesma validação da interface. A câmera prepara as áreas de animação no carregamento e acompanha os roots continuamente; ela não usa a silhueta do quadro atual para variar o zoom.

## Dados e automação

### Corpo, pés e enquadramento

O botão **CORPO E CÂMERA**, abaixo do retrato, abre os controles visuais de escala uniforme, altura desejada, altura de referência, offsets, pés e área mínima de enquadramento. A prévia mostra chão, sombra e área da câmera. **Salvar personagem** grava a mesma ficha utilizada pelo duelo e pelo CLI.

```json
"presentation": {
  "body": {
    "scale": 1.05,
    "visual_height": 330,
    "reference_height": 300,
    "offset_x": 0, "offset_y": 0,
    "foot_x": 0, "foot_y": 0,
    "framing": {
      "automatic": true,
      "left": -240, "top": -340, "width": 480, "height": 380
    }
  }
}
```

A multiplicação corporal é `scale × visual_height / reference_height`, aplicada uniformemente à calibração de renderização existente. A referência é uma medida autoral do corpo em unidades locais; a ferramenta não reconhece automaticamente anatomia nem usa a espada do frame atual para mudar a escala. Fichas sem `body` usam fator 1. Os offsets e a âncora dos pés são locais, acompanhando a direção do personagem. Sombras acompanham a escala corporal e permanecem no chão.

A câmera calcula uma área estável com os frames utilizados. Desmarcar o enquadramento automático permite ampliar essa área com um retângulo mínimo; o retângulo é unido aos limites dos sprites, preservando armas e efeitos. Ele não funciona como recorte. Campos inválidos são rejeitados pelo mesmo validador da interface e do CLI. `paladino_visual_demo` demonstra essa configuração pelo catálogo normal, sem substituir fichas existentes.

### Aparência da HUD do duelo

No duelo, abra **Ferramentas → Gerenciar combate → HUD**. Configure escala da HUD, tamanho e espaçamento dos cards, tamanho das fontes, opacidade e informações secundárias. Salve pelo mesmo fluxo de presets do gerenciador. A altura dos cards possui um mínimo de legibilidade; fontes grandes podem limitar quanto os cards encolhem. Os controles usam containers independentes do zoom da arena. As descrições completas e os modificadores ficam também nos tooltips dos cards.

Documentos em `Game/CharacterLibrary/<id>.json`. IDs começam por letra minúscula e contêm letras minúsculas, números, `_` ou `-`. `skills[].coins[].heads` e `tails` referenciam `animations[].id`. Animações usam `frames`, `sprite` relativo a `res://`, `duration_ms`, `impact_frame` e `speed`.

O campo **opcional** `portrait` contém um caminho `res://` existente dentro de Game. Documentos v1 antigos permanecem válidos sem ele. No personagem de demonstração `cavaleiro_sombrio`, a interface usa a ilustração padrão quando esse campo está ausente; outras fichas usam o primeiro sprite Idle como fallback. Referências a arquivos ausentes/fora do projeto são rejeitadas pelo mesmo validador no GUI e CLI.

No PowerShell, a partir da raiz do projeto:

```powershell
. .\Tools\Environment.ps1
dotnet build CharacterTool/CharacterTool.csproj -p:NuGetAudit=false
$tool = 'CharacterTool/bin/Debug/net8.0/CharacterTool.dll'
$game = (Resolve-Path Game).Path
dotnet $tool $game list -
dotnet $tool $game get cavaleiro_sombrio
dotnet $tool $game demo novo_id
dotnet $tool $game validate caminho\arquivo.json
dotnet $tool $game put caminho\arquivo.json
dotnet $tool $game import-png caminho\sprite.png
dotnet $tool $game delete novo_id
```

`put` substitui o ID após validação. `import-png` retorna o caminho para inserir no documento; não cria associações automaticamente. Alterações externas ficam disponíveis ao recarregar a ficha. A biblioteca não tem observação automática de arquivos nem resolução de conflitos entre edições concorrentes.

## Verificação reproduzível

```powershell
. .\Tools\Environment.ps1
dotnet build Game/Threadbound.csproj -p:NuGetAudit=false
python CharacterTool/test_character_tool.py
& $Godot --path Game --resolution 1680x945 -- --character-editor --editor-smoke=EditorAudit-NOVO-ID
```

Use um ID novo a cada teste. O smoke recusa diretórios existentes, opera em `Game/CharacterLibrary/.audits/<ID>` e grava resultado/captura em `PrivateReview/<ID>`. Não substitui a biblioteca principal nem evidências anteriores. A auditoria cobre campos, importação, variantes de moedas, cards, passivas, validação, salvar e recarregar. A comparação visual de 29/10/2026 está em `PrivateReview/EditorReferenceMatch-20261029/COMPARISON.md`.

## Vídeos, GIFs e sequência PNG

O **Video to Sprite Studio** está disponível na barra lateral, no botão **Vídeo / GIF** da moeda/face e na janela de edição de animações (incluindo Idle). Importa MP4, GIF, AVI, WebM e PNGs; permite seleção, segmentação local, alinhamento, pixel art e aplicação direta. Consulte o [protocolo e guia](../Tools/VideoSpriteStudio/README.md).

```powershell
dotnet $tool $game attach-animation cavaleiro_sombrio idle 'C:/.../animation.json'
dotnet $tool $game attach-coin cavaleiro_sombrio golpe_runico 1 heads 'C:/.../animation.json'
```

O índice de moeda começa em 0: `1` escolhe a Moeda 2. Use IDs consultados com `get`. Esses dois comandos validam e mantêm backup em `CharacterLibrary/.history`. A interface e CLI usam o mesmo adaptador e preservam a identidade da animação.

## Integração com Duel Mode (02/11/2026)

No duelo, o seletor **Personagens** lista as fichas do CharacterLibrary. **Próximas skills** pagina o baralho em grupos de três. No editor, **Testar no duelo** abre a ficha selecionada. O catálogo e os PNGs são recarregados do disco. Fichas genéricas usam HP/sanity, skills de ataque/guarda, poder base e moedas uniformes; não é necessário editar JSON para registrar uma ficha. Efeitos textuais e passivas arbitrárias ainda não são lógica executável. Esquiva/contra e poder diferente por moeda são rejeitados com mensagem; não são convertidos silenciosamente em ataque.

O Core continua determinando faces, destruição de moedas, dano e stagger. A configuração admite baralhos variáveis e até 12 moedas; a política de três cards foi removida apenas do registro de dados. Os personagens vinculados aos perfis existentes preservam seus especiais e custos.

Cada objeto de moeda pode possuir `heads_timing` e `tails_timing`, independentes dos PNGs da animação compartilhada:

```json
{"speed": 1.5, "duration_seconds": 0.6, "start_frame": 0, "end_frame": 2, "impact_frame": 1, "pause_seconds": 0.1, "offset_x": 0, "offset_y": 0, "scale": 1}
```

Índices JSON são base zero; UI usa base um. Duração positiva prevalece sobre speed; zero calcula duração pelo trecho/speed. Pausa é acrescentada após impacto. O Core sempre possui um ponto de resolução do golpe; `impact_frame: -1` usa o início como fallback visual. A velocidade global do duelo multiplica a velocidade da apresentação. Os frames usam suas durações individuais, com revelação no início da ação e dano apresentado no marcador de impacto. Não há clips intermediários nem finisher genérico inventado para novas fichas.

Para abrir diretamente uma ficha pelo CLI:

```powershell
& $Godot --path Game -- --duel --duel-character=teste_moedas_135942
```

Auditoria com RNG injetado somente no teste, HTH na primeira rodada e continuação determinística até o fim:

```powershell
& $Godot --path Game -- --duel --duel-character=teste_moedas_135942 --editor-runtime-audit
```

As descrições anteriores desta página sobre faixas individuais de sprites representam a UI antiga. A ficha usa seleção de animações prontas; a preparação fica no Video to Sprite Studio.

## Combat Engine V2

O duelo normal agora usa `threadbound-v2`; `--legacy-duel` mantém as regras antigas para regressão.

- **DECK · V2**: adicionar cópias com IDs próprios, remover, ordenar e salvar. **HP / SP / DEFESA** edita atributos.
- **DADOS DA CARTA**: base, modificadores independentes CARA/COROA, elemento, tipo físico, retenção, carta especial, efeitos executáveis e metadados de evolução.
- **VITÓRIA** configura o ataque da comparação vencida e do empate; **DERROTA** configura a defesa da comparação perdida. CARA/COROA permanecem para o combo pós-Clash. Os quatro slots têm timing e biblioteca Ready próprios.
- **PASSIVAS**: construtor visual de eventos, condições ALL/ANY, filtros, contadores, ações, consumo, reset e persistência. Operações disponíveis aparecem na interface; operações não suportadas são rejeitadas.
- A compra normal mantém cinco cartas. Recompensa de passiva pode ser a sexta, por decisão explícita do usuário; a rodada continua limitada a quatro ações.

O campo legado `destroyed` representa DERROTA/DEFESA. Na automação, `attach-coin <id> <skill> <indice-0> <heads|tails|victory|defeat> <manifest>` aceita os slots novos; `destroyed` também continua válido. Se um slot de resultado ainda não existir, o comando cria um ID de animação independente antes de aplicar o manifesto. Nenhuma interface precisa de cliques automatizados ou edição de arquivos internos.

Os detalhes de campos, semântica e limites estão em `Core/Duel/COMBAT_ENGINE_V2.md`. A evolução de cartas é metadado preparado; não existe economia ou progressão de campanha inventada.
