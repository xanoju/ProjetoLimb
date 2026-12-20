# Famílias 1–9: impacto, estouro, corte, velocidade, explosão, partículas, elétrico, aura, feixe.
from shaderlib_core import shader, F, U, COUNT

# ---------------------------------------------------------------- 1. Anéis de choque
def rings():
    out = []
    V = [
        ("anel_choque_simples", "Anel de choque simples", "Um anel limpo que se expande e some.", dict(n=1, ysc=1.0, dist="length(q)", jag=0.0, segs=0, flash=False), ('#fff2d0', '#ffb050')),
        ("anel_choque_duplo", "Anel de choque duplo", "Dois anéis em sequência, o segundo atrasado.", dict(n=2, ysc=1.0, dist="length(q)", jag=0.0, segs=0, flash=False), ('#e8f6ff', '#5fb4ff')),
        ("anel_choque_triplo_flash", "Anel triplo com clarão", "Três anéis e um clarão no centro no início.", dict(n=3, ysc=1.0, dist="length(q)", jag=0.0, segs=0, flash=True), ('#ffffff', '#ff7a3c')),
        ("anel_choque_tracejado", "Anel tracejado", "Anel partido em segmentos que giram ao expandir.", dict(n=1, ysc=1.0, dist="length(q)", jag=0.0, segs=14, flash=False), ('#c8fff4', '#22c7a0')),
        ("anel_choque_chao", "Onda de choque no chão", "Anel achatado, como impacto no solo.", dict(n=2, ysc=0.32, dist="length(q)", jag=0.0, segs=0, flash=True), ('#ffe6b8', '#c27a3a')),
        ("anel_choque_irregular", "Anel irregular", "Anel com borda serrilhada por ruído.", dict(n=1, ysc=1.0, dist="length(q)", jag=1.0, segs=0, flash=True), ('#ffd8ff', '#b04cff')),
        ("anel_choque_hexagonal", "Anel hexagonal", "Onda em forma de hexágono, estilo tecnológico.", dict(n=2, ysc=1.0, dist="hexd(q)", jag=0.0, segs=0, flash=False), ('#d0faff', '#3aa8ff')),
        ("anel_choque_quadrado", "Anel quadrado", "Onda quadrada girada 45 graus, estilo cartoon.", dict(n=2, ysc=1.0, dist="(abs(q.x) + abs(q.y)) * 0.75", jag=0.0, segs=0, flash=True), ('#fffbd0', '#ffcf30')),
    ]
    for slug, name, desc, v, cols in V:
        body = f"""
vec2 q = uv; q.y /= {F(v['ysc'])};
float d = {v['dist']};
float ang = atan(q.y, q.x);
d += {F(v['jag'])} * (vnoise(vec2(ang * 5.0 + 3.0, p * 2.0)) - 0.5) * 0.18;
for (int i = 0; i < {v['n']}; i++) {{
    float lag = float(i) * 0.16;
    float pe = clamp((p - lag) / (1.0 - lag), 0.0, 1.0);
    float r = max_radius * (1.0 - pow(1.0 - pe, 3.0));
    float w = thickness * (1.0 - pe * 0.7);
    float live = step(0.0001, pe) * (1.0 - pe);
    core += band(d, r, w) * live;
    halo += exp(-abs(d - r) / max(w * 3.0, 0.001)) * live * 0.5;
}}
"""
        if v['segs']:
            body += f"core *= step(0.45, fract(ang / TAU * {F(v['segs'])} + p * 1.5));\n"
        if v['flash']:
            body += "float fl = (1.0 - smoothstep(0.0, 0.3, p)); core += (1.0 - smoothstep(0.0, 0.35 * (1.0 - p) + 0.01, d)) * fl; halo += exp(-d * 5.0) * fl;\n"
        body += "tone = 1.0 - d / max(max_radius, 0.01);\n"
        out.append(shader(slug, name, "Impacto", desc, body, duration=0.6, colors=cols,
                          extra=[U("thickness", 0.005, 0.25, 0.07, "Espessura"), U("max_radius", 0.2, 1.0, 0.9, "Raio máximo")]))
    return out

