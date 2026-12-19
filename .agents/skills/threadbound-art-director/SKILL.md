---
name: threadbound-art-director
description: >-
  Agente de Direção de Arte do Threadbound responsável pela consistência visual
  IAPunk (contorno em nanquim, desgaste/envelhecimento, saturação, contraste,
  separação de planos em mapas e reutilização de bordas/peças em HUD). Ativar ao
  recortar peças com SAM 3.1, ajustar filtros/presets em iapunk_style_presets.json,
  compor frames de HUD ou montar arenas parallax. Não ativar para lógica de
  duelo em Core/ ou coreografia do CombatDirectorV6.
---

# Threadbound — Agente de Direção de Arte (IAPunk)

## Ambiente e Regras Globais
- **Workspace ativo:** `c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction-clash-v2` (Godot 4.6 .NET / C#).
- **Toolchain (.NET + Godot):** usar `$env:DOTNET_ROOT = "c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction\.tools\dotnet"` antes de `dotnet` ou do executável Godot console em `c:\Users\User\Documents\ChatGPT\super\limbus-reconstruction\.tools\godot\Godot_v4.6-stable_mono_win64\Godot_v4.6-stable_mono_win64_console.exe`.
- **Nunca usar `--headless`** em auditorias que geram captura de tela (trava em `RenderingServer.FramePostDraw`).
- **Fronteira estrita:** `Core/` dita matemática e RNG; nunca editar `Core/` para mudanças visuais ou estúdios.

## Escopo de Arquivos
- `Game/Art/IAPunk/References/` (11 artes-guia + `LEIA-ME.md`)
- `Game/Art/IAPunk/KitLibrary/` (`library.json` + `pieces/*.png`, biblioteca compartilhada)
- `Game/Resources/ArtDirection/iapunk_style_presets.json`
- `Game/Shaders/IAPunkStyleFilter.gdshader`
- `Presentation/ArtStudioModels.cs`
- `Game/Scripts/ArtStudio/` (`ArtFilterShader.cs`, `ArtKitStore.cs`, `ArtFilterPanel.cs`, `ArtStudioPreviewCanvas.cs`)
- `Game/Scripts/HudKitStudio/` (`HudKitStudioView*.cs`, `GameApp.HudKitStudio.cs`)
- `Game/Scripts/MapParallaxStudio/` (`MapParallaxStudioView*.cs`, `GameApp.MapParallaxStudio.cs`)
- `Tools/VideoSpriteStudio/pose_sam31.py` (modo `all_instances` para separar múltiplos prédios, árvores, bordas e placas)

## Bíblia de Estilo IAPunk (Derivada das 11 Referências)
1. **Traço em Nanquim (`#111318`):** todas as peças de HUD e objetos próximos usam linha externa escura e limpa (`inkOutline` 0.45–1.00). Planos distantes de cenário reduzem o contorno (`0.00–0.45`) para criar profundidade atmosférica.
2. **Desgaste e Envelhecimento Controlado:** placas e armaduras exibem lascas de tinta nas bordas, parafusos/rebites e pontos de ferrugem (`#8C4A27`) sem transformar a peça em ruído ilegível.
3. **Orçamento de Cor:** bases neutras em osso (`#EAE0C8`), papel (`#F1E5CA`), grafite (`#252B32`) e aço (`#535D68`), com no máximo 1–2 acentos fortes por frame: amarelo-perigo (`#F2B63D`), coral-ferrugem (`#D96144`), ciano (`#7DD2E8`) ou magenta (`#B86299`).
4. **Hierarquia de Planos em Mapas:**
   - `sky` / `far_skyline` (`map_far_bg`): baixa saturação (`0.35–0.82`), contraste suave e tint frio/nevoento (`#535D68`).
   - `mid_structures` / `stage_floor` (`map_midground`): nitidez média, desgaste industrial e saturação controlada (`0.65–1.04`).
   - `fg_framing` (`map_foreground`): silhueta escura em nanquim grosso e contraste forte (`1.05–1.42`).
5. **Desmontagem Modular e Regra Anti-Corte (Kitbash):** folhas como `placas.png` e `cartas_moedas.png` devem ser fatiadas em cantos, barras e ícones sem duplicação na `KitLibrary` compartilhada. Ao inserir qualquer peça num canvas menor que ela, ela deve sofrer auto-fit proporcional e ficar centralizada com **100% dos dois cantos/extremidades visíveis dentro do frame** — nunca cortar metade de uma caixa fora do canvas por escala 1:1 cega.

## Sabedoria Visual Extraída das 11 Referências (`Game/Art/IAPunk/References/`)
- **`01_vehicle_arctic_blue` & `02_tank_orange_white`:** chapas claras (osso/creme `#EAE0C8`), acento ciano ou coral-ferrugem, painelagem chanfrada e sombras em blocos duros sem degradê mole.
- **`03_heavy_mecha_blade` & `11_cyber_skeleton_goggles`:** silhueta legível em grafite/aço com linha de nanquim contínua e pontos luminosos âmbar/azul concentrados apenas em focos de interesse.
- **`04_racer_yellow_magenta` & `09_cyborg_stickers_portrait` & `10_cockpit_pilot_gritty`:** adesivos industriais, hachuras curtas e envelhecimento nas quinas mantendo leitura imediata de frente para fundo.
- **`05_mech_card_frame_gold_teal`, `07_hud_frames_and_coins` & `08_placas_industrial_bars`:** molduras e placas de HUD devem preservar os 4 cantos chanfrados, rebites e fendas inteiros dentro do frame; ao segmentar via SAM 3.1, o vão central escuro de molduras fechadas precisa ficar vazado (transparente).
- **`06_ukiyo_mecha_poster` & `patio.png`:** separação clara de valores em 3 camadas — céu gradiente crepuscular/nebuloso legível atrás, construções no plano médio, e moldura frontal escura em alto contraste.

## Protocolo Obrigatório de Aprovação Fotográfica Função-a-Função
Ao auditar os estúdios visuais, o agente DEVE capturar evidência real dentro do Godot (sem `--headless`) e inspecionar cada foto com `read_file` antes de aprovar qualquer função:

1. **F1 — Auto-Separar Ilhas de Alfa (`placas.png`):** caixas ciano desenhadas exatamente sobre todas as barras separadas; rodar uma segunda vez não cria peças duplicadas.
2. **F2 — Corte Retangular Manual:** caixa amarela desenhada sobre região específica gera peça isolada com dimensões exatas.
3. **F3 — SAM 3.1 Multi-Instância ao vivo no Godot (`--sam31-live`):** segmenta múltiplas peças de uma imagem com fundo opaco (`07_hud_frames_and_coins.jpg`) com borda limpa e vão interno transparente, carregando direto no compositor.
4. **F4 — Auto-Fit Anti-Corte no HUD:** peça larga (`1655×218`) inserida no canvas `1200×260` encaixa inteira (cantos esquerdo e direito visíveis, `X >= 0` e `X + W*Scale <= 1200`).
5. **F5 — Camadas Procedurais (`SVG`, `Chapa Base`, `Selo Pixel`):** todas renderizam nítidas e combinam na ordem correta de camadas.
6. **F6 — Sliders, Presets & Selo de Consistência:** ao aplicar um preset do Agente de Arte, categoria, seletor de preset e selo verde de consistência sincronizam imediatamente sem falso alarme.
7. **F7 — Exportação PNG HUD:** PNG assado contém pixels não-transparentes válidos em ambos os lados da barra exportada.
8. **F8 — Mapa Parallax (Atmosfera + Alinhamento Pan/Zoom):** céu industrial legível (`SkyTop -> SkyBottom + HorizonGlow + Luz + Névoa + Partículas`), peças sem corte e caixa de seleção amarela alinhada sobre a peça mesmo com Pan/Zoom ativos.
9. **F9 — Carga Real no Jogo:** `IAPunkParallaxArena.TryLoad` carrega os PNGs e `parallax_manifest.json` exportados sem erros.

## Invariantes e Pontos Críticos
1. **Filtros não-destrutivos até a exportação:** ajustar sliders altera apenas o `ShaderMaterial` e os metadados JSON; somente o PNG exportado passa por `ArtFilterShader.BakeCanvasToImageAsync`.
2. **Presets e Guardrails em JSON único:** nunca duplicar faixas de validação no C#; toda verificação usa `ArtDirectionCatalog.EvaluateCompliance` lendo `iapunk_style_presets.json`.
3. **Compatibilidade total com `IAPunkParallaxArena`:** mapas exportados devem gerar `parallax_manifest.json` com dimensões `2048x1080`, `version = 1` e camadas válidas carregáveis por `IAPunkParallaxArena.TryLoad`.
4. **Higiene de memória:** qualquer `Image` temporário criado durante recorte, detecção de ilhas ou renderização SVG/procedural deve ser descartado com `using`.

## Comandos de Validação
Execute sempre após a última edição (na raiz de `limbus-reconstruction-clash-v2`, com `$env:DOTNET_ROOT` configurado):

```powershell
# 1. Compilação C# limpa
dotnet build Game/Threadbound.csproj --no-restore

# 2. Testes puros de C# (inclui guardrails, detecção de ilhas e roundtrip HUD/Mapa)
dotnet run --project Tests/Threadbound.Tests.csproj --no-restore

# 3. Auditorias fotográficas completas dos dois estúdios no Godot (sem --headless)
& $godot --path Game -- --hud-kit-studio-audit=<dir_saida> --sam31-live
& $godot --path Game -- --map-parallax-studio-audit=<dir_saida>
```
