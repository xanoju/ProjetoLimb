# Loading screen de batalha (`Game/Scripts/Loading/`)

## Para que serve
Antes de uma luta começar pelo menu (escolha de lutador, troca de personagem no duelo, "Entrar no encontro" da
expedição), aparece uma tela que carrega na memória as imagens dos dois personagens. O duelo então abre usando
essas imagens em vez de ler do disco.

Visual: o inimigo em cima e o jogador embaixo, cada um na mesma faixa do cut-in de vitória no Clash
(`CutInBandRenderer`, com a imagem/foco de cut-in da ficha), mostrando o nome do personagem no lugar da skill.
As duas faixas ficam inclinadas (7°, `TiltDegrees`) e, atrás de cada uma, corre o vento de batalha
(`Shaders/BattleDirectionalWind.gdshader`, preset "Classic Wind" do VFX Studio) na cor do personagem, indo na direção
do adversário. No meio, "VS" dentro de um anel de progresso, com a porcentagem pequena embaixo.

## Lista de imagens por personagem
`Game/CharacterLibrary/Loading/<id>.json` (fica numa subpasta para não ser confundido com uma ficha de personagem):

```json
{
  "version": 1,
  "character": "paladino_duelo",
  "mode": "sprites",          // "sprites" (hoje) ou "rig" (rigid body)
  "source_hash": "…",         // hash da ficha; mudou a ficha → "sprites" é regenerado
  "sprites": ["res://CharacterLibrary/assets/….png", …],
  "extra": [],                // imagens a mais que você quer carregar (nunca sobrescrito)
  "rig": { "folder": "res://CharacterLibrary/Parts/cyborg", "images": [] }   // opcional, usado no modo rig
}
```

- `sprites` é gerado a partir de todas as imagens citadas na ficha: quando falta, quando a ficha muda e quando a
  ficha é salva no editor. `mode`, `extra` e `rig` são seus e sobrevivem à regeneração.
- Imagem citada que não existe no disco é pulada com um aviso só por personagem.
- Imagem que o duelo pedir e não estiver na lista continua sendo lida do disco, como antes.
- **Modo rig:** carrega também as peças de `rig.folder` (todas as PNGs, ou só `rig.images`). O duelo ainda desenha
  os sprites; quando o duelo aprender a desenhar rigs, ele usará essas peças já carregadas.

## Como funciona
1. `CharacterLoadManifest.cs` lê/gera o json. `BattleLoadingScreen.cs` decodifica as PNGs em threads de fundo.
2. `SpriteMemoryCache.cs` guarda só a área recortada de cada sprite (o que vai para a GPU) e os metadados
   (`SpriteSourceMetadata.Prime`), então o duelo não decodifica nem varre pixels de novo.
3. Em paralelo, o efeito de corte de tela (PixelFX slash-wipe) é pré-calculado (`DuelView.PrebakeSlashWipe`);
   era ele que travava ~4,7 s na primeira luta da sessão.
4. `GameApp.BattleLoading.cs` (`LoadBattle`) mostra a tela e só então cria o duelo. Auditorias automáticas que
   chamam `ShowDuel()` direto não passam pela tela.

## Auditoria
`--battle-loading-audit=<dir>` abre o duelo pela tela, captura a tela e o duelo e confere que o duelo usou os
sprites da memória. `--battle-loading-baseline` junto mede o duelo aberto sem a tela.