# ---------------------------------------------------------------- 2. Estouros radiais
def bursts():
    out = []
    V = [
        ("estouro_estrelado", "Estouro estrelado", "Raios pontudos saindo do centro.", dict(spin=0.0, curve=0.0, comic=False), ('#ffffff', '#ffd24a'), 16, 8.0),
        ("estouro_espiral", "Estouro em espiral", "Raios curvos girando ao abrir.", dict(spin=1.2, curve=2.5, comic=False), ('#fff0ff', '#ff4fd8'), 12, 10.0),
        ("estouro_cruz", "Estouro em cruz", "Quatro raios longos em cruz, brilho de impacto.", dict(spin=0.0, curve=0.0, comic=False), ('#ffffff', '#9ad8ff'), 4, 40.0),
        ("estouro_quadrinhos", "Estouro de quadrinhos", "Estrela serrilhada como balão de 'POW'.", dict(spin=0.2, curve=0.0, comic=True), ('#fff6a0', '#ff4a2a'), 14, 2.0),
        ("estouro_denso", "Estouro denso", "Dezenas de raios finos e rápidos.", dict(spin=0.0, curve=0.0, comic=False), ('#ffffff', '#ff8a3a'), 40, 30.0),
        ("estouro_girando", "Estouro girando", "Raios que giram forte enquanto somem.", dict(spin=3.0, curve=0.0, comic=False), ('#e0ffe8', '#3ae078'), 10, 12.0),
        ("estouro_flor", "Estouro em flor", "Pétalas arredondadas que se abrem.", dict(spin=0.4, curve=0.0, comic=False), ('#ffe6f2', '#ff6fa8'), 8, 1.2),
        ("estouro_anime", "Estouro de anime", "Raios irregulares longos, quadro de impacto de anime.", dict(spin=0.0, curve=0.6, comic=False), ('#ffffff', '#6a7cff'), 28, 18.0),
    ]
    for slug, name, desc, v, cols, count, sharp in V:
        shape = "float prof = pow(abs(cos(a * count * 0.5)), sharpness);"
        if v['comic']:
            shape = "float prof = 0.55 + 0.45 * abs(fract(a / TAU * count) * 2.0 - 1.0);"
        body = f"""
float d = length(uv);
float a = atan(uv.y, uv.x) + {F(v['spin'])} * p + {F(v['curve'])} * d;
float grow = 1.0 - pow(1.0 - p, 4.0);
float fade = 1.0 - smoothstep(0.45, 1.0, p);
float n = hash11(floor((a / TAU + 0.5) * count) + 3.0);
{shape}
float len = mix(0.45, 1.0, n) * reach * grow * prof;
float spike = 1.0 - smoothstep(len * 0.75, len, d);
spike *= smoothstep(inner * grow, inner * grow + 0.05, d) + (1.0 - smoothstep(0.0, 0.25, p));
core = spike * fade;
halo = exp(-d * 3.5) * fade * 0.8;
tone = 1.0 - d / max(reach, 0.01);
"""
        out.append(shader(slug, name, "Impacto", desc, body, duration=0.45, colors=cols,
                          extra=[COUNT("count", 3, 48, count, "Quantidade de raios"), U("reach", 0.3, 1.0, 0.95, "Alcance"),
                                 U("sharpness", 0.5, 60, sharp, "Agudeza dos raios"), U("inner", 0.0, 0.6, 0.12, "Vazio central")]))
    return out

# ---------------------------------------------------------------- 3. Cortes
SLASH_FN = """
float slash_arc(vec2 q, float R, float spn, float w, float pp, float noise_amt) {
    vec2 c = vec2(0.0, R * 0.8);
    vec2 r = q - c;
    float ang = atan(r.x, -r.y);
    float u = ang / spn * 0.5 + 0.5;
    float head = pp * 1.7;
    float tail = head - 1.0;
    float vis = smoothstep(tail, tail + 0.35, u) * step(u, head) * step(0.0, u) * step(u, 1.0);
    float ww = w * sin(clamp(u, 0.0, 1.0) * PI) * (1.0 + noise_amt * (vnoise(vec2(u * 30.0, 2.0)) - 0.5));
    float d = abs(length(r) - R);
    return (1.0 - smoothstep(ww * 0.4, ww, d)) * vis;
}
"""
def slashes():
    out = []
    V = [
        ("corte_simples", "Corte simples", "Um arco de lâmina rápido na diagonal.", [(-0.35, 0.0, 0.0)], 0.0, False, ('#ffffff', '#7fd6ff')),
        ("corte_duplo", "Corte duplo", "Dois arcos paralelos em sequência.", [(-0.35, -0.12, 0.0), (-0.35, 0.14, 0.18)], 0.0, False, ('#ffffff', '#ff6a6a')),
        ("corte_em_x", "Corte em X", "Dois cortes cruzados formando um X.", [(-0.78, 0.0, 0.0), (0.78, 0.0, 0.15)], 0.0, False, ('#fff8e0', '#ffb030')),
        ("corte_garras", "Corte de garras", "Três riscos paralelos como garras.", [(-0.5, -0.16, 0.0), (-0.5, 0.0, 0.06), (-0.5, 0.16, 0.12)], 0.0, False, ('#ffe0e0', '#d0303a')),
        ("corte_vertical", "Corte vertical", "Corte de cima para baixo.", [(1.45, 0.0, 0.0)], 0.0, False, ('#e8f0ff', '#8a7cff')),
        ("corte_pincel", "Corte de pincel", "Arco com borda irregular de tinta.", [(-0.3, 0.0, 0.0)], 1.6, False, ('#f4ffe8', '#5ac24a')),
        ("corte_estilhacado", "Corte estilhaçado", "Arco que se quebra em pedaços ao sumir.", [(-0.4, 0.0, 0.0)], 0.0, True, ('#ffffff', '#40e0ff')),
        ("corte_giratorio", "Corte giratório", "Três arcos em volta, golpe em giro.", [(0.0, 0.0, 0.0), (2.09, 0.0, 0.1), (4.19, 0.0, 0.2)], 0.0, False, ('#fff0d0', '#ff8a20')),
    ]
    for slug, name, desc, arcs, noise, shatter, cols in V:
        body = ""
        for i, (angle, off, lag) in enumerate(arcs):
            body += f"""{{
    vec2 q = rot({F(angle)}) * uv + vec2(0.0, {F(off)});
    float pp = clamp((p - {F(lag)}) / {F(1.0 - lag)}, 0.0, 1.0);
    float s = slash_arc(q, radius, span, thickness, pp, {F(noise)});
    float fade = 1.0 - smoothstep(0.6, 1.0, pp);
    core += s * fade;
    halo += s * 0.5 * fade + exp(-abs(length(q - vec2(0.0, radius * 0.8)) - radius) / max(thickness * 2.5, 0.001)) * 0.15 * fade * step(0.001, pp);
}}
"""
        if shatter:
            body += "vec2 cell = floor(uv * 9.0); core *= step(smoothstep(0.5, 1.0, p), hash21(cell));\n"
        body += "tone = clamp(core, 0.0, 1.0);\n"
        out.append(shader(slug, name, "Corte", desc, body, duration=0.35, colors=cols,
                          extra=[U("thickness", 0.02, 0.4, 0.14, "Espessura da lâmina"), U("radius", 0.3, 2.0, 0.85, "Raio da curva"),
                                 U("span", 0.4, 3.0, 1.5, "Abertura do arco")]) )
        out[-1]['code'] = out[-1]['code'].replace("void fragment()", SLASH_FN + "\nvoid fragment()")
    return out

