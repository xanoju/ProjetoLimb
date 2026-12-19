# Executar e verificar

## Fluxo atual — Combat Engine V2

1. Execute **Play.cmd**. Em **Nova expedição**, escolha a ficha e o oponente salvos no Character Editor.
2. No mapa, use **Editar personagem, deck e skills** e **Configurar encontro e cinematografia** antes de iniciar o encontro. O editor volta ao mesmo nó ao fechar.
3. Em **ENTRAR NO ENCONTRO**, selecione as cartas e confirme. Ações por rodada: 1, 2, 3, 4, 4…; cada moeda usa sua animação de face real. Vitória/derrota da comparação usa os slots de ataque/defesa correspondentes.
4. O botão de velocidade oferece níveis 1–5; normal é 0,5×. A escolha persiste. P pausa, S pula a apresentação sem novo sorteio. O turno seguinte espera sua seleção.
5. Saia entre rodadas para salvar. **Continuar** → **RETOMAR ENCONTRO SALVO** restaura a mesma mão, RNG, HP, passivas e histórico. Um encerramento durante animação retoma o último limite de rodada salvo.
6. No Skill Builder, use **PRÉVIA NO DUELO** ou **Ver no combate** na janela de timing. No gerenciador, **Testar dash** e **Próxima troca** usam a mesma apresentação real. A prévia é isolada dos saves.
7. **Vídeo → extrair sprites** abre o Video to Sprite Studio. Salve um pacote em **Animations/Ready** e associe-o ao slot da moeda no editor.

A campanha V2 grava em `.tools/appdata/Godot/app_userdata/Threadbound - Expedition Zero/duel-expedition.json`; os arquivos `.bak` conservam as versões anteriores. A campanha antiga permanece em `expedition.json` e tem botões separados no menu. Oficinas e relíquias da rota V2 permitem gerenciar a ficha; economia e bônus legados não foram convertidos automaticamente.

Regressão atual (PowerShell, na raiz do projeto):

```powershell
.\Tools\TestSharedIntegration.ps1
```

O script usa SDK/Godot locais, salva comandos/saídas/códigos em uma pasta única e não instala dependências. `-SkipVisual` executa apenas a parte de dados/backend. [Relatório e limites](Docs/INTEGRACAO_FERRAMENTAS.md).

As instruções abaixo são históricas e incluem os modos legados.


## Coin Animation Director —26/10/2026

No DUEL MODE2.0, selecione **ATTACK1 · CORTE RÁPIDO**. Cada face seleciona um movimento pelo índice original da moeda; o vencedor conclui com um finisher visual sem dano extra. **P** pausa/retoma, **S** pula a reprodução, **L** abre o laboratório separado de faces fixas. R/M/J mantêm velocidade, movimento reduzido e diário.

Teste: `TestCoinDirector.cmd`. Gravação real: `CaptureCoinDirector.cmd`. Definições: `Data/Animation/duel-animations.json`. [Implementação](Reports/COIN_ANIMATION_DIRECTOR.md) e [arte provisória](Reports/COIN_ANIMATION_PROVISIONAL.md).

A velocidade normal está na metade da configuração anterior. Durante Clash, o vencedor de cada troca avança e o oponente recua sem retornar ao ponto inicial. **L → VIRADA** demonstra duas vitórias de Mara, uma resposta do Sentinela e a retomada de Mara. Selecione o cenário e confirme com Espaço. [Detalhes do Clash dinâmico](Reports/DYNAMIC_CLASH.md).

## DUEL MODE 2.0 — duelo manual 1×1

Abra **PlayDuel.cmd**, ou `Play.cmd` → **DUEL MODE 2.0**. Leia a intenção inimiga, escolha carta por clique ou **1/2/3** e confirme com **Espaço/Enter**. O modo espera sua escolha em cada rodada. **R** alterna velocidade, **M** reduz movimento, **J** abre regras/diário e **Esc** volta ao menu entre rodadas. O botão de exportação salva a auditoria em `PrivateReview/DuelMode2/Logs`.

Dados: `Data/Duel/duel.json`. Teste específico: **TestDuel.cmd**. Veja [DUEL_MODE_2](Reports/DUEL_MODE_2.md) para fórmulas, cobertura e o incidente de save identificado e corrigido no primeiro teste. Este é um modo separado; suas regras não substituem as da campanha abaixo.

## Jogar no Windows

1. Abra esta pasta e execute **Play.cmd**. Ele compila com o SDK local e abre a janela Godot.
2. Clique em **INICIAR EXPEDIÇÃO**. Há duas habilidades na mão de cada agente, mais defesa e, após nível 6, a habilidade Limit quando houver recursos suficientes.
3. Escolha habilidade e intenção inimiga nos seletores. Um alvo mais lento pode ser redirecionado; o menu mostra a previsão simplificada da primeira troca.
4. Confirme por botão ou **Espaço**. Acompanhe cada moeda no banner e no histórico. **S** pula a apresentação sem alterar o resultado.
5. Receba recompensas, escolha a rota, descanse, visite a loja e conclua o farol. **Esc** salva e volta ao menu. **Continuar** retoma inclusive uma batalha no limite de rodada.

