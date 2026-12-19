# Perfis e Cenários de Combate (`Game/CombatPresentation/`)

## Para que serve (explicação simples)
Guarda as "receitas de câmera e direção" de cada arena e combate. Em vez de alterar código para mudar zoom, distância entre os lutadores, estilo das barras cinematográficas ou velocidade do dash, o Gerenciador/Diretor de Combate salva esses ajustes aqui em arquivos JSON.

## Como a programação funciona aqui
1. `CombatCinemaStore.cs` (em `Game/Scripts/Cinematics/`) lê e grava arquivos `CombatCinemaProfile` dentro desta pasta usando escrita atômica e validação (`CombatCinemaProfile.Validate()`).
2. `Presets/duel-v6.json` guarda o preset padrão global do modo duelo.
3. `Encounters/` guarda configurações específicas por arena e encontro (`demo-arena--duel.json`, `demo-arena--dynamic-demo.json`), resolvidas por `CombatCinemaStore.EncounterPath(map, encounter)`.
4. Cada salvamento guarda snapshots automáticos em `.history/` para recuperação segura.

## Arquivos principais
- `Presets/duel-v6.json`: perfil cinematográfico padrão do Duelo 2.0 / Diretor V6.
- `Encounters/demo-arena--duel.json` e `demo-arena--dynamic-demo.json`: configurações de encontro da arena demo.

## Regras de ouro (não quebrar)
- **Elenco fechado:** os atores configurados nos presets e encontros devem apontar apenas para `paladino_duelo` e `brawler_robot`.
- **Caminho literal único:** `CombatCinemaStore.cs` resolve esta pasta por `Path.Combine(game, "CombatPresentation")`.
- **Somente apresentação:** perfis aqui controlam câmera, escala, mosaico, rastro, sombras e iluminação — nunca dano ou RNG.
