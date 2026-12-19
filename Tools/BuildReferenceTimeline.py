"""Local observations from inspected frames; never upload/publish reference media."""
from pathlib import Path
import json

root=Path(__file__).resolve().parents[1]
out=root/"PrivateReview/ReferenceChoreography"
manifests=[json.loads(p.read_text()) for p in (out/"Reference").glob("*/manifest.json")]
frames=[f for m in manifests for f in m["frames"]]
source=manifests[0]
observations=[
 (9.0,"00:09–00:10","O intervalo já começa em uma ação defensiva: La Fuite/Evade à esquerda, Deep Thrust à direita.","O início completo está fora do recorte. Não classificar como dois ataques disputando um Clash."),
 (10.8,"00:10.800","Kromer inclina o corpo e avança para a esquerda; La Fuite permanece preparada. Sin-skewering Hail aparece no HUD.","A iniciativa corporal é assimétrica; ambos atacando é decisão do laboratório."),
 (11.05,"00:11.050–00:11.133","A pose de estocada se estende e o texto Evade aparece no quadro de 11.133.","Gatilho visual delimitado pelo passo de 83 ms deste subrecorte. Não é evento interno."),
 (11.133333,"00:11.133–00:11.550","Evasão e pose baixa do defensor; poder esquerdo continua 16. O valor da direita muda no final.","Diferenciar evasão de reação de dano e de derrota matemática em Clash."),
 (19.0,"00:19.000","O enquadramento volta a abrir ao término da sequência defensiva.","Abertura da câmera não prova restauração de coordenadas de mundo."),
 (38.6,"00:38.600–00:39.100 (contexto)","O mostrador laranja muda em etapas (11, 15, 20, 26 nos quadros amostrados); Cackle mostra 3. Corpos próximos enquanto a UI resolve símbolos.","A UI pode interpolar contagens; não inferir draws RNG ou faces exatas desses números."),
 (39.216667,"00:39.217 / f2353","Último quadro sem a grande faísca central nesta sequência contínua a 60 fps.","Pré-contato visual; não colisão física comprovada."),
 (39.233333,"00:39.233 / f2354","A grande faísca branca/dourada surge entre os participantes.","Primeiro quadro da faísca neste recorte. VFX ocultam parcialmente armas/corpos."),
 (39.25,"00:39.250–00:39.383","Kromer se afasta rapidamente para a direita; a esquerda não acompanha na mesma proporção. O plano abre.","Aumento da distância de tela claro; parte da amplitude também vem da câmera."),
 (39.433333,"00:39.433–00:39.767","A distância grande permanece enquanto textos/efeitos residuais desaparecem.","Sem retorno imediato ao contato; não generalizar como regra universal de posição."),
 (40.3,"00:40.300","Plano distante com You Are Nothing à direita e Le Baptême rouge à esquerda, antes do close.","Há mudança de rótulo/estado. Não atribuir todo 39–45 a uma única troca nativa."),
 (40.5,"00:40.500–00:41.000","Close forte à esquerda; braços abrem e sobem antes da emissão. Preparação legível sem translação longa.","Referência de antecipação e foco; o laboratório mantém ambos visíveis."),
 (41.1,"00:41.100–00:42.000","Mãos acima da cabeça e brilho preparado; a câmera começa a abrir antes do disparo.","Animação específica dessa habilidade, não movimento universal."),
 (42.1,"00:42.100–00:42.700","Emissões sucessivas para a direita, impactos e total de dano crescente; câmera revela alvo distante.","Ofensiva unilateral à distância: nem todo impacto exige contato de lâminas."),
 (45.0,"00:43–00:45","O combo mantém o alvo como receptor, alternando escala da câmera e efeitos de impacto.","Não deduzir quantidade de moedas por partículas ou números de dano."),
 (64.6,"01:04.600–01:04.683","STAGGER no alvo esquerdo; Kromer prepara Deep Thrust e inicia a estocada.","O alvo não participa de uma disputa ofensiva de Clash."),
 (64.7,"01:04.700 / f3882","HP visível do alvo passa de 116 para 102 entre f3881 e f3882, na estocada/reação.","Observação de HUD, não especificação da fórmula de dano."),
 (65.0,"01:05–01:06.500","O alvo recebe/reage; a atacante conclui e se reposiciona; plano abre.","Separar recuperação da atacante de contra-ataque do alvo."),
 (67.6,"01:07.600–01:07.700","Purify: Kromer aproxima; em 67.700 surge total 1 e ela ocupa a região do alvo.","Há sobreposição visual no vídeo; nosso projeto mantém a restrição de não sobrepor sprites."),
 (78.0,"01:08–01:19","Ações ofensivas sobre o alvo em Stagger, reações, totais crescentes e reenquadramentos.","Defensor passivo não comprova uma regra de defesa ativa."),
 (159.566667,"02:39.567–02:40.067 (contexto)","Je m'abjecte mostra 11, 17, 24; Cackle fica em 11. Ícones de moeda à esquerda acendem em etapas.","Revelação conjunta dos dois lados é personalização do usuário."),
 (160.233333,"02:40.233–02:40.633","O corpo esquerdo cresce no enquadramento e prepara um arco vermelho; Kromer mantém postura oposta.","Preparação/silhueta/zoom, sem comprovar colisão física."),
 (160.666667,"02:40.667 / f9640","Clarão branco sobre Kromer ao final do arco; quadro seguinte mostra faísca dourada.","Transição localizada a 60 fps, precisão de amostragem 16,7 ms; VFX ocultam a junção."),
 (160.783333,"02:40.683–02:41.150","Separação rápida e assimétrica; Kromer deslocada fica afastada enquanto o efeito se dissipa.","Referência para recuo; não recupera coordenadas ou curvas nativas."),
 (162.5,"02:42.500–02:43","Novo close/preparo do atacante após o afastamento.","Mudança de linguagem visual antes da ofensiva; laboratório usa zoom contido."),
 (164.1,"02:44.100–02:45.100","Ataques vermelhos atingem alvo à direita, que reage e aparece em Stagger; poder/ícones continuam evoluindo.","Não igualar cada flash a um evento Hit do Core."),
 (168.0,"02:48–02:48.500","Recuperação e mudança para La Demande, com novo preparo.","Troca de habilidade não equivale a finisher extra obrigatório universal."),
 (172.0,"02:49–02:52","Novas emissões/impactos e deslocamentos de câmera acompanham a ofensiva.","O laboratório usa golpes próprios, não extrai recursos deste vídeo."),
 (174.0,"02:54.000","Novo enquadramento de oposição e rótulos de habilidade.","Recomposição entre ações; persistência entre trocas continua sendo design do projeto.")
]
rows=[]
for i,(at,interval,description,limit) in enumerate(observations,1):
    f=min(frames,key=lambda f:abs(f["seconds"]-at))
    assert abs(f["seconds"]-at)<.035,(at,f)
    p=Path(f["path"]).relative_to("PrivateReview/ReferenceChoreography").as_posix()
    rows.append(dict(id=f"REF-{i:02}",interval=interval,seconds=f["seconds"],frame=f["cfrFrame"],path=p,observation=description,limitation=limit))