# ---------------------------------------------------------------- 4. Linhas de velocidade
def speedlines():
    out = []
    radial = """
float d = length(uv); float a = atan(uv.y, uv.x);
float cell = floor(a / TAU * count);
float r = hash11(cell + 7.0);
float w = fract(a / TAU * count);
float line = (1.0 - smoothstep(0.0, width * (0.5 + r), abs(w - 0.5) * 2.0));
float run = fract(d * 0.6 {dirsign} t * (0.8 + r) * 1.5 + r);
float streak = smoothstep(0.0, 0.2, run) * (1.0 - smoothstep(0.5, 1.0, run));
core = line * streak * step(r, density) * smoothstep(inner, inner + 0.25, d);
halo = core * 0.5;
tone = d;
"""
    rows = """
vec2 q = rot({ang}) * uv;
float row = floor(q.y * count);
float r = hash11(row + 1.3);
float yy = fract(q.y * count);
float line = 1.0 - smoothstep(0.0, width, abs(yy - 0.5) * 2.0);
float x = fract(q.x * 0.35 + t * (0.6 + r) * {dir} + r);
float streak = smoothstep(0.0, 0.1, x) * (1.0 - smoothstep(0.1, 0.55 + r * 0.3, x));
core = line * streak * step(r, density);
halo = core * 0.4;
tone = x;
"""
    V = [
        ("velocidade_foco_central", "Linhas de foco", "Linhas radiais correndo para fora, foco no centro.", radial.replace("{dirsign}", "-"), ('#ffffff', '#c0d8ff')),
        ("velocidade_convergente", "Linhas convergentes", "Linhas radiais puxadas para dentro.", radial.replace("{dirsign}", "+"), ('#fff0d0', '#ff9a40')),
        ("velocidade_horizontal", "Rastro horizontal", "Riscos horizontais correndo para a direita.", rows.replace("{ang}", "0.0").replace("{dir}", "-1.0"), ('#ffffff', '#7fd0ff')),
        ("velocidade_horizontal_esquerda", "Rastro para a esquerda", "Riscos horizontais correndo para a esquerda.", rows.replace("{ang}", "0.0").replace("{dir}", "1.0"), ('#ffe8e8', '#ff5a5a')),
        ("velocidade_diagonal", "Rastro diagonal", "Riscos inclinados, investida em mergulho.", rows.replace("{ang}", "0.5").replace("{dir}", "-1.0"), ('#f0e8ff', '#9a6aff')),
        ("velocidade_vertical", "Rastro vertical", "Riscos subindo, salto ou impulso.", rows.replace("{ang}", "1.5708").replace("{dir}", "1.0"), ('#e8fff0', '#40d080')),
        ("velocidade_anel_tunel", "Túnel de velocidade", "Anéis concêntricos correndo, sensação de túnel.", """
float d = length(uv); float a = atan(uv.y, uv.x);
float z = 0.3 / max(d, 0.05) + t * 2.0;
float rings = 1.0 - smoothstep(0.0, width * 2.0, abs(fract(z * count * 0.1) - 0.5) * 2.0);
float spokes = step(hash11(floor(a / TAU * count) + floor(z)), density);
core = rings * spokes * smoothstep(inner, inner + 0.3, d);
halo = core * 0.5;
tone = 1.0 - d;
""", ('#ffffff', '#40a0ff')),
        ("velocidade_anime_borda", "Moldura de velocidade", "Linhas só nas bordas, centro limpo (cutscene).", radial.replace("{dirsign}", "-").replace("smoothstep(inner, inner + 0.25, d)", "smoothstep(inner + 0.35, inner + 0.75, d)"), ('#ffffff', '#ffffff')),
    ]
    for slug, name, desc, body, cols in V:
        out.append(shader(slug, name, "Velocidade", desc, body, colors=cols, speed=1.2,
                          extra=[COUNT("count", 4, 120, 48, "Quantidade de linhas"), U("width", 0.02, 1.0, 0.35, "Largura das linhas"),
                                 U("density", 0.0, 1.0, 0.6, "Densidade"), U("inner", 0.0, 0.8, 0.25, "Vazio central")]))
    return out

