---
name: godot-development-workflow
description: "Desenvolver e validar o Threadbound em Godot 4.6 .NET/C#, reutilizando a arquitetura e o MCP Godot existentes."
---

# Godot Development Workflow

Use a raiz `limbus-reconstruction` e somente `Game/project.godot`. Os projetos em `PrivateReview` são evidências ou backups. Leia [references/project-map.md](references/project-map.md) apenas para localizar o subsistema ou escolher comandos de validação.

Recupere o estado atual com status/diff e busca pelo símbolo solicitado. Preserve implementações pendentes, fichas, saves, sessões de sprites e rascunhos abertos; não reinicie uma investigação concluída sem evidência de mudança.

Separe a alteração entre Core determinístico, apresentação e dados/editor. Para pedidos visuais, preserve RNG, moedas, fórmulas e resultados do Core. Mudanças matemáticas só pertencem a uma solicitação explícita de regras; não substitua as regras próprias do Threadbound pelas originais de Limbus Company.

Reutilize `Game/.gdmcp/bin/gdmcp.exe`, executado a partir de `Game`, começando por `--json doctor` e `--json editor state`. Use comandos de domínio e esquemas específicos; não carregue o catálogo inteiro nem instale outro MCP. Verifique processos e o projeto antes de iniciar um editor. Nunca feche uma instância com trabalho não salvo para atualizar o código.

Use o Godot .NET 4.6 e o SDK .NET 8 locais de `Tools/Environment.ps1`. Consulte a API instalada quando houver dúvida de versão. As referências externas `godot-csharp` e `godot-ui-control` miram 4.7: não importe `offset_transform_*`, `VirtualJoystick` ou alterações de framework sem confirmar suporte no 4.6. Para UI, reutilize Containers, Theme, sinais e foco já presentes.

Valide com o menor teste que cubra a mudança; amplie para integração e regressão quando alterar contratos compartilhados, persistência, navegação ou Core. Uma instalação de skills ou investigação de leitura não pede build nem suíte de combate.

Mudanças visuais exigem uso real da interface, capturas e comparação com o pedido. Confirme visibilidade, ancestralidade e coordenadas transformadas antes de automatizar um clique. JSON legível e build aprovado não provam animação ou navegação funcional.

Use scripts determinísticos para operações repetidas. Grave cada execução em um destino novo, preserve erros, relate testes realmente executados e limitações. Não faça instalações globais ou mudanças em serviços/configuração sem necessidade e autorização correspondentes.
