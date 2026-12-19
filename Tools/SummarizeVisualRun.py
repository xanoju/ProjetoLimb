"""Summarize actual local measurements; never estimates missing benchmark values."""
from pathlib import Path
import json, hashlib, re
root=Path(__file__).resolve().parents[1]
report=json.loads((root/'PrivateReview/VisualLab/VisualLabResults.json').read_text(encoding='utf-8-sig'))
core=json.loads((root/'TestResults/CoreTests.json').read_text(encoding='utf-8-sig'))
manifest=json.loads((root/'TestResults/VisualLab/ManifestTests.json').read_text(encoding='utf-8-sig'))
rows=[]
for sample in report['performance']:
    rows.append(f"| {sample['mode']} | {sample['frames']} | {sample['effectiveFps']:.2f} | {sample['frameMsMean']:.2f} | {sample['frameMsP95']:.2f} | {sample['textureLoadMs']:.2f} | {sample['decodedTextureBytesEstimate']/1048576:.2f} | {sample['processWorkingSetBytes']/1048576:.2f} |")
text='''# Resultados de desempenho visual

24/10/2026. Medições reais do teste `TestVisual.cmd`, em Godot 4.6 .NET / OpenGL Compatibility, NVIDIA RTX 5070 Ti, captura 1280×800. O teste limita a 60 FPS. Resultado detalhado privado: `PrivateReview/VisualLab/VisualLabResults.json`.

| Modo | Frames amostrados | FPS efetivo | Frame médio ms | P95 ms | Carga texturas ms | Cache RGBA estimado MiB | Working set do processo MiB |
|---|---:|---:|---:|---:|---:|---:|---:|
'''+ '\n'.join(rows)+'''

O FPS efetivo é 1000 dividido pela média dos deltas de processo; os primeiros 15 frames de cada arena são descartados. Inclui agendamento, sincronização e renderização, não representa tempo isolado de GPU. A cena usa somente arte própria e registra seis rodadas/309 eventos. O cache é limpo antes de cada modo; os recursos importados e caches do sistema operacional podem permanecer quentes. Não é ensaio de cold boot nem comparação causal rigorosa de memória entre processos independentes.

Working set é uma fotografia do processo Godot via .NET. A memória RGBA é estimativa largura×altura×4 dos recursos conservados pelo depot, não medição integral de VRAM, mipmaps ou pico de alocação. O valor não inclui só animação: inclui também fundo e texturas. A carga de imagens é cronometrada no depot. A importação inicial dos 129 SVG foi concluída pelo editor; sua duração histórica não foi medida isoladamente e não é estimada. A carga de manifesto sem pacote é próxima de zero, mas não mede um pacote proprietário.

## Vídeo privado e medições do gravador

O Movie Maker nativo do Godot gravou `owned-demo.avi`: 180 frames, 30 FPS, seis segundos, 1280×800. O log `TestResults/VisualLab/Movie.log` registra tempos CPU/GPU/encoding do gravador. Esses tempos pertencem ao modo offline de captura, que pode executar acima da velocidade real; não devem ser comparados diretamente com o FPS interativo. Nenhum gravador/runtime novo foi instalado.

## Limites e resultados

- Carregamento limitado aos tipos da arena e aos estados necessários por unidade; texturas/frames compartilhados em cache. Não carrega todos os recursos da instalação Steam.
- Manifesto admite até 64 entradas, 512 frames e 96 MiB de arquivos; cada arquivo até 16 MiB. Imagens são verificadas depois da decodificação para até 4096×4096, e o cache conserva orçamento próprio de 96 MiB estimados. Isso não é garantia de pico de memória do decoder.
- PNG, spritesheet, fundo, UI, efeito e WAV foram exercitados com fixtures próprias. Manifesto/arquivo corrompido foi rejeitado e a remoção voltou ao fallback.
- Testes com e sem Game/TestAssets preservaram execução. Os testes antigos continuam passando; nada foi incorporado ao motor por causa de uma animação.
- A versão corrigida terminou sem erros ou avisos de vazamento no smoke visual. A execução inicial revelou figuras compactas criadas sem pai; elas passaram a pertencer ao cartão e são liberadas com a UI.
- Não se mediu desempenho de Spine, materiais Unity, FMOD ou assets oficiais, pois nenhum desses pipelines foi integrado. Os números desta página não os representam.

## Reproduzir

Executar `Test.cmd` e `TestVisual.cmd`, depois `python Tools/SummarizeVisualRun.py`. Os resultados visuais/capturas ficam em diretórios locais ignorados pelo Git. Não há upload ou publicação automática.
'''
(root/'Reports/PERFORMANCE_RESULTS.md').write_text(text,encoding='utf-8')
baseline=json.loads((root/'.preservation/visual-lab-20261024-202400/manifest.json').read_text(encoding='utf-8-sig'))
unchanged=[]
for f in baseline:
    if f['path'].startswith(('Core\\','Tests\\')):
        p=root/f['path'];unchanged.append(hashlib.sha256(p.read_bytes()).hexdigest()==f['sha256'])
required=['VISUAL_ASSET_INVENTORY.md','ASSET_COMPATIBILITY.md','ANIMATION_INTEGRATION.md','VISUAL_COMPARISON.md','PERFORMANCE_RESULTS.md','KNOWN_LIMITATIONS.md']
audit={'coreTestsPassed':core['passed'],'coreTestsFailed':core['failed'],'manifestTestsPassed':manifest['passed'],'manifestTestsFailed':manifest['failed'],'visualSmokePassed':report['passed'],'oldCoreAndTestsFilesUnchanged':bool(unchanged) and all(unchanged),'oldCoreAndTestsFilesChecked':len(unchanged),'officialAssetsIntegrated':False,'officialAuthorization':'NÃO CONFIRMADA','officialAssetIntegrationRequiredForThisPhase':False,'requiredReportsPresent':all((root/'Reports'/p).is_file() for p in required),'metricsSource':'PrivateReview/VisualLab/VisualLabResults.json','videoBytes':(root/'PrivateReview/VisualLab/owned-demo.avi').stat().st_size}
(root/'Reports/VisualLabDelivery.json').write_text(json.dumps(audit,ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps(audit,ensure_ascii=False))