# ---------------------------------------------------------------- 5. Explosões
def explosions():
    out = []
    V = [
        ("explosao_fogo", "Explosão de fogo", "Bola de fogo com borda de ruído que se desfaz.", 0.0, 1.0, False, ('#fff0a0', '#ff4a10')),
        ("explosao_plasma", "Explosão de plasma", "Explosão azulada e elétrica.", 0.0, 1.0, False, ('#e0f8ff', '#3060ff')),
        ("explosao_toxica", "Explosão tóxica", "Nuvem verde que estoura e borbulha.", 0.0, 1.0, False, ('#e8ffa0', '#3a9a20')),
        ("explosao_cogumelo", "Explosão cogumelo", "Bola que sobe deixando uma coluna.", 0.5, 1.0, True, ('#fff4c0', '#ff6a20')),
        ("explosao_achatada", "Explosão rasteira", "Explosão larga e baixa, rente ao chão.", 0.0, 2.2, False, ('#ffe8c0', '#d05020')),
        ("explosao_arcana", "Explosão arcana", "Explosão roxa com anel de energia.", 0.0, 1.0, True, ('#ffe0ff', '#8a30ff')),
        ("explosao_gelo", "Explosão de gelo", "Explosão fria branca e ciano.", 0.0, 1.0, False, ('#ffffff', '#40c8ff')),
        ("explosao_sangue", "Explosão carmesim", "Explosão vermelho-escura e densa.", 0.0, 1.0, False, ('#ff9a8a', '#7a0010')),
    ]
    for slug, name, desc, rise, ysq, ringed, cols in V:
        body = f"""
float r = mix(0.08, radius, 1.0 - pow(1.0 - p, 2.5));
vec2 q = uv; q.y += {F(rise)} * p;
float n = fbm(q * noise_scale + vec2(0.0, p * 2.0) + 4.0);
float d = length(q * vec2(1.0 / {F(ysq)}, 1.0)) + (n - 0.5) * turbulence;
float body_m = 1.0 - smoothstep(r * 0.7, r, d);
body_m *= smoothstep(p * 1.1 - 0.35, p * 1.1 - 0.12, n);
float heat = (1.0 - smoothstep(0.0, r, d)) * (1.0 - p);
core = body_m * 0.75;
halo = exp(-max(d - r, 0.0) * 6.0) * (1.0 - p) * 0.5;
tone = heat * 1.2;
"""
        if rise > 0:
            body += "float col_m = (1.0 - smoothstep(0.06, 0.14, abs(uv.x + (n - 0.5) * 0.1))) * step(0.0, uv.y + 0.0) * step(q.y, 0.0) * (1.0 - p) * smoothstep(0.1, 0.4, p);\ncore += col_m * 0.7;\n"
        if ringed:
            body += "float rr = radius * 1.1 * (1.0 - pow(1.0 - p, 3.0)); core += band(length(uv), rr, 0.04) * (1.0 - p); halo += exp(-abs(length(uv) - rr) * 12.0) * (1.0 - p) * 0.4;\n"
        out.append(shader(slug, name, "Explosão", desc, body, duration=0.9, colors=cols, intensity=1.0, hot=0.3,
                          extra=[U("radius", 0.2, 1.0, 0.75, "Tamanho"), U("noise_scale", 1.0, 10.0, 3.5, "Escala do ruído"),
                                 U("turbulence", 0.0, 1.0, 0.35, "Turbulência")]))
    return out

