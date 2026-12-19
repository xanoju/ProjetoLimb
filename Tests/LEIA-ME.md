# Testes Automatizados (`Tests/`)

## Para que serve (explicação simples)
É a "banca de verificação rápida" do código. Em menos de 1 segundo, roda centenas de checagens automáticas para garantir que alterações em personagens, sons, luzes, rastros, moedas ou regras de batalha não quebraram nada no resto do jogo.

## Como a programação funciona aqui
1. Projeto console .NET (`Threadbound.Tests.csproj`) que referencia `Core/` e `Presentation/` diretamente (sem abrir janela Godot).
2. `Program.cs` registra testes com `Test(nome, acao)` e assertivas `Check(...)` / `Near(...)`, imprimindo `Tests: <N> passed, <F> failed`.
3. Módulos separados como `SkillLightTests.cs` e `CombatMosaicTests.cs` testam presets, validação de faixas numéricas e regeneração de IDs em luzes e mosaicos.
4. Também valida fichas reais do elenco (`Game/CharacterLibrary/paladino_duelo.json`), cópia independente de moedas (`CopyAnimationContent`), sons por fase e configurações de `MotionTrailSettings`.

## Arquivos principais
- `Tests/Program.cs`: suíte principal (189 testes unitários passando no baseline atual).
- `Tests/SkillLightTests.cs` e `Tests/CombatMosaicTests.cs`: testes focados em luzes de skill e mosaico cinematográfico.

## Regras de ouro (não quebrar)
- Toda lógica nova não trivial em `Core/` ou `Presentation/` deve deixar pelo menos um teste novo aqui.
- Sempre executar `dotnet run --project Tests/Threadbound.Tests.csproj --no-restore` após qualquer alteração em C# ou em `paladino_duelo.json`.
