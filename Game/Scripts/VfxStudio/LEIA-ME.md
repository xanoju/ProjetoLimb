# Estúdio de VFX Procedural (`Game/Scripts/VfxStudio/`)

## Para que serve (explicação simples)
É a oficina interna onde você navega por efeitos em pixel art (cortes, explosões, faíscas, auras), ajusta paleta, tamanho, ângulo e velocidade em tempo real, configura **aura espiral** e os **17 estilos de vento direcional / Clash Burst**, salva receitas e exporta quadros prontos para as lutas.

## Como a programação funciona aqui
1. `GameApp.VfxStudio.cs` abre o estúdio sobre a tela atual (ocultando e pausando o duelo se estiver aberto) e restaura tudo no evento `Closed`.
2. `PixelFxBridge.cs` conecta o C# aos scripts GDScript do addon `res://addons/pixelfx/` (`registry.gd`, `categories.gd`, `px.gd`, `pixel_fx_2d.gd`, `pixel_fx_act_2d.gd`, `baker.gd`), carregando o catálogo de efeitos e paletas.
3. `VfxStudioView.cs` gerencia busca, preview ao vivo (`BAKED` ou `LIVE`), salvamento atômico de presets em `Resources/Vfx/Presets/` e exportação.
4. `VfxStudioView.BattleWind.cs` implementa a aba **Battle FX · Vento** com **17 presets procedurais** gravados em `Resources/Vfx/BattleWindPresets/` (`original`, `classic_wind`, `cinematic_wind`, `ink_wind`, `pressure_wind`, `industrial_wind`, `clash_burst` + **10 variantes de Clash Burst em 2 fases**: vento lateral seguido de efeito central — `clash_diamond`, `clash_ink_impact`, `clash_nova`, `clash_pillar`, `clash_plasma_beam`, `clash_shatter`, `clash_singularity`, `clash_thunder`, `clash_vortex`, `clash_x_slash`).
5. `VfxStudioView.Aura.cs` controla a prévia e edição da **aura espiral** (`AuraVitoriaClash` e cores dinâmicas).
6. `PixelFxBridge.ExportSpriteSheet(...)` assa o efeito quadro a quadro e grava spritesheet em `Resources/Vfx/Exports/<pacote>/` e PNGs individuais em `Resources/Vfx/Frames/<pacote>/000.png...`; `VfxStudioView.Audit.cs` executa `--vfx-studio-audit=<dir>`.

## Arquivos principais
- `VfxStudioView.cs`, `VfxStudioView.BattleWind.cs`, `VfxStudioView.Aura.cs` e `PixelFxBridge.cs`.
- `GameApp.VfxStudio.cs` e `VfxStudioView.Audit.cs`.

## Regras de ouro (não quebrar)
- **Zero PNG manual / difusão:** todo efeito aqui é procedural determinístico via `seed` ou shader.
- **Sempre exportar fatiado em `Frames/`:** `CharacterStudio.Vfx.cs` e `FrameVfxDrawing.cs` dependem dos PNGs individuais `000.png...` em `Resources/Vfx/Frames/<pacote>/`.
- **Higiene de GPU e auditoria:** usar `using` em todo `Image` temporário e executar `--vfx-studio-audit` / `--battle-wind-preview` **sem** `--headless`.