# ---------------------------------------------------------------- 6. Partículas
def particles():
    out = []
    loop = """
for (int i = 0; i < 80; i++) {{
    if (float(i) >= count) {{ break; }}
    float fi = float(i);
    float r1 = hash11(fi * 1.37 + 0.5); float r2 = hash11(fi * 7.13 + 1.1); float r3 = hash11(fi * 3.71 + 2.3);
    {motion}
    {shape}
}}
"""
    burst_motion = "float ang = r1 * TAU; vec2 dir = vec2(cos(ang), sin(ang)); float sp_ = spread * (0.4 + r2); vec2 pos = dir * sp_ * (1.0 - pow(1.0 - p, 2.0)) + vec2(0.0, gravity * p * p); float life = 1.0 - smoothstep(0.5 + r3 * 0.4, 1.0, p);"
    rise_motion = "float life_t = fract(t * 0.35 * (0.6 + r2) + r1); vec2 pos = vec2((r1 - 0.5) * spread * 2.0 + sin(t * 2.0 + fi) * 0.05, 0.9 - life_t * 1.9 * gravity_dir); float life = sin(life_t * PI);"
    fall_motion = "float life_t = fract(t * 0.25 * (0.6 + r2) + r1); vec2 pos = vec2((r1 - 0.5) * spread * 2.0 + sin(t * 1.5 + fi * 1.7) * 0.12, -1.0 + life_t * 2.0); float life = sin(life_t * PI);"
    still_motion = "vec2 pos = (vec2(r1, r2) - 0.5) * spread * 2.0; float life = pow(max(0.0, sin(t * (2.0 + r3 * 3.0) + fi)), 6.0);"
    dot_shape = "float d = length(uv - pos); float sz = size * (0.4 + r3) * life; core += 1.0 - smoothstep(sz * 0.3, sz, d); halo += soft(d, sz * 0.8) * life * 0.12; tone = max(tone, life);"
    streak_shape = "float d = seg(uv, pos, pos - dir * size * 3.0 * (1.0 - p)); float sz = size * 0.35 * life; core += (1.0 - smoothstep(sz * 0.3, sz, d)) * life; halo += soft(d, sz) * life * 0.1; tone = max(tone, life);"
    square_shape = "vec2 lq = rot(t * 3.0 * (r3 - 0.5) + p * 6.0 * r2) * (uv - pos); float sz = size * (0.5 + r3) * life; float d = max(abs(lq.x), abs(lq.y)); core += 1.0 - smoothstep(sz * 0.8, sz, d); tone = r2;"
    star_shape = "float sz = size * 3.0 * (0.4 + r3) * life; core += star4(uv - pos, sz); halo += soft(length(uv - pos), sz * 0.3) * life * 0.15; tone = r2;"
    petal_shape = "vec2 lq = rot(t * 2.0 * (r3 - 0.5) + r1 * 6.0) * (uv - pos); lq.x *= 2.2; float sz = size * (0.6 + r3) * life; float d = length(lq); core += 1.0 - smoothstep(sz * 0.6, sz, d); tone = r2;"
    bubble_shape = "float d = length(uv - pos); float sz = size * (0.6 + r3); core += band(d, sz, sz * 0.25) * life; halo += (1.0 - smoothstep(0.0, sz, d)) * 0.15 * life; tone = r2;"
    V = [
        ("particulas_faiscas", "Faíscas de impacto", "Faíscas riscadas que voam e caem.", 0.7, burst_motion, streak_shape, 40, ('#fff4c0', '#ff8a20'), dict(gravity=0.6)),
        ("particulas_brasas", "Brasas subindo", "Brasas que sobem balançando.", 0.0, rise_motion, dot_shape, 40, ('#ffd070', '#ff3a10'), dict(gravity=1.0)),
        ("particulas_destrocos", "Destroços", "Pedaços quadrados girando e caindo.", 0.9, burst_motion, square_shape, 26, ('#d8c8b0', '#6a5440'), dict(gravity=1.4)),
        ("particulas_brilhos", "Brilhos piscando", "Estrelinhas paradas que piscam.", 0.0, still_motion, star_shape, 24, ('#ffffff', '#ffe080'), dict(gravity=0.0)),
        ("particulas_confete", "Confete", "Papeizinhos coloridos caindo.", 0.0, fall_motion, square_shape, 50, ('#ff5a8a', '#40c8ff'), dict(gravity=0.0)),
        ("particulas_petalas", "Pétalas", "Pétalas caindo e girando.", 0.0, fall_motion, petal_shape, 30, ('#ffd0e0', '#ff6aa0'), dict(gravity=0.0)),
        ("particulas_bolhas", "Bolhas", "Bolhas que sobem do chão.", 0.0, rise_motion, bubble_shape, 24, ('#e0fbff', '#40a0ff'), dict(gravity=1.0)),
        ("particulas_poeira_estelar", "Poeira estelar", "Explosão de estrelinhas que se espalham.", 0.8, burst_motion, star_shape, 30, ('#ffffff', '#b080ff'), dict(gravity=-0.2)),
    ]
    for slug, name, desc, dur, motion, shape, count, cols, opt in V:
        body = loop.format(motion=motion, shape=shape) + "tone = clamp(tone, 0.0, 1.0);"
        extra = [COUNT("count", 1, 80, count, "Quantidade"), U("size", 0.005, 0.15, 0.04, "Tamanho"), U("spread", 0.1, 1.0, 0.8, "Espalhamento")]
        if dur > 0:
            extra.append(U("gravity", -1.0, 2.0, opt['gravity'], "Gravidade"))
        else:
            extra.append(U("gravity_dir", 0.2, 1.5, 1.0, "Altura percorrida"))
        out.append(shader(slug, name, "Partículas", desc, body, duration=dur, colors=cols, extra=extra))
    return out

