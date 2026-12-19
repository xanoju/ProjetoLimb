---
name: project-handoff
description: "Preparar uma retomada compacta do Threadbound em outra conversa quando o usuário pede handoff, transferência ou nova sessão."
---

# Project Handoff

Produza um mapa para o objetivo da próxima sessão, não um resumo de toda a conversa. Use o objetivo informado; se ele não estiver definido, registre essa pendência sem inventar uma funcionalidade.

Verifique status/diff e somente os arquivos ou relatórios necessários para distinguir trabalho concluído, pendente e não validado. Registre a data da verificação; estado de processos, MCP e arquivos pode mudar depois.

Use [assets/handoff-template.md](assets/handoff-template.md) como ponto de partida. Preencha decisões e restrições, caminhos relevantes em ordem de leitura, problemas já resolvidos, alterações pendentes, testes executados, testes restantes e o próximo passo concreto. Prefira referências às evidências a cópias de logs ou JSONs.

Crie `Handoffs/HANDOFF-<timestamp>-<objetivo>.md` na raiz do projeto com nome único. Verifique destinos existentes; não sobrescreva um documento sem lê-lo. O template é uma estrutura adaptável, não um limite de tamanho ou de investigação.

Inclua uma mensagem pronta com o caminho absoluto do handoff, o objetivo e a raiz `C:\Users\User\Documents\ChatGPT\super\limbus-reconstruction`. As skills do projeto são descobertas nessa raiz e em `Game`, não na pasta pai `super`.

Não inclua credenciais, conteúdo de autenticação, transcrições completas nem afirmações de testes sem evidência. Registre comandos por nome e caminhos; não copie argumentos que contenham segredos. Não inicie outra conversa automaticamente.

Para retomar, leia o handoff inteiro e revalide apenas o estado volátil e o necessário para a nova tarefa. Relatórios antigos são evidência histórica, não prova de que a instalação atual foi testada. Preserve Core, saves, fichas e rascunhos; não descarte trabalho para fazer o estado coincidir com o documento.

Entregue o caminho e a mensagem pronta. Não crie instruções globais ou diários duplicados para uma transferência pontual.
