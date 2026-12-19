"""Private, actual-frame boards and telemetry comparison. No synthesized motion."""
from pathlib import Path
import json, hashlib, math
import av
from PIL import Image, ImageDraw, ImageFont

root=Path(__file__).resolve().parents[1]
out=root/"PrivateReview/ReferenceChoreography"
boards=out/"Comparison";boards.mkdir(exist_ok=True)
reference=Path(json.loads((out/"reference-timeline.json").read_text(encoding="utf-8"))["source"])
before=root/"PrivateReview/SimultaneousClash/simultaneous-clash-godot.mp4"
after=out/"simultaneous-clash-godot.avi"
sources={"REF":reference,"ANTES":before,"DEPOIS":after}
font=ImageFont.truetype("C:/Windows/Fonts/consola.ttf",17)
records=[]
def actual_frame(name, at):
    with av.open(str(sources[name])) as movie:
        s=movie.streams.video[0];movie.seek(int(at/float(s.time_base)),stream=s,backward=True)
        for f in movie.decode(s):
            t=float(f.pts*s.time_base)
            if t+1e-6>=at:
                return f.to_image(),t,round(t*float(s.average_rate))
    raise RuntimeError((name,at))
def tile(name,at,label):
    pic,t,number=actual_frame(name,at)
    file=f"{name.lower()}-f{number:06}.png";pic.save(boards/file)
    records.append({"source":name,"seconds":t,"frame":number,"file":file,"label":label})
    pic.thumbnail((480,300))
    tile=Image.new("RGB",(480,344),(10,15,23));tile.paste(pic,((480-pic.width)//2,(300-pic.height)//2))
    draw=ImageDraw.Draw(tile)
    draw.text((7,304),f"{name} {int(t)//60:02}:{t%60:06.3f} f{number}",font=font,fill="#f1d49b")
    draw.text((7,325),label,font=font,fill="#d1dbe2")
    return tile
def board(name,rows):
    canvas=Image.new("RGB",(1440,344*len(rows)),(10,15,23))
    for y,(label,times) in enumerate(rows):
        for x,(source,t) in enumerate(zip(sources,times)):
            canvas.paste(tile(source,t,label),(x*480,y*344))
    canvas.save(boards/(name+".jpg"),quality=94)
    return name+".jpg"

# Semantic alignment: phases have deliberately different durations, noted in report.
phase_rows=[
 ("ANTES DO CONTATO",(39.216667,14.633333,14.633333)),
 ("CONTATO / REVELACAO",(39.233333,14.666667,14.666667)),
 ("INICIO DA SEPARACAO",(39.25,15.2,14.866667)),
 ("RECUO / VENCEDOR PLANTADO",(39.3,15.5,15.133333)),
 ("DISTANCIA MANTIDA",(39.433333,15.933333,15.933333)),
 ("PREPARACAO DO COMBO",(40.8,32.666667,32.666667)),
 ("IMPACTO NO ALVO",(42.1,33.2,33.2))]
phase_name=board("phase-comparison",phase_rows)
# Three independent native-frame streams aligned at the visible contact.
# Frame steps: reference 60fps; Godot 30fps, NO time stretching/interpolation.
dense=[]
for i in range(-3,13):
    dense.append((f"CONTATO {i:+d} QUADROS",(39.233333+i/60,14.666667+i/30,14.666667+i/30)))
dense_names=[board(f"consecutive-contact-{j//8+1}",dense[j:j+8]) for j in range(0,len(dense),8)]

old=json.loads((root/"PrivateReview/SimultaneousClash/GUI/SINCRONO-evidence.json").read_text())
new=json.loads((out/"Video/SINCRONO-evidence.json").read_text())
def trace(d,kind,exchange,marker=None):
    return next(t for t in d["trace"] if t["Kind"]==kind and t["Exchange"]==exchange and (marker is None or t["Marker"]==marker))
def measurements(d):
    contact=trace(d,"Marker",3,"contact");end=trace(d,"ExchangeMotionCompleted",3)
    next_start=trace(d,"ExchangeMotionStarted",4);next_contact=trace(d,"Marker",4,"contact")
    return {"exchange3WinnerRootAtContact":contact["PlayerX"],"exchange3WinnerRootAtEnd":end["PlayerX"],
        "winnerDisplacementAfterContact":end["PlayerX"]-contact["PlayerX"],
        "loserDisplacementAfterContact":end["EnemyX"]-contact["EnemyX"],
        "endSeparation":end["EnemyX"]-end["PlayerX"],
        "nextPlayerApproach":next_contact["PlayerX"]-next_start["PlayerX"],
        "nextEnemyApproach":next_start["EnemyX"]-next_contact["EnemyX"],
        "maximumRenderedCameraZoom":max(f["CameraZoom"] for f in d["frames"])}
metrics={"before":measurements(old),"after":measurements(new)}
new_evidence=[json.loads(p.read_text()) for part in ["GUI","Video"] for p in (out/part).glob("*-evidence.json") if not p.name.startswith("failure")]
all_frames=[f for d in new_evidence for f in d["frames"]]
invariants={"renderedFrames":len(all_frames),"minimumRenderedGap":min(f["Enemy"]["Bounds"]["Left"]-f["Player"]["Bounds"]["Right"] for f in all_frames),
    "allRuntimeResultsPassed":all(json.loads((out/part/"results.json").read_text())["passed"] for part in ["GUI","Video"]),
    "largestCoinClockSpread":max((max(c["SpinTime"] for c in f["Coins"] if c["Spinning"])-min(c["SpinTime"] for c in f["Coins"] if c["Spinning"]) for f in all_frames if any(c["Spinning"] for c in f["Coins"])),default=0)}
def sha(p):
    with p.open("rb") as stream:return hashlib.file_digest(stream,"sha256").hexdigest()
report={"metrics":metrics,"invariants":invariants,"sourceHashes":{k:{"path":str(v),"sha256":sha(v)} for k,v in sources.items()},
    "beforeTelemetry":"PrivateReview/SimultaneousClash/GUI/SINCRONO-evidence.json",
    "afterTelemetry":"PrivateReview/ReferenceChoreography/Video/SINCRONO-evidence.json",
    "method":"Native decoded frames; semantic phase alignment plus consecutive native-frame neighborhoods; no interpolation or pixel-similarity claim.",
    "boards":[phase_name,*dense_names],"frames":records}
(boards/"comparison-manifest.json").write_text(json.dumps(report,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
a=metrics["before"];b=metrics["after"]
lines=["# Comparação visual — referência, antes e depois\n",
 "Comparação feita sobre capturas reais. Colunas: referência privada / Godot anterior / Godot corrigido. Mesma fixture SINCRONO, mesmos resultados. A referência tem outras habilidades, arte, regras e FPS; não se exige igualdade de pixels.\n",
 "## Quadros para revisão\n",
 f"- [Comparação por fase](Comparison/{phase_name}): pré-contato, contato, recuo, distância preservada, preparo e impacto ofensivo.",
 *[f"- [Quadros consecutivos — página {i+1}](Comparison/{n}): referência avança 1/60 s por linha, Godot 1/30 s. Os fluxos partem do contato, sem interpolação." for i,n in enumerate(dense_names)],
 "- [Manifest com timestamps, números de quadro e hashes](Comparison/comparison-manifest.json).",
 "\nO quadro de contato da referência é 2354 (39.233 s), e do Godot é 440 (14.667 s). A pausa de contato e o ritmo 0,4× do laboratório são escolhas próprias: os intervalos de parede não são igualados ao vídeo. A folha por fase alinha significados, não simula sincronização nativa.\n",
 "## Mudança mensurável e visível\n",
 "| Medida na terceira troca SINCRONO | Antes | Depois |",
 "|---|---:|---:|",
 f"| Raiz do vencedor: deslocamento após contato | {a['winnerDisplacementAfterContact']:.1f} | {b['winnerDisplacementAfterContact']:.1f} |",
 f"| Raiz do perdedor: recuo após contato | {a['loserDisplacementAfterContact']:.1f} | {b['loserDisplacementAfterContact']:.1f} |",
 f"| Separação final entre raízes | {a['endSeparation']:.1f} | {b['endSeparation']:.1f} |",
 f"| Aproximação do vencedor anterior na troca seguinte | {a['nextPlayerApproach']:.1f} | {b['nextPlayerApproach']:.1f} |",
 f"| Aproximação do outro na troca seguinte | {a['nextEnemyApproach']:.1f} | {b['nextEnemyApproach']:.1f} |",
 f"| Zoom máximo renderizado nessa fixture | {a['maximumRenderedCameraZoom']:.4f} | {b['maximumRenderedCameraZoom']:.4f} |",
 """
Unidades de raiz são unidades de apresentação Godot, não pixels nativos do Limbus. Telemetria anterior vem da GUI preservada; posterior, da captura de vídeo. As animações/raízes são determinísticas, mas os instantes amostrados e FPS de execução diferem. O zoom máximo observado é uma amostra, não uma constante de fórmula.

O vencedor deixa de deslizar junto com o alvo. O recuo abre uma distância maior, e a troca seguinte é conduzida pelo vencedor anterior. O quadro 14.867 inicia a liberação depois da retenção; em 15.133 o alvo está mais afastado, enquanto o vencedor mantém sua raiz. Em 32.667 há preparo retido, e 33.200 mostra impacto, alvo inclinado e câmera mais próxima. A comparação dos quadros é necessária: os testes isolados não demonstram essas diferenças visuais.

## Alterações de apresentação

- Clashes: fechamento concentrado antes do contato; retenção de 0,065 s lógicos (0,1625 s em 0,4×); recuo do perdedor com saída rápida e acomodação. Vencedor mantém raiz após contato. Empates recuperam as posições iniciais da troca. Vencedor anterior lidera 90% da aproximação seguinte, independentemente do resultado ainda oculto.
- Clips: preparo retido entre 22% e 37% da seção; movimento comprometido 37–50%; pose de contato 50–56%; recuperação posterior. Duração, marcadores, faces e ordem dos eventos não mudaram.
- Armas: âncoras medidas nas texturas próprias substituem pontos genéricos do tronco. Traços curtos convergem no mesmo contato. Isso é um contato visual, não física nativa de armas.
- Reações: alvo passivo tem recuo mais legível (38 unidades de pose, antes 18) e retenção breve; nunca recebe clip ofensivo após perder o Clash.
- Câmera: preparação foca mais o atacante, impacto dirige o centro ao alvo, recuperação abre o plano. Limite 1,24 e ajuste às caixas visuais conservadoras mantêm ambos visíveis.
- Finishers: IDs exclusivos de habilidade preservados; quick_cut mantém crescente com salto; heavy_blow usa martelo vertical; last_breath, estocada azul; iron_rain, varredura horizontal; crusher, queda de cutelo. iron_guard continua sem finisher ofensivo. São movimentos próprios, não extraídos da referência.
- Finisher só causa reação visual; nenhum Hit, RNG, moeda ou dano adicional foi criado.
- Ritmo normal 0,4×, opção rápida 1,25×, pausa, skip e reinício preservados.

## Validação técnica
""",
 f"- {invariants['renderedFrames']} amostras renderizadas em GUI/vídeo; menor distância entre caixas visuais {invariants['minimumRenderedGap']:.3f}; diferença máxima entre relógios de moedas simultâneas {invariants['largestCoinClockSpread']:.6f} s.",
 "- 32 contratos de Clash e 30 contratos do diretor aprovados. GUI: SINCRONO, RESPOSTA, HTH e SENTINELA, incluindo pausa no giro, velocidade, skip, restart e RNG normal. Vídeo: SINCRONO e SENTINELA.",
 "- Paridade: 18 cenários completos; hashes de todos os fontes Core e Data/Duel/duel.json inalterados; journal antes/depois idêntico byte a byte.",
 "- As verificações de runtime confirmam HUD/dano no marcador de impacto, ordem original de eventos, ausência de dano em Clash ordinário, moedas simultâneas e finisher uma vez apenas do vencedor.",
 "- Save normal guardado por hash antes/depois; sem modificação da instalação original do Limbus.",
 """
## Limites e preservação

A melhoria demonstra recuo/perseguição/ritmo de pose/câmera. A arte ainda é ilustrada e provisória: não há rig completo de membros, contato físico de armas certificado nem reprodução exata de todas as animações da referência. Movimento corporal pode oscilar ao redor da raiz, que é o ponto persistente. Em limites de arena, recuo é limitado para não tirar combatentes do quadro. Não se conclui que algoritmos nativos foram confirmados pelo vídeo.

Os relatórios, hashes, pesquisa, save e vídeos anteriores foram verificados separadamente. Há uma exceção: a primeira captura desta fase regravou 41 auxiliares da pasta antiga Video devido ao argumento PowerShell expandido em caracteres. O runner foi corrigido; novos auxiliares foram movidos para a pasta desta fase. Não existe backup dos 41 antigos e eles não foram forjados/reconstruídos como evidência histórica. Vídeo antigo e GUI antiga continuam disponíveis e sustentam a comparação.

Detalhes: [registro do incidente](../SimultaneousClash/Video/RECOVERY_NOTE.md), [verificação de preservação](preservation-verification.json), [timeline observacional](REFERENCE_VIDEO_TIMELINE.md).
"""]
(out/"VISUAL_COMPARISON.md").write_text("\n".join(lines),encoding="utf-8")
print(json.dumps({"boards":report["boards"],"metrics":metrics,"invariants":invariants},indent=2))