(out/"reference-timeline.json").write_text(json.dumps({"source":source["source"],"sha256":source["sha256"],"reviewDate":"2026-10-27 America/Sao_Paulo","observations":rows},ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
lines=[f"""# Análise direta do vídeo — 27/10/2026

Uso privado. Nenhum vídeo/frame de referência foi publicado, enviado a serviço de geração de imagens ou incorporado ao jogo.

O nome solicitado limbus-sinclair-vs-kromer.mp4 não existia. Foi usado o único MP4 da pasta indicada, identificado ao usuário antes da análise:

{source['source']}

SHA-256: {source['sha256']}. 1920×1080, 60 fps, duração 283,098 s. Nome/aparência não certificam versão, patch, identidade, modificação ou regras nativas. As habilidades e efeitos particulares deste registro não representam automaticamente todas as identidades do jogo instalado.

Leitura por PyAV/FFmpeg local: 94 quadros de visão geral, 57 de contatos, 44 de ataques e 49 consecutivos em três janelas críticas (244 extrações, com sobreposição entre conjuntos). Manifests guardam PTS, time_base, índice de quadro a partir de zero e hash. Sem interpolação/geração de quadros. Amostras espaçadas delimitam observações; somente as janelas a 60 fps localizam transições em 16,7 ms. Áudio não foi usado para inferir regras.

## Timeline e quadros

| ID | Timestamp / intervalo | Quadro consultado | Observação direta | Limite |
|---|---|---|---|---|
"""]
for r in rows:
    lines.append(f"| {r['id']} | {r['interval']} | [f{r['frame']} / {r['seconds']:.3f}s]({r['path']}) | {r['observation']} | {r['limitation']} |")
lines.append("""
## Respostas às dez perguntas

1. **Início:** postura preparatória e mudança de silhueta antes de emissão/estocada. 40.500–41.100 é um preparo longo; 64.650–64.700, curto. 09.000 já começa no meio da defesa.
2. **Moedas:** símbolos e poderes resolvem em etapas, sobretudo 38.600–39.100 e 159.567–160.067, antes do flash. Não comprova lançamento/revelação simultânea universal nem instante do sorteio interno.
3. **Sincronização:** preparação → ação → efeito/reação, com papéis diferentes. Evade e Stagger não são dois atacantes simultâneos. A sincronização bilateral do nosso Clash é decisão do usuário.
4. **Contato:** flashes entre/sobre participantes em 39.233 e 160.667; VFX ocultam geometria. Muitos ataques posteriores são à distância. Física de colisão nativa não foi recuperada.
5. **Avanço/recuo:** avanço comprometido e recuo rápido de um lado; separação não parece deslocamento uniforme do par. A câmera também desloca/escala o quadro.
6. **Posições:** afastamento permanece após flashes, com reenquadramentos entre ações. Coordenadas de mundo indeterminadas; não prova restauração ao spawn ou persistência universal. O projeto preserva explicitamente a posição final de cada troca.
7. **Fim do Clash:** oposição/afastamento dão lugar a preparos e planos de habilidade diferentes. Sem evento interno ClashWon recuperado; identificação visual limitada. No projeto, ClashWon já calculado pelo Core inicia a ofensiva.
8. **Combo:** participante ativo prepara/encadeia golpes e emissões com câmera/efeitos próprios (40.5–45; 162.5–172). A habilidade particular não é uma animação universal.
9. **Alvo:** flashes, mudança de postura, recuo e/ou Stagger, sem ofensiva nos trechos unilaterais. 64–79 mostra Stagger, mas não comprova sua derrota prévia em Clash.
10. **Câmera:** close na antecipação, abertura para separação/alcance, acompanhamento do alvo/impacto, recomposição entre ações. No laboratório, zoom limitado para corpos e moedas legíveis.

## Observado versus personalizado

| Regra | Relação com o vídeo | Aplicação |
|---|---|---|
| Todas as moedas restantes giram/revelam juntas | Personalização; vídeo mostra UI progressiva | Mesmo relógio e marcador, faces do Core |
| Ambos lutam durante giro | Personalização; Evade/Stagger são assimétricos | Microações bilaterais mantidas |
| Perdedor matemático recua | Inspiração na separação; autoridade matemática é do Core local | Só raiz do perdedor desloca após contato |
| Outro aproxima na próxima troca | Design explícito, não universalmente comprovado | Vencedor anterior faz 90% do fechamento; o outro 10% |
| Posições persistem | Design; raízes de mundo não visíveis no vídeo | Continuidade exata entre blocos |
| Só vencedor executa combo | Compatível com ofensivas observadas, sem recuperar evento nativo | Rolagens novas de ataque e sequência existentes preservadas |
| Perdedor só recebe | Compatível com trechos unilaterais | Reação passiva, sem clip ofensivo |
| Finisher exclusivo da habilidade | Design local, não finisher extra universal comprovado | Clip e movimento próprios, sem evento/dano extra |
| Velocidade normal 0,4× | Preferência anterior do usuário | Mantida; muda distribuição interna de poses |

## Diagnóstico do Godot anterior

As duas raízes deslizavam conjuntamente após o choque, mantendo distância final de 420 unidades. Preparação e golpe tinham transições longas sem retenção clara no contato. O alvo recebia um pequeno recuo senoidal (18 unidades); câmera variava pouco; traços de armas partiam de pontos genéricos do tronco. Continuidade entre trocas, relógio conjunto das moedas e combo exclusivo do vencedor já existiam e foram preservados.

As correções trabalham contraste de duração, recuo assimétrico, perseguição seguinte, reação passiva legível, âncoras nas armas próprias e foco no combo. Não reproduzem sprites, partículas, música ou animações proprietárias. Fórmulas, RNG, dados de combate e ordem de eventos permanecem no Core.

## Folhas de leitura privada
""")
for m in manifests:
    for p in m["sheets"]:
        rel=Path(p).relative_to("PrivateReview/ReferenceChoreography").as_posix()
        lines.append(f"- [{rel}]({rel})")
lines.append("\nComparação renderizada e medições: [VISUAL_COMPARISON.md](VISUAL_COMPARISON.md).\n")
(out/"REFERENCE_VIDEO_TIMELINE.md").write_text("\n".join(lines),encoding="utf-8")
print(f"Wrote {len(rows)} annotated observations with exact local frames")