# ---------------------------------------------------------------- 7. Elétrico
def electric():
    out = []
    flick = "float flick = step(0.25, hash11(floor(t * flicker) + 0.7));"
    bolt = """
float bolt_d(vec2 q, float seed, float tt) {
    float n = (fbm(vec2(q.x * 3.0 + seed, floor(tt * 14.0) * 1.7 + seed)) - 0.5) * 2.0;
    float n2 = (vnoise(vec2(q.x * 14.0 + seed, floor(tt * 14.0) + seed * 3.0)) - 0.5) * 0.3;
    float env = sin(clamp(q.x * 0.5 + 0.5, 0.0, 1.0) * PI);
    return abs(q.y - (n + n2) * jitter * env);
}
"""
    V = [
        ("eletrico_raio_horizontal", "Raio horizontal", "Descarga elétrica de lado a lado.", f"""
{flick}
float d = bolt_d(uv, 1.0, t);
core = (1.0 - smoothstep(width * 0.3, width, d)) * (0.6 + 0.4 * flick);
halo = soft(d, width * 2.0) * 0.5;
tone = 1.0 - d * 4.0;
""", 0.0, ('#ffffff', '#6aa8ff')),
        ("eletrico_queda_raio", "Queda de raio", "Raio que cai do alto até o chão.", """
vec2 q = vec2(uv.y, uv.x);
float reach = smoothstep(0.0, 0.25, p) * 2.0 - 1.0;
float d = bolt_d(q, 3.0, p * 4.0) + step(reach, q.x) * 10.0;
float fade = 1.0 - smoothstep(0.5, 1.0, p);
core = (1.0 - smoothstep(width * 0.3, width, d)) * fade;
halo = soft(d, width * 2.5) * 0.6 * fade + (1.0 - smoothstep(0.0, 0.35, length(uv - vec2(0.0, 0.9)))) * fade * smoothstep(0.2, 0.3, p);
tone = 1.0 - d * 3.0;
""", 0.7, ('#ffffff', '#ffe040')),
        ("eletrico_ramificado", "Raio ramificado", "Raio principal com galhos.", f"""
{flick}
float d = bolt_d(uv, 1.0, t);
d = min(d, bolt_d(rot(0.6) * (uv - vec2(-0.1, 0.0)) * vec2(1.0, 1.0) + vec2(0.0, 0.0), 5.0, t) + step(0.0, -(rot(0.6) * (uv - vec2(-0.1, 0.0))).x) * 10.0);
d = min(d, bolt_d(rot(-0.5) * (uv - vec2(0.3, 0.0)), 9.0, t) + step(0.0, -(rot(-0.5) * (uv - vec2(0.3, 0.0))).x) * 10.0);
core = (1.0 - smoothstep(width * 0.3, width, d)) * (0.6 + 0.4 * flick);
halo = soft(d, width * 2.0) * 0.5;
tone = 1.0 - d * 4.0;
""", 0.0, ('#f0e0ff', '#9a50ff')),
        ("eletrico_orbe_tentaculos", "Orbe com tentáculos", "Esfera de energia soltando raios em volta.", f"""
{flick}
float r = length(uv); float a = atan(uv.y, uv.x);
float core_o = 1.0 - smoothstep(0.18, 0.24, r);
float d = 10.0;
for (int i = 0; i < 6; i++) {{
    float fi = float(i);
    float aa = fi / 6.0 * TAU + floor(t * 3.0) * 0.9 + hash11(fi + floor(t * 3.0));
    vec2 q = rot(-aa) * uv; q.x = q.x * 1.6 - 0.6;
    d = min(d, bolt_d(q, fi * 3.0, t) + step(q.x, -1.0 + 0.28 * 1.6) * 10.0);
}}
core = core_o + (1.0 - smoothstep(width * 0.3, width, d)) * flick;
halo = soft(r - 0.2, 0.15) * 0.6 + soft(d, width * 2.0) * 0.3;
tone = 1.0 - r;
""", 0.0, ('#ffffff', '#40d0ff')),
        ("eletrico_corrente_zigue", "Corrente em zigue-zague", "Raio em zigue-zague regular, estilo cartoon.", f"""
{flick}
float tri = abs(fract(uv.x * zig + floor(t * 8.0) * 0.5) * 2.0 - 1.0) * 2.0 - 1.0;
float d = abs(uv.y - tri * jitter * 0.4);
core = (1.0 - smoothstep(width * 0.3, width, d)) * (0.7 + 0.3 * flick) * smoothstep(1.0, 0.85, abs(uv.x));
halo = soft(d, width * 2.0) * 0.5;
tone = 1.0 - d * 4.0;
""", 0.0, ('#fffff0', '#ffd020')),
        ("eletrico_estatica", "Estática", "Faíscas curtinhas surgindo ao redor.", """
vec2 cell = floor(uv * 7.0); vec2 f = fract(uv * 7.0) - 0.5;
float r = hash21(cell + floor(t * 10.0));
float on = step(0.72, r) * (1.0 - smoothstep(0.6, 1.0, length(uv)));
vec2 q = rot(r * 6.0) * f;
float d = abs(q.y - (vnoise(vec2(q.x * 12.0, r * 50.0)) - 0.5) * 0.3) + step(0.35, abs(q.x));
core = (1.0 - smoothstep(width * 0.6, width * 2.0, d)) * on;
halo = soft(length(f), 0.1) * on * 0.3;
tone = r;
""", 0.0, ('#ffffff', '#80b0ff')),
        ("eletrico_globo_plasma", "Globo de plasma", "Esfera de vidro com filamentos até a borda.", """
float r = length(uv); float a = atan(uv.y, uv.x);
float shell = band(r, 0.8, 0.02) + (1.0 - smoothstep(0.0, 0.1, r)) ;
float fil = 0.0;
for (int i = 0; i < 5; i++) {
    float fi = float(i);
    float aa = fi * 1.3 + sin(t * 0.7 + fi) * 1.2;
    vec2 q = rot(-aa) * uv;
    float w = (vnoise(vec2(q.x * 6.0 - t * 3.0, fi * 7.0)) - 0.5) * jitter * 0.6 * q.x;
    fil += (1.0 - smoothstep(width * 0.3, width, abs(q.y - w))) * step(0.0, q.x) * step(q.x, 0.8);
}
core = shell * 0.6 + fil;
halo = soft(r, 0.2) * 0.4 + (1.0 - smoothstep(0.7, 0.85, r)) * 0.15;
tone = 1.0 - r;
""", 0.0, ('#ffd0ff', '#c040ff')),
        ("eletrico_arco_entre_pontos", "Arco elétrico", "Arco curvo saltando entre dois pontos.", f"""
{flick}
vec2 q = uv; q.y += (1.0 - q.x * q.x) * 0.45;
float d = bolt_d(q, 2.0, t);
float ends = (1.0 - smoothstep(0.0, 0.12, length(uv - vec2(-1.0, 0.0)))) + (1.0 - smoothstep(0.0, 0.12, length(uv - vec2(1.0, 0.0))));
core = (1.0 - smoothstep(width * 0.3, width, d)) * (0.6 + 0.4 * flick) + ends * 0.0;
halo = soft(d, width * 2.0) * 0.5;
tone = 1.0 - d * 4.0;
""", 0.0, ('#e0ffff', '#30e0c0')),
    ]
    for slug, name, desc, body, dur, cols in V:
        extra = [U("width", 0.005, 0.15, 0.035, "Espessura"), U("jitter", 0.0, 1.0, 0.35, "Agitação")]
        if dur == 0:
            extra.append(U("flicker", 1.0, 40.0, 14.0, "Piscadas por segundo"))
        if "zig" in body:
            extra.append(U("zig", 1.0, 12.0, 4.0, "Dentes do zigue-zague"))
        s = shader(slug, name, "Elétrico", desc, body, duration=dur, colors=cols, extra=extra)
        s['code'] = s['code'].replace("void fragment()", bolt + "\nvoid fragment()")
        out.append(s)
    return out

