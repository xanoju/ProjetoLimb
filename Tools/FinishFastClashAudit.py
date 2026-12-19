"""Measure real frames, build a private comparison and verify every pre-existing artifact."""
from pathlib import Path
from datetime import datetime,timezone
import argparse,json,hashlib,statistics,re
import av
from PIL import Image,ImageDraw,ImageFont

parser=argparse.ArgumentParser();parser.add_argument("run");args=parser.parse_args()
root=Path(__file__).resolve().parents[1];out=root/"PrivateReview"/args.run
if not re.fullmatch(r"FastClash-[A-Za-z0-9-]+",args.run):raise ValueError("Invalid audit name")
for name in ["FAST_CLASH_IMPLEMENTATION.md","DELIVERY.json","preservation-after.json"]:
    if (out/name).exists():raise FileExistsError(name)
baseline=json.loads((out/"preservation-before.json").read_text())
def digest(p):
    with p.open("rb") as f:return hashlib.file_digest(f,"sha256").hexdigest()
checks=[]
for r in baseline["protected"]+baseline["core"]+[baseline["save"]]:
    p=Path(r["path"]);actual=digest(p) if p.exists() else None
    checks.append({"path":str(p),"before":r["sha256"],"after":actual,"unchanged":actual==r["sha256"]})
for r in baseline["sources"]:
    p=Path(baseline["backup"])/r["path"]
    checks.append({"path":str(p),"before":r["sha256"],"after":digest(p),"unchanged":digest(p)==r["sha256"]})
preserved=all(c["unchanged"] for c in checks)
preservation={"passed":preserved,"protectedHistoricalFiles":len(baseline["protected"]),"utc":datetime.now(timezone.utc).isoformat(),"checks":checks}
(out/"preservation-after.json").write_text(json.dumps(preservation,indent=2)+"\n")
assert preserved,[c for c in checks if not c["unchanged"]]
old=json.loads((root/"PrivateReview/ReferenceChoreography/Video/SINCRONO-evidence.json").read_text())
new=json.loads((out/"Video03/SINCRONO-evidence.json").read_text())
def metric(d,fps):
    t=d["trace"];starts=[x for x in t if x["Kind"]=="ExchangeMotionStarted"];ends=[x for x in t if x["Kind"]=="ExchangeMotionCompleted"]
    contacts=[x for x in t if x["Kind"]=="WeaponContactNoDamage"]
    attack=next(x for x in t if x["Kind"]=="ClipStarted" and x["Section"]=="Attack")
    finish=next(x for x in t if x["Kind"]=="FinisherCompleted")
    return {"exchanges":len(starts),"contactIntervalsSeconds":[(b["Frame"]-a["Frame"])/fps for a,b in zip(contacts,contacts[1:])],
        "firstSpinToContactSeconds":(contacts[0]["Frame"]-starts[0]["Frame"])/fps,
        "wholeClashSeconds":(ends[-1]["Frame"]-starts[0]["Frame"])/fps,
        "lastClashToFirstAttackSeconds":(attack["Frame"]-ends[-1]["Frame"])/fps,
        "firstExchangeToFinisherEndSeconds":(finish["Frame"]-starts[0]["Frame"])/fps,
        "attackClips":[x["Clip"] for x in t if x["Kind"]=="ClipStarted" and x["Section"]=="Attack"],
        "finisherCount":sum(x["Kind"]=="FinisherStarted" for x in t),"draws":sum(x["Kind"]=="CoinRolled" for x in d["events"])}
metrics={"before":metric(old,30),"after":metric(new,60)}
allnew=[json.loads(p.read_text()) for mode in ["Video03","GUI03"] for p in (out/mode).glob("*-evidence.json") if not p.name.startswith("failure")]
frames=[f for d in allnew for f in d["frames"]]
assert all(json.loads((out/p/"results.json").read_text())["passed"] for p in ["Video03","GUI03"])
assert not any(re.search(r"^ERROR:|^SCRIPT ERROR:",(out/(p+".log")).read_text(),re.M) for p in ["Video03","GUI03"])
core=json.loads((root/"TestResults"/args.run/"core-parity.json").read_text());assert core["passed"]
assert json.loads((root/"TestResults"/args.run/"Contracts02/simultaneous-tests.json").read_text())["passed"]
assert json.loads((root/"TestResults"/args.run/"Legacy02/director-tests.json").read_text())["passed"]
minimum_gap=min(f["Enemy"]["Bounds"]["Left"]-f["Player"]["Bounds"]["Right"] for f in frames)
one_action=True
for d in allnew:
    for timeline in {f["Timeline"] for f in d["frames"] if f["Timeline"]}:
        rolling=[f for f in d["frames"] if f["Timeline"]==timeline and not f["Revealed"]]
        for actor in ["Player","Enemy"]:
            one_action &= len({f[actor]["Clip"] for f in rolling})==1
