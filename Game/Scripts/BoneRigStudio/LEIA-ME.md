# Rig de Bones (`Game/Scripts/BoneRigStudio/`)

## Para que serve (explicação simples)
Editor de animação "cut-out" com peças rígidas. Cada PNG em `Game/CharacterLibrary/Parts/<personagem>/` é uma peça
presa a um bone (cabeça, antebraço, coxa...). Você gira/move/escala os bones e grava keys numa timeline para criar
animações (idle, golpes...). Abre pelo menu **Rig de Bones** ou com `--bone-rig-studio`.

## Como funciona
1. `BoneRigDocument.cs` é o modelo: `RigBone` (imagem, pai, junta/pivô, ordem base, visível), `RigAnimation`
   (fps, frames, loop, tracks) e `RigKey` (rotação, X/Y, escala, visível, Z, easing). `Sample` interpola as keys
   (em loop, a última key volta para a primeira) e `Evaluate` monta `pai * T(pivô+offset) * R * S * T(-pivô)`.
2. As imagens são todas do mesmo tamanho e já alinhadas: na pose de descanso todo transform é identidade e o
   personagem aparece igual ao original.
3. `BoneRigStore` lê/salva `rig.json` na pasta das peças (gravação atômica). PNG novo na pasta vira bone novo
   automaticamente ao abrir; sem `rig.json`, um rig inicial é montado pelos nomes (`thigh-left`, `forearm-right`...).
4. `BoneRigCanvas.cs` desenha o palco, onion skin e bones; `BoneRigTimeline.cs` é a dope sheet;
   `BoneRigStudioView*.cs` junta tudo com inspetor, desfazer/refazer e atalhos.

## Uso rápido
- Arrastar peça: girar · Shift: mover · Ctrl: escalar · botão direito/meio: mover vista · roda: zoom · F: enquadrar.
- Modo esqueleto (B): arrastar uma peça move a junta dela (pivô) na pose de descanso.
- Espaço: tocar · ←/→: frame · Shift+←/→: key · K: key · Shift+K: key em todos · Del: apagar key · O: onion · H: mostrar/esconder bones.
- Timeline: duplo clique cria key, arrastar losango muda o frame. Ctrl+S salva, Esc fecha (pergunta se há alterações).

## Esqueleto sem sprites ("Novo esqueleto")
O botão **Novo esqueleto** pede um nome (vira a pasta `CharacterLibrary/Parts/<nome>`) e como começar:
- **Humanoide (22 partes):** os mesmos ossos do cyborg (mesmos IDs, pais, juntas e ordem). Com
  "Trazer as animações do cyborg" marcado, as animações dele vêm junto e tocam sem ajuste.
- **Vazio:** só um osso raiz. "+ Osso filho" pendura um osso novo no selecionado; "Remover" apaga o
  selecionado (os filhos passam para o pai dele). Serve para criaturas, caudas, asas etc.

Osso sem PNG aparece como uma cápsula ("manequim"): esquerda azul, direita laranja, rosto escuro.
Ela fica no campo `shape` do osso no `rig.json` e é editada em **FORMA** no inspetor, ou no modo esqueleto
(Shift+arrastar move a forma, Ctrl+arrastar estica a ponta). O campo **ID** é o nome interno: animações
e arquivos usam ele. Um PNG `NN-<id>.png` salvo na pasta "veste" o osso de mesmo ID ao reabrir
(ex.: `10-torso.png` → osso `torso`), sem criar osso novo.

## Auditoria
`--bone-rig-studio-audit=<dir>` copia `Parts/cyborg` para `<dir>/parts`, testa keys/desfazer/mover/salvar, cria esqueletos
humanoide e vazio sem sprites nessa pasta isolada e grava
capturas. Nunca altera o `rig.json` real. Não usar `--headless`.

## Ainda não faz
O duelo não usa estes rigs; por enquanto as animações existem só no editor.
