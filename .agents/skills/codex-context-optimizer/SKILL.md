---
name: codex-context-optimizer
description: "Auditar desperdício de contexto, leituras e chamadas repetidas quando o usuário pede otimização de tokens ou do fluxo Codex."
---

# Codex Context Optimizer

Otimize trabalho concluído por contexto consumido, mantendo a profundidade necessária. Esta skill atende auditorias de eficiência; não precisa ser carregada em toda alteração do jogo.

- Identifique o desperdício observado: histórico antigo, instruções sobrepostas, leituras completas, buscas amplas, logs ou descobertas de ferramentas repetidas. Diferencie evidência de estimativa; bytes e linhas não são tokens faturados.
- Comece por `git status --short` e `git diff --stat`. Se a pasta estiver inteiramente não rastreada, um diff vazio não demonstra ausência de alterações: preserve snapshots dos arquivos que pretende tocar.
- Localize símbolos com `rg -n` ou arquivos com `rg --files` nos diretórios prováveis; depois leia o trecho encontrado. Amplie a busca quando houver dependências não esclarecidas.
- Use [scripts/Search-Project.ps1](scripts/Search-Project.ps1) para busca e leitura por linhas, inclusive fora da raiz atual. Ele retorna JSON, sinaliza amostragem e não escreve arquivos. `-Limit 0` remove a amostragem; `-LineCount 0` lê o restante do arquivo.
- Preserve logs completos em uma pasta nova de evidências; traga ao contexto comando, código de saída, bloco de erro relevante e caminho do log. Não esconda falhas para encurtar a saída.
- Agrupe leituras independentes; mantenha edições, decisões dependentes e validações em sequência. Consulte ferramentas MCP progressivamente e reaproveite evidências ainda válidas, verificando mudanças nos arquivos antes de reutilizá-las.
- Para outra conversa, produza um handoff por objetivo com links para os artefatos, sem repetir a transcrição. Não transforme resultados antigos em confirmação do estado atual.

Não imponha cotas de tokens, arquivos, agentes ou tentativas; não reduza raciocínio, troque modelos, desative MCPs nem altere configurações globais por suposição. Recursos anunciados pelo host podem usar descoberta sob demanda: quantidade de servidores não mede sozinha o contexto consumido.

Entregue achados, correções aplicadas, evidências e ganhos medidos ou ainda não medidos. Economia na cota e efeitos de cache exigem medição real; respostas menores, isoladamente, não comprovam produtividade.