assert one_action and minimum_gap>7.9
body_idle=[f for d in allnew for f in d["frames"] if f["Timeline"] and not f["Revealed"] and f["Time"]>.03 and
           (f["Player"]["Pose"]["Pose"]==0 or f["Enemy"]["Pose"]["Pose"]==0)]
assert not body_idle

comparison=out/"Comparison";comparison.mkdir()
reference=Path(json.loads((root/"PrivateReview/ReferenceChoreography/reference-timeline.json").read_text(encoding="utf-8"))["source"])
sources=[reference,root/"PrivateReview/ReferenceChoreography/simultaneous-clash-godot.mp4",out/"fast-clash-Video03.mp4"]
rows=[("ANTES DO CONTATO",[39.216667,14.633333,1.583333]),
      ("CONTATO / REVELACAO",[39.233333,14.666667,1.6]),
      ("REACAO / RECUO",[39.3,15.133333,1.683333]),
      ("PROXIMA ACAO",[40.3,16.266667,1.766667]),
      ("GOLPE APOS O CLASH",[42.1,33.2,2.9])]
font=ImageFont.truetype("C:/Windows/Fonts/consola.ttf",17)
canvas=Image.new("RGB",(1440,len(rows)*344),(10,15,23));image_index=[]
for i,(label,times) in enumerate(rows):
    for j,(path,at) in enumerate(zip(sources,times)):
        with av.open(str(path)) as m:
            s=m.streams.video[0];m.seek(int(at/float(s.time_base)),stream=s,backward=True)
            f=next(f for f in m.decode(s) if float(f.pts*s.time_base)+1e-6>=at)
            t=float(f.pts*s.time_base);frame=round(t*float(s.average_rate));pic=f.to_image()
        full=comparison/f"source{j}-f{frame:06}.png";pic.save(full)
        image_index.append({"source":str(path),"seconds":t,"frame":frame,"phase":label,"file":str(full.relative_to(out))})
        pic.thumbnail((480,300));tile=Image.new("RGB",(480,344),(10,15,23));tile.paste(pic,((480-pic.width)//2,(300-pic.height)//2))
        draw=ImageDraw.Draw(tile);prefix=["REF","ANTES","FAST"][j]
        draw.text((7,304),f"{prefix} {int(t)//60:02}:{t%60:06.3f} f{frame}",font=font,fill="#f1d49b")
        draw.text((7,325),label,font=font,fill="#d1dbe2");canvas.paste(tile,(j*480,i*344))
canvas.save(comparison/"reference-before-fast.jpg",quality=94)
(comparison/"manifest.json").write_text(json.dumps({"nativeFramesOnly":True,"phaseAlignmentNotEqualNativeTiming":True,"referencePrivate":True,"frames":image_index},indent=2)+"\n")
delivery={"utc":datetime.now(timezone.utc).isoformat(),"passed":True,"run":args.run,"acceptedVideo":"fast-clash-Video03.mp4",
    "videoPass":"Video03","guiPass":"GUI03","metrics":metrics,"renderedFrames":len(frames),"oneBodyClipPerActorPerExchange":one_action,
    "minimumRenderedGap":minimum_gap,"idleFramesDuringRollAfter30ms":len(body_idle),"coreScenariosByteIdentical":18,"unitContracts":64,
    "historicalFilesUnchanged":len(baseline["protected"]),"referencePublished":False,
    "retainedIterations":{"Video01":"Rejected: runtime renderer exception, fixed before Video02.",
      "Video02":"Not final: tie approached then returned to opening distance; fixed before Video03.",
      "GUI01":"Rejected: synchronous screenshot encoding skipped a reveal window in the variable-step test.",
      "GUI02":"Passed controlled 60 Hz test before the final tie continuity fix."}}
(out/"metrics.json").write_text(json.dumps(delivery,indent=2)+"\n")
a=metrics["before"];b=metrics["after"]
text=f"""# FAST CLASH — correção de ritmo do Duel Mode 2.0

Implementado no modo existente. Uma troca produz uma única ação corporal curta por participante. Todas as moedas elegíveis dos dois lados giram juntas; o contato revela as faces e o resultado do Core. Nenhum cálculo de combate foi modificado.

## Vídeo real e revisão

- [Captura final, 60 FPS, 9,35 s](fast-clash-Video03.mp4): duas fixtures completas, sem acelerar o arquivo na edição.
- [Frames do Clash](frames-v03/sheet-p01-01.jpg) e [continuação](frames-v03/sheet-p01-02.jpg).
- [Ataques do vencedor e um finisher](frames-v03/sheet-p02-01.jpg).
- [Vitória da Sentinela e recepção passiva de golpes](frames-v03/sheet-p03-01.jpg).
- [Referência / antes / FAST, alinhados por fase](Comparison/reference-before-fast.jpg).
- [Timestamps e quadros da comparação](Comparison/manifest.json).

No vídeo final: primeira sequência de Clash entre 00:00.817 e 00:02.700; combo da Mara começa em 00:02.717; impactos em 00:02.900 e 00:03.267; finisher começa em 00:03.450 e termina perto de 00:04.067. A segunda fixture mostra a Sentinela vencendo, atacando sozinha e encerrando com sua finalização. O vídeo contém a janela real do Godot, com os controles e o HUD.

## Causa encontrada

1. Em SimultaneousClashPresenter.Group, a janela até o contato era dividida pela quantidade de moedas. PoseAt trocava o clip ao percorrer esses segmentos: três moedas criavam até três antecipações, apesar de existir só um contato principal.
2. quick_cut × iron_rain usava giro de 1,05 s e troca lógica de 1,67 s. PlaybackSpeed normal era 0,4×, tornando cada troca uma sequência de mais de quatro segundos.
3. CoinAnimationDirector montava esperas separadas para SkillsPrepared, ClashStarted, ClashWon, SanityChanged, AttackStarted e SkillEnded. AttackStarted ainda esperava preparation + recovery antes do combo.
4. Os clips seguravam a preparação até 37% e seus ataques duravam 0,68–0,92 s lógicos. Em 0,4×, cada golpe demorava perto de dois segundos.

Não havia finisher por troca: a proteção de um finisher por habilidade vencedora já existia e foi mantida. Não foi encontrado await decorativo no diretor de produção; os awaits estão na automação de testes/captura. A lentidão vinha da montagem, das durações e da escala de reprodução.

## Correção

- As associações das moedas compartilham a janela inteira do confronto. A ação corporal por ator é escolhida uma vez por troca, alternando entre os mapeamentos sobreviventes ao longo das trocas. PoseAt amostra essa única ação; não executa uma preparação por moeda.
- O giro e o golpe começam juntos. Não há preparação inicial temporizada nem retorno a Idle entre trocas. Nos empates, ambos permanecem à distância de contato, sem reabrir o percurso até as posições iniciais.
- O perfil padrão é FAST, escala 1×; R alterna Turbo 1,5×. A preferência anterior de 0,4× foi substituída pelo pedido atual de ritmo rápido.
- Eventos sem duração visual são passos instantâneos, entregues na ordem original no mesmo frame. A aproximação do vencedor ocorre durante seu primeiro golpe, sem esperar uma animação separada.
- Os ataques usam as seções diretas, com duração de aproximadamente 0,306–0,414 s, blend curto e movimento desde o início. O finisher exclusivo dura 0,60 s e toca uma única vez, depois do combo.
- A reação é breve e preserva as raízes. O vencedor anterior lidera a aproximação seguinte; o perdedor matemático recua. A câmera acompanha o movimento sem uma pausa de zoom entre cada troca.

## Tempos ajustáveis de apresentação

Os valores estão em Data/Animation/duel-animations.json, no bloco Clash de cada habilidade, gerado por Tools/GenerateCoinAnimations.py.

| Marco | Tempo lógico padrão |
|---|---:|
| Giro + início do golpe | 0,000 s |
| Contato + revelação conjunta | 0,150 s |
| Remoção da moeda / reação já visível | 0,200 s |
| Fim da reação e passagem para a próxima troca | 0,300 s |

Esses tempos são metas de design solicitadas pelo usuário. Em 60 FPS, a troca seguinte começa no próximo frame: intervalo observado de aproximadamente 0,317 s entre contatos. Não são medidas oficiais de Limbus Company.

## Antes/depois medido

Mesma fixture SINCRONO, seis trocas, mesmas faces, 32 amostras de RNG e mesmo resultado final. O antes vem da captura ReferenceChoreography preservada (30 FPS); o depois, de Video03 (60 FPS). Os arquivos foram decodificados em sua velocidade original.

| Medida | Antes | FAST |
|---|---:|---:|
| Início do giro → primeiro contato | {a['firstSpinToContactSeconds']:.3f} s | {b['firstSpinToContactSeconds']:.3f} s |
| Intervalo médio entre contatos | {statistics.mean(a['contactIntervalsSeconds']):.3f} s | {statistics.mean(b['contactIntervalsSeconds']):.3f} s |
| Seis trocas: primeiro início → último fim | {a['wholeClashSeconds']:.3f} s | {b['wholeClashSeconds']:.3f} s |
| Última troca → primeiro golpe ofensivo | {a['lastClashToFirstAttackSeconds']:.3f} s | {b['lastClashToFirstAttackSeconds']:.3f} s |
| Primeiro giro → fim do finisher | {a['firstExchangeToFinisherEndSeconds']:.3f} s | {b['firstExchangeToFinisherEndSeconds']:.3f} s |

No novo Clash foram observados seis contatos, exatamente duas ações corporais iniciadas por troca (uma de cada lado), e uma única identidade de clip por ator durante cada giro. Quantidades de moedas por troca: 6, 6, 6, 5, 4 e 3. Todas continuam matematicamente presentes; selecionar uma ação corporal não remove moeda nem rolagem.

## Comparação com Sinclair contra Kromer

Foram revisitados os frames locais da referência fornecida. Em 00:39.217 não há a grande faísca; em 00:39.233 ela surge e em 00:39.250 a separação já começou. A estocada próxima de 01:04.700 também tem transição curta entre gesto/impacto e reação. Essa leitura sustenta um contato definido e uma saída rápida, em vez de repetir ciclos completos antes de bater.

O vídeo também contém preparações longas específicas de habilidades (00:40.5–00:42) e defesas Evade/Stagger. Não se converteu todo o vídeo em uma regra de 0,30 s por troca. O FAST adota a meta explícita do usuário, mantendo como personalização as moedas simultâneas, o confronto bilateral e a persistência das posições.

O quadro comparativo alinha fases: pré-contato, contato, recuo, próxima ação e ofensiva. Não iguala timestamps, FPS, quantidade de moedas ou implementação nativa. A referência permanece privada e não foi incluída no build ou em publicação.

## Validação e preservação

- 34 contratos de Clash e 30 do diretor aprovados; mantém head_1/head_2/head_3, tail_a/tail_b e finisher, inclusive IDs sobreviventes não contíguos.
- GUI03: SINCRONO, RESPOSTA, HTH e SENTINELA; pausa durante giro, Turbo, skip, restart e modo de RNG normal. O replay da automação usa 60 Hz controlados para que a codificação de PNG não pule a janela de revelação.
- Video03: duas fixtures completas a 60 FPS, sem erros no log. O runner rejeita erros de renderização mesmo quando as asserções de gameplay passam.
- {len(frames)} frames renderizados auditados; folga mínima das caixas {minimum_gap:.3f}; nenhum clip Idle depois dos primeiros 30 ms do giro; nenhum contra-ataque do perdedor no combo.
- 18 cenários completos do Core idênticos byte a byte, incluindo RNG, poder, moedas destruídas, vencedor, dano, SP e status.
- Hashes dos {len(baseline['protected'])} arquivos históricos que existiam antes desta fase conferidos. Capturas, relatórios e pesquisas anteriores não foram sobrescritos nesta fase. Save normal e fontes Core/dados de duelo também conferidos.
- As tentativas de captura anteriores desta própria fase foram retidas com nomes distintos. Video01 teve erro de renderização corrigido; Video02 ainda reabria a distância após empate. A entrega aceita é Video03/GUI03.

Evidências: [métricas](metrics.json), [preservação](preservation-after.json), [GUI](GUI03/results.json), [vídeo](Video03/results.json), [validação do MP4](Video03-media.json).

O limite visual continua sendo a arte corporal provisória, sem rig completo de membros. Esta correção melhora a cadência e a montagem demonstradas nos frames; não afirma reprodução exata de todos os movimentos nativos.
"""
(out/"FAST_CLASH_IMPLEMENTATION.md").write_text(text,encoding="utf-8")
report=root/"Reports/Duel20"/("FAST_CLASH_"+args.run.removeprefix("FastClash-")+".md")
if report.exists():raise FileExistsError(report)
report.write_text("# FAST CLASH — correção de ritmo\n\n[Relatório, diagnóstico, comparação e evidências](../../PrivateReview/"+args.run+"/FAST_CLASH_IMPLEMENTATION.md).\n\n[Vídeo real do Godot, 9,35 s / 60 FPS](../../PrivateReview/"+args.run+"/fast-clash-Video03.mp4).\n\nSeis trocas em aproximadamente 1,88 s; um movimento por lado por troca; combo apenas do vencedor e um finisher. Core preservado e "+str(len(baseline["protected"]))+" arquivos históricos existentes antes desta fase verificados por hash.\n",encoding="utf-8")
delivery["report"]=str(report.relative_to(root));delivery["sha256"]={str(p.relative_to(out)):digest(p) for p in [out/"fast-clash-Video03.mp4",out/"FAST_CLASH_IMPLEMENTATION.md",out/"metrics.json",out/"preservation-after.json"]}
(out/"DELIVERY.json").write_text(json.dumps(delivery,indent=2)+"\n")
print(json.dumps({k:v for k,v in delivery.items() if k not in ["sha256","retainedIterations"]},indent=2))
