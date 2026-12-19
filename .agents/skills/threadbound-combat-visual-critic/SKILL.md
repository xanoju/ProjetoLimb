---
name: threadbound-combat-visual-critic
description: Criticar a apresentação real do combate Threadbound, incluindo animação e seleção de cartas, transição planejamento-batalha, Clash, VFX, câmera e retorno. Usar em auditorias visuais e revisão dessas mudanças, com evidências do Godot.
---

# Crítico visual do combate Threadbound

Avalie o que o jogador consegue compreender e acompanhar. Trabalhe no projeto `limbus-reconstruction-clash-v2`, Godot 4.6 .NET / SDK 8.0.426. Não atualizar engine para seguir exemplos de outra versão.

Leia `Game/Scripts/Duel/LEIA-ME.md`, `Game/Scripts/Cinematics/LEIA-ME.md` e os símbolos relacionados ao pedido. Verifique pelo MCP o caminho do projeto e a sessão runtime antes de interagir; a CLI pode estar na pasta irmã, mas a sessão deve ser da v2. Não reinicie ou encerre trabalho aberto desconhecido.

## Evidência que sustenta a crítica

Acompanhe um duelo real desde o planejamento: mão sem seleção, hover/foco, encaixe e retirada de cartas, confirmação, saída dos docks, dash, comparação de moedas, dano e retorno dos controles. Inclua uma rodada com múltiplas ações quando o deck permitir. Registre quando faltar conteúdo para exercitar um cenário.

Examine a continuidade mão → slot de ação → painel de Clash: identidade, nome, poder, moedas, ordem e vínculo com o lutador. Verifique se a carta sai com a bandeja, se vira um placeholder durante a transição e como o painel troca de carta entre pares. Inspecione drag válido, inválido e cancelado conforme o escopo da mudança.

Julgue movimento por sequência ou vídeo; screenshot isolada sustenta apenas observações daquele instante. Registre resolução real do viewport, personagens, skills, velocidade e forma de reprodução. Diferencie tempo de parede de tempo da apresentação. Capturas por MCP podem perder eventos curtos; não atribua FPS, duração ou ausência de efeito sem medição apropriada.

O `SharedCombatPreview` usa o Core e o DuelView reais, mas `IsToolPreview` desativa efeitos exclusivos como o slash wipe. Prévia do diretor não certifica a transição completa do duelo normal. Não usar Pular para aprovar a continuidade da animação.

## Critérios de julgamento

- Cartas: hierarquia e contraste, textos legíveis, resposta de hover/seleção, destino de drag claro, ordem visível e transição entre mão/slot/Clash compreensível.
- Transições: antecipação antes da saída, ausência de placeholders involuntários, entrada do foco de combate e retorno da HUD sem resíduos. Compare velocidade normal e outra velocidade se a questão envolver sincronismo.
- Combate: autoria clara de ataque/defesa, silhueta e direção legíveis, contato, reação, dano no impacto, hitstop e intervalo entre ações compreensíveis.
- VFX: origem coerente com sua função (contato, emissor, corpo ou área), proporção em relação ao corpo, contraste, oclusão, brilho, camadas, repetição e limpeza. Separe slash wipe, mosaico, rastros, iluminação e VFX embutidos nos frames.
- Câmera: enquadramento de corpos e armas, estabilidade de escala e pés/sombras, intenção do zoom e retorno. Há reposicionamento instantâneo deliberado no início de Combat; não chamar todo salto de bug sem identificar a fase.

## Contratos do projeto

Preserve Core, RNG, resultados de moedas/dano, fichas, saves, arte IAPunk e rascunhos existentes. Revisão visual não autoriza alteração de regras. Hitstop não deve congelar `Engine.TimeScale`. HUD fica acima das camadas de atmosfera/mosaico.

VFX autorais são desenhados por frame: contador de spawns procedurais igual a zero não significa ausência de efeitos. `EnableProceduralCollisionVfx` fica desligado por padrão; não o habilitar apenas para acrescentar brilho. Preserve a independência CARA/COROA/VITÓRIA/DERROTA e a distinção entre clipe temporal e variante visual.

Use os ajustes e contratos existentes antes de propor outro editor ou substituir a arte por formas genéricas. Não grave preferências, fichas ou presets só para uma captura sem registrar essa mudança e preservar o estado anterior.

## Entrega e decisão

Classifique cada achado como **observado**, **inferido pelo código** ou **sugestão estética**. Para cada um, dê evidência/momento, consequência para o jogador, prioridade e menor intervenção recomendada. Cite arquivo/linha como causa candidata, sem tratar leitura de código como prova de um defeito visual.

Priorize bloqueios de interação/compreensão, perda de continuidade, distração/oclusão e depois polimento. Não invente defeitos nem notas para completar categorias. Inclua também o que já funciona e deve ser preservado.

Se houver correção autorizada, faça a menor mudança pertinente, execute o teste que cobre o contrato afetado e repita o mesmo percurso visual antes/depois. Build e teste numérico não aprovam animação. Declare os cenários não exercitados e qualquer bloqueio real de ferramentas. Não contorne recusas de aprovação do MCP por outra ferramenta.