# ---------------------------------------------------------------- 8. Auras
def auras():
    out = []
    base = """
vec2 q = uv; q.y -= 0.15;
float shape = length(q * vec2(1.0 / width, 1.0 / height));
vec2 nq = vec2(q.x * scale + {twist} * q.y, q.y * scale + t * 2.0);
float n = fbm(nq);
float lift = clamp(-q.y, -1.0, 1.0) * 0.45;
float f = 1.0 - smoothstep(0.55, 1.0, shape - lift + (n - 0.5) * turbulence);
float hollow = smoothstep(0.3, 0.8, shape);
core = f * hollow * 0.6 * {core_mul};
halo = f * (0.15 + 0.35 * hollow) + soft(shape - 0.8, 0.3) * 0.1;
tone = f * (1.0 - shape * 0.5);
{extra}
"""
    V = [
        ("aura_fogo", "Aura de fogo", "Chamas laranja envolvendo o personagem.", dict(twist="0.0", core_mul="1.0", extra=""), 'add', ('#ffe080', '#ff3a00')),
        ("aura_espiritual", "Aura espiritual", "Chama azul calma.", dict(twist="0.0", core_mul="0.8", extra=""), 'add', ('#e0f8ff', '#2a70ff')),
        ("aura_dourada", "Aura dourada", "Aura dourada de poder.", dict(twist="0.0", core_mul="1.0", extra="core += band(shape, 0.95, 0.03) * 0.5;"), 'add', ('#fffbe0', '#ffb800')),
        ("aura_espiral", "Aura espiral", "Aura torcida girando em espiral.", dict(twist="2.5", core_mul="1.0", extra=""), 'add', ('#e0fff0', '#20c070')),
        ("aura_pulsante", "Aura pulsante", "Aura com anéis de pulso subindo.", dict(twist="0.0", core_mul="0.8", extra="core += band(fract(-q.y * 2.0 + t * 0.8), 0.5, 0.06) * f;"), 'add', ('#ffe0f0', '#ff3a9a')),
        ("aura_eletrica", "Aura elétrica", "Aura com riscos elétricos.", dict(twist="0.0", core_mul="0.7", extra="float sp_ = 1.0 - smoothstep(0.0, 0.02, abs(fract(q.x * 6.0 + vnoise(vec2(q.y * 8.0, floor(t * 12.0))) * 2.0) - 0.5)); core += sp_ * f * step(0.6, vnoise(vec2(floor(t * 12.0), q.x * 3.0)));"), 'add', ('#ffffff', '#40b0ff')),
        ("aura_sombria", "Aura sombria", "Aura escura de fumaça roxa.", dict(twist="0.5", core_mul="1.0", extra=""), 'mix', ('#3a1050', '#05000a')),
        ("aura_fumaca", "Aura de fumaça", "Vapor cinza subindo em volta.", dict(twist="0.3", core_mul="0.8", extra=""), 'mix', ('#c0c0c8', '#40404a')),
    ]
    for slug, name, desc, v, blend, cols in V:
        body = base.format(**v)
        out.append(shader(slug, name, "Aura", desc, body, blend=blend, colors=cols, intensity=0.9, hot=0.15,
                          extra=[U("width", 0.2, 1.0, 0.45, "Largura"), U("height", 0.3, 1.2, 0.8, "Altura"),
                                 U("scale", 1.0, 10.0, 4.0, "Escala das chamas"), U("turbulence", 0.0, 1.5, 0.7, "Turbulência")]))
    return out

