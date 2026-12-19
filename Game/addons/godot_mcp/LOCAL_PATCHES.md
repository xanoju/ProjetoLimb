# Ajustes locais para Threadbound — 2026-11-04

Origem reutilizada: `E:/portable-agent-workspace-v2/addons/godot_mcp`, manifesto do plugin 1.0.8, licença MIT preservada. Nenhum download, atualização de fornecedor ou instalação global foi realizado.

Os 99 arquivos originais e hashes foram registrados em `PrivateReview/Godot-MCP-20261104T125415126175/restored-plugin-manifest.json`. As cópias anteriores aos ajustes abaixo estão em `before/shutdown-fix` na mesma evidência.

- `mcp_server_core.gd`: cleanup esvazia os registros legado e compartilhado e libera executor/transport. Rompe a referência Core → Callable → DebugTools → Core observada no encerramento.
- `mcp_server_native.gd`: chama cleanup, libera os módulos e remove seu metadado do Engine; expõe `is_runtime_running()` para o contrato já utilizado pelo CLI doctor.
- `editor_tools_native.gd`: aguarda `process_frame` antes de play, evitando criar o diálogo de progresso do build C# durante a execução diferida do HTTP.
- `debug_tools_native.gd`: converte max_depth para int no envio ao runtime probe. O JSON chega como float e o probe exige int.

Validação real: importação completa sem erros de parse, encerramento sem o leak de dez recursos, MCP inicia/para/reinicia o projeto C#, árvore profunda chega ao SubViewport, capturas de editor/runtime/arena e doctor confirma o play. Ver `Docs/GODOT_MCP_SETUP.md` e `final-mcp-validation-v3` para comandos, respostas e limitações.

Nenhuma regra de combate foi alterada por esses ajustes.