Tônicos e montagem da equipe ficam bloqueados durante uma batalha. Em derrota, **Reiniciar encontro** recupera a equipe e reinicia o encontro com sua seed. Encontros livres usam uma campanha temporária e não sobrescrevem o save principal. Iniciar uma nova expedição substitui o save anterior.

## Abrir no editor / F5

Execute **StartEditor.cmd**, espere o editor importar o projeto e pressione **F5**. O arquivo é `Game/project.godot`. Use esse atalho para que o editor encontre o SDK portátil; abrir o executável do editor fora dele não herda o ambiente local. F8 encerra o jogo no editor.

SDK .NET 8.0.426 e Godot 4.6 stable .NET estão em `.tools`. Foram obtidos das distribuições oficiais e verificados por hash. Não precisam de instalação global. Não apague `.tools` antes de substituí-la por dependências equivalentes; ela está ignorada pelo Git, portanto um clone do código sozinho não as inclui.

Os atalhos alteram variáveis apenas no próprio processo. Godot utiliza o modo portátil `_sc_`; dados/configurações do editor ficam em `.tools/godot/.../editor_data`. O `APPDATA` local do processo é `.tools/appdata`; o save é `Godot/app_userdata/Threadbound - Expedition Zero/expedition.json` dentro dela. Não há gravação na instalação do jogo pesquisado.

## Testar

Execute **Test.cmd**. Ele executa os testes C#, compila, importa a cena sem interface e depois abre uma janela para o teste de GUI. A janela fecha automaticamente ao terminar. O teste usa seu próprio save `TestResults/ui-smoke-save.json`; não apaga a campanha do jogador.

O runner .NET é um executável de testes próprio, sem pacotes externos de teste, e retorna código diferente de zero se uma asserção falhar. Use `dotnet run --project Tests/Threadbound.Tests.csproj -- <pasta-raiz>` com o ambiente de `Tools/Environment.ps1` para executar apenas o núcleo. `dotnet test` não executa esse runner.

Saídas: `CoreTests.json`, `GodotSmoke.json`, `Import.log`, `GodotSmoke.log` e capturas PNG. O teste visual injeta eventos pelo Viewport/entrada do Godot e verifica botões e teclado; não automatiza o mouse físico do Windows.

## Inspeção de regras e dados

Edite os JSONs em `Data/`, execute Build.cmd e reinicie. Eles são copiados para `Game/Resources/Data` durante o build. A carga valida tipos, enums, campos obrigatórios/desconhecidos e integridade semântica/referencial. Os esquemas gerados estão em `Data/Schemas`; o validador implementa o subconjunto emitido, não todo o padrão JSON Schema.

O botão **Salvar histórico estruturado** exporta os eventos da batalha atual para `user://last-battle-events.json`. O histórico visual conserva todas as rodadas da sessão; o save guarda estado/RNG, não o histórico anterior ao carregamento.

Verificação manual curta: iniciar batalha, alterar as duas listas de um agente, confirmar, inspecionar moedas e HP, pular, usar defesa, salvar com Esc, continuar, concluir encontro, receber recompensa e testar reinício após derrota. Em Configurações, teste som e as quatro velocidades de reprodução.

## Laboratório visual opcional

No menu lateral, abra Visual Reference Mode. A usa figuras procedurais; B usa texturas animadas próprias e prefere um pacote autorizado futuro, quando existir. Na arena, alterne A/B, escolha habilidades e alvos, confirme e use S para pular. O cenário de laboratório é temporário e não sobrescreve a expedição normal. Reiniciar cenário repete a seed 2048.

Teste adicional: TestVisual.cmd. Arte própria em Game/Art/VisualLab; pacote externo em Game/TestAssets, opcional e ignorado pelo Git/importador. Autorização dos assets oficiais: NÃO CONFIRMADA; eles não integram esta entrega nem são necessários para concluir a fase. Procedimentos de manifesto/importação/remoção: Reports/ANIMATION_INTEGRATION.md. O comando Tools/RemoveReferencePack.ps1 mostra uma prévia; -Apply remove somente TestAssets com verificações de caminho. Não remove a arte própria, o núcleo nem o save.


## Apresentação ampliada — 25/10/2026

As batalhas agora abrem com arena ampla, cenário e ilustrações próprias, cartas na faixa inferior e conexões de alvo. Clique numa carta; clique num inimigo para selecionar/ciclar sua intenção. Clique num aliado para escolher o grupo ativo. ALVO também cicla as intenções. Espaço confirma; S pula. A/B mantém acesso à apresentação anterior. O modo novo também é usado na campanha, sem mudar o Core.

Há duas bases visuais reutilizadas entre unidades e três poses de Mara; não são personagens ou animações oficiais. A reconstrução permanece em andamento. Evidências, comparação e limites: Reports/VISUAL_DIRECTION_IMPLEMENTED.md. Novo teste de input/layout: TestDirection.cmd.