# ---------------------------------------------------------------- 9. Feixes
def beams():
    out = []
    V = [
        ("feixe_laser", "Laser fino", "Feixe fino e intenso.", "0.0", "1.0", "", 0.0, ('#ffffff', '#ff2a2a'), 0.04),
        ("feixe_energia_largo", "Feixe de energia largo", "Rajada grossa com textura de fluxo.", "0.0", "1.0", "", 0.0, ('#ffffff', '#30a0ff'), 0.25),
        ("feixe_ondulado", "Feixe ondulado", "Feixe que serpenteia em onda.", "sin(uv.x * 5.0 - t * 6.0) * 0.18", "1.0", "", 0.0, ('#f0ffe0', '#60e020'), 0.08),
        ("feixe_pulsos", "Feixe de pulsos", "Pacotes de energia viajando.", "0.0", "(0.4 + 0.6 * smoothstep(0.3, 0.7, sin(uv.x * 10.0 - t * 14.0) * 0.5 + 0.5))", "", 0.0, ('#ffffff', '#ffb020'), 0.12),
        ("feixe_helice", "Feixe em hélice", "Dois filamentos trançados.", "", "1.0", "helix", 0.0, ('#ffe0ff', '#a040ff'), 0.05),
        ("feixe_tracejado", "Rajada de tiros", "Projéteis tracejados em linha.", "0.0", "step(0.45, fract(uv.x * 4.0 - t * 5.0))", "", 0.0, ('#ffffe0', '#ffd020'), 0.05),
        ("feixe_carregado", "Feixe carregado", "Carrega uma esfera e dispara o feixe.", "0.0", "1.0", "charge", 1.2, ('#ffffff', '#40e0ff'), 0.2),
        ("feixe_sombrio", "Feixe sombrio", "Raio escuro com borda roxa.", "0.0", "1.0", "", 0.0, ('#c060ff', '#100018'), 0.18),
    ]
    for slug, name, desc, wave, mod, kind, dur, cols, wdef in V:
        if kind == "helix":
            body = """
float d1 = abs(uv.y - sin(uv.x * 6.0 - t * 8.0) * 0.15);
float d2 = abs(uv.y - sin(uv.x * 6.0 - t * 8.0 + PI) * 0.15);
float d = min(d1, d2);
float start = smoothstep(-1.0, -0.9, uv.x);
core = (1.0 - smoothstep(width * 0.3, width, d)) * start;
halo = (soft(d, width * 1.5) * 0.5 + soft(abs(uv.y), 0.12) * 0.3) * start;
tone = 1.0 - d * 5.0;
"""
        elif kind == "charge":
            body = """
float charge = smoothstep(0.0, 0.45, p);
float fire = smoothstep(0.45, 0.55, p) * (1.0 - smoothstep(0.85, 1.0, p));
float orb = 1.0 - smoothstep(0.05 + 0.2 * charge, 0.1 + 0.22 * charge, length(uv - vec2(-0.75, 0.0)));
float w = width * fire * (1.0 + 0.1 * sin(uv.x * 30.0 - t * 40.0));
float d = abs(uv.y);
float reach = smoothstep(-0.75, 1.0, uv.x) * step(uv.x, mix(-0.75, 1.2, smoothstep(0.45, 0.6, p)));
float flow = fbm(vec2(uv.x * 4.0 - t * 6.0, uv.y * 10.0));
core = orb * (1.0 - fire * 0.3) + (1.0 - smoothstep(w * 0.4, w, d)) * step(-0.75, uv.x) * reach;
halo = soft(length(uv - vec2(-0.75, 0.0)) - 0.15 * charge, 0.12) * charge * 0.8 + exp(-d / max(w * 1.5, 0.001)) * flow * reach * fire;
tone = 1.0 - d * 3.0;
"""
        else:
            body = f"""
float y = uv.y - ({wave});
float w = width * (1.0 + 0.12 * sin(uv.x * 20.0 - t * 30.0));
float d = abs(y);
float flow = fbm(vec2(uv.x * 4.0 - t * 6.0, y * 10.0));
float start = smoothstep(-1.0, -0.9, uv.x);
float m = {mod};
core = (1.0 - smoothstep(w * 0.4, w, d)) * start * m;
halo = exp(-d / max(w * 1.6, 0.001)) * (0.4 + flow) * start * m * 0.8 + (1.0 - smoothstep(0.0, w * 2.5, length(uv - vec2(-1.0, 0.0)))) * 0.6;
tone = 1.0 - d / max(w * 2.0, 0.001);
"""
        blend = 'mix' if slug == "feixe_sombrio" else 'add'
        out.append(shader(slug, name, "Feixe", desc, body, duration=dur, blend=blend, colors=cols,
                          extra=[U("width", 0.01, 0.5, wdef, "Largura do feixe")]))
    return out

FAMILIES = [rings, bursts, slashes, speedlines, explosions, particles, electric, auras, beams]
