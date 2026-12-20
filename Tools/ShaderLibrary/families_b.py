# Famílias 10–17: portal, círculo mágico, escudo, cura, gelo, fumaça, água, sombra.
from shaderlib_core import shader, F, U, COUNT

def simple(cat, items, extra_common, blend_default='add'):
    out = []
    for it in items:
        slug, name, desc, body, dur, cols = it[:6]
        opts = it[6] if len(it) > 6 else {}
        out.append(shader(slug, name, cat, desc, body, duration=dur, colors=cols, blend=opts.get('blend', blend_default),
                          extra=extra_common + opts.get('extra', []), speed=opts.get('speed', 1.0)))
    return out

# ---------------------------------------------------------------- 10. Portais e vórtices
def vortex():
    spiral = """
float d = length(uv); float a = atan(uv.y, uv.x);
float s = sin(a * arms + log(max(d, 0.001)) * twist * {dir} - t * 3.0);
float n = fbm(vec2(a * 2.0 + t * 0.5, d * 4.0 - t));
float disk = 1.0 - smoothstep(radius * 0.85, radius, d + (n - 0.5) * 0.15);
float arms_m = smoothstep(0.2, 1.0, s * 0.5 + 0.5 + (n - 0.5) * 0.6);
core = arms_m * disk * {inner};
halo = disk * 0.35 + soft(abs(d - radius), 0.05) * 0.4;
tone = 1.0 - d / max(radius, 0.01) + s * 0.2;
{extra}
"""
    def sp(dir_="1.0", inner="smoothstep(0.0, 0.25, d)", extra=""):
        return spiral.format(dir=dir_, inner=inner, extra=extra)
    items = [
        ("portal_espiral", "Portal espiral", "Portal girando com braços em espiral.", sp(), 0.0, ('#e0d0ff', '#6020ff')),
        ("portal_buraco_negro", "Buraco negro", "Centro escuro com disco de acreção.", sp(extra="float ev = 1.0 - smoothstep(0.18, 0.24, d); core *= 1.0 - ev; halo *= 1.0 - ev; core += band(d, 0.24, 0.02) * 1.5;"), 0.0, ('#fff0c0', '#ff6a10')),
        ("portal_galaxia", "Galáxia", "Espiral de estrelas com núcleo brilhante.", sp(inner="1.0", extra="core += (1.0 - smoothstep(0.0, 0.15, d)) * 1.2; core += step(0.985, hash21(floor(uv * 60.0))) * disk;"), 0.0, ('#ffffff', '#5060ff')),
        ("portal_redemoinho", "Redemoinho d'água", "Água girando para dentro.", sp(dir_="-1.0"), 0.0, ('#e0ffff', '#1080c0')),
        ("portal_invocacao", "Vórtice de invocação", "Espiral vermelha com anel de runas.", sp(extra="core += band(d, radius * 1.05, 0.015) * step(0.5, fract(a / TAU * 24.0 + t * 0.3));"), 0.0, ('#ffe0d0', '#d01010')),
        ("portal_tunel", "Túnel de dobra", "Túnel de profundidade infinita.", """
float d = length(uv); float a = atan(uv.y, uv.x);
float z = 0.4 / max(d, 0.02) + t * 2.0;
float tex = fbm(vec2(a / TAU * 8.0, z));
float stripes = smoothstep(0.4, 0.9, sin(z * 6.0) * 0.5 + 0.5);
core = tex * stripes * smoothstep(0.05, 0.3, d) * (1.0 - smoothstep(radius * 0.9, radius, d));
halo = (1.0 - smoothstep(0.0, 0.3, d)) * 0.8;
tone = 1.0 - d;
""", 0.0, ('#ffffff', '#20c0ff')),
        ("portal_hipnose", "Espiral hipnótica", "Espiral listrada clássica.", """
float d = length(uv); float a = atan(uv.y, uv.x);
float s = sin(a * arms + d * twist * 6.0 - t * 4.0);
core = smoothstep(-0.1, 0.1, s) * (1.0 - smoothstep(radius * 0.95, radius, d));
halo = 0.0;
tone = d;
""", 0.0, ('#ffffff', '#ff40a0')),
        ("portal_abertura", "Abertura de portal", "Fenda que se rasga e abre em portal.", """
float open_ = smoothstep(0.0, 0.5, p) * (1.0 - smoothstep(0.85, 1.0, p));
vec2 q = uv * vec2(1.0 / max(open_ * 0.8 + 0.02, 0.02), 1.0);
float d = length(q); float a = atan(uv.y, uv.x);
float n = fbm(vec2(a * 3.0, length(uv) * 5.0 - t * 2.0));
float rim = band(d, 0.9, 0.12 + n * 0.1);
core = rim + (1.0 - smoothstep(0.7, 0.9, d)) * n * 0.5;
halo = soft(abs(d - 0.9), 0.1) * 0.5;
tone = n;
""", 1.2, ('#f0ffe0', '#40ff80')),
    ]
    return simple("Portal", items, [U("radius", 0.3, 1.0, 0.85, "Raio"), COUNT("arms", 1, 8, 3, "Braços da espiral"), U("twist", 0.0, 8.0, 3.0, "Torção")])

# ---------------------------------------------------------------- 11. Círculos mágicos
def circles():
    head = """
float d = length(uv); float a = atan(uv.y, uv.x);
vec2 q = rot(t * 0.4) * uv; vec2 q2 = rot(-t * 0.25) * uv;
float rings = band(d, radius, line) + band(d, radius * 0.85, line * 0.7);
float ticks = band(d, radius * 0.92, 0.04) * step(0.6, fract(atan(q.y, q.x) / TAU * 48.0));
"""
    def mk(extra):
        return head + extra + "\nhalo = soft(abs(d - radius), 0.05) * 0.3 + core * 0.3;\ntone = 0.5 + 0.5 * sin(d * 10.0 - t * 2.0);"
    items = [
        ("circulo_pentagrama", "Círculo com pentagrama", "Círculo mágico com estrela de 5 pontas.", mk("core = rings + ticks + starpoly(q2, 5.0, 2.0, radius * 0.82, line);"), 0.0, ('#fff0c0', '#ff9a20')),
        ("circulo_hexagrama", "Círculo com hexagrama", "Estrela de 6 pontas girando.", mk("core = rings + ticks + starpoly(q2, 6.0, 2.0, radius * 0.82, line);"), 0.0, ('#e0f0ff', '#4080ff')),
        ("circulo_triangulo", "Selo triangular", "Triângulos sobrepostos em rotação oposta.", mk("core = rings + starpoly(q, 3.0, 1.0, radius * 0.82, line) + starpoly(q2, 3.0, 1.0, radius * 0.5, line);"), 0.0, ('#ffe0f0', '#e02080')),
        ("circulo_quadrado", "Selo quadrado", "Quadrados girando dentro do círculo.", mk("core = rings + starpoly(q, 4.0, 1.0, radius * 0.82, line) + starpoly(rot(0.785) * q2, 4.0, 1.0, radius * 0.82, line);"), 0.0, ('#e0ffe8', '#20c060')),
        ("circulo_octagrama", "Octagrama", "Estrela de 8 pontas com runas.", mk("core = rings + ticks + starpoly(q2, 8.0, 3.0, radius * 0.82, line) + band(d, radius * 0.3, line);"), 0.0, ('#f4e0ff', '#a040ff')),
        ("circulo_relogio", "Mostrador de relógio", "Círculo com marcas e ponteiros girando.", mk("""float h = 1.0 - smoothstep(line * 0.5, line, seg(uv, vec2(0.0), vec2(sin(t), -cos(t)) * radius * 0.5));
float m = 1.0 - smoothstep(line * 0.4, line * 0.8, seg(uv, vec2(0.0), vec2(sin(t * 6.0), -cos(t * 6.0)) * radius * 0.75));
float hours = band(d, radius * 0.9, 0.06) * step(0.85, fract(a / TAU * 12.0 + 0.075));
core = rings + hours + h + m;"""), 0.0, ('#fffbe0', '#c0a040')),
        ("circulo_mira", "Mira de alvo", "Retícula com cruz e cantoneiras.", mk("""float cross_ = (1.0 - smoothstep(line * 0.4, line, abs(q.x))) * step(radius * 0.3, abs(q.y)) + (1.0 - smoothstep(line * 0.4, line, abs(q.y))) * step(radius * 0.3, abs(q.x));
cross_ *= step(d, radius * 1.1);
core = band(d, radius, line) * step(0.3, fract(atan(q.y, q.x) / TAU * 4.0 + 0.15)) + cross_ + (1.0 - smoothstep(0.0, line * 1.5, d));"""), 0.0, ('#ffffff', '#ff3030')),
        ("circulo_runas_pontos", "Anel de runas", "Anéis de traços e pontos como escrita mágica.", mk("""float cell = floor(atan(q.y, q.x) / TAU * 36.0);
float glyph = step(0.4, hash11(cell)) * band(d, radius * 0.72, 0.035) * step(0.2, fract(atan(q.y, q.x) / TAU * 36.0));
float dots = (1.0 - smoothstep(0.0, line * 1.5, length(vec2(fract(atan(q2.y, q2.x) / TAU * 18.0) - 0.5, (d - radius * 0.55) * 6.0))));
core = rings + glyph + dots;"""), 0.0, ('#e0fff8', '#20d0b0')),
    ]
    return simple("Círculo mágico", items, [U("radius", 0.3, 1.0, 0.85, "Raio"), U("line", 0.004, 0.05, 0.014, "Espessura das linhas")])

# ---------------------------------------------------------------- 12. Escudos
def shields():
    items = [
        ("escudo_hexagonal", "Escudo hexagonal", "Bolha de escudo com malha de hexágonos.", """
float d = length(uv);
vec2 h = uv * cells; vec2 r_ = vec2(1.0, 1.732); vec2 h1 = mod(h, r_) - r_ * 0.5; vec2 h2 = mod(h - r_ * 0.5, r_) - r_ * 0.5;
vec2 g = dot(h1, h1) < dot(h2, h2) ? h1 : h2;
float edge = 1.0 - smoothstep(0.38, 0.45, hexd(g));
float inside = 1.0 - smoothstep(radius - 0.02, radius, d);
float fres = pow(clamp(d / radius, 0.0, 1.0), 3.0);
core = (edge * (0.3 + fres) + band(d, radius, 0.02)) * inside + band(d, radius, 0.015);
halo = fres * inside * 0.6 * (0.7 + 0.3 * sin(t * 3.0));
tone = fres;
""", 0.0, ('#e0fbff', '#20a0ff')),
        ("escudo_parede", "Barreira", "Parede de energia vertical com linhas correndo.", """
float inside = (1.0 - smoothstep(0.08, 0.12, abs(uv.x))) * (1.0 - smoothstep(0.85, 0.95, abs(uv.y)));
float lines_ = step(0.7, fract(uv.y * cells - t * 2.0));
core = inside * (0.3 + lines_ * 0.6) + (1.0 - smoothstep(0.0, 0.015, abs(abs(uv.x) - 0.1))) * step(abs(uv.y), 0.95);
halo = soft(abs(uv.x), 0.08) * step(abs(uv.y), 0.95) * 0.5;
tone = lines_;
""", 0.0, ('#fff0e0', '#ff8030')),
        ("escudo_ondulacao", "Escudo com ondulação", "Bolha que treme com ondas a partir de um impacto.", """
float d = length(uv);
float hit = length(uv - vec2(radius * 0.7, -0.1));
float wave_ = sin(hit * 30.0 - t * 12.0) * exp(-hit * 3.0) * 0.5 + 0.5;
float inside = 1.0 - smoothstep(radius - 0.02, radius, d);
float fres = pow(clamp(d / radius, 0.0, 1.0), 4.0);
core = (fres + wave_ * 0.4 * exp(-hit * 2.0)) * inside + band(d, radius, 0.012);
halo = fres * inside * 0.5;
tone = wave_;
""", 0.0, ('#e0ffe8', '#30d070')),
        ("escudo_cristal", "Escudo de cristal", "Bolha com facetas de cristal.", """
float d = length(uv);
vec2 v = voronoi(uv * cells * 0.6 + vec2(0.0, t * 0.1));
float edge = 1.0 - smoothstep(0.0, 0.06, v.y);
float inside = 1.0 - smoothstep(radius - 0.02, radius, d);
float fres = pow(clamp(d / radius, 0.0, 1.0), 2.5);
core = (edge * 0.8 + v.x * 0.2 + fres * 0.5) * inside;
halo = fres * inside * 0.4;
tone = v.x;
""", 0.0, ('#ffffff', '#a0c8ff')),
        ("escudo_cupula", "Cúpula", "Meia bolha apoiada no chão.", """
vec2 q = uv - vec2(0.0, 0.7);
float d = length(q * vec2(0.85, 1.0));
float above = step(q.y, 0.0);
float inside = (1.0 - smoothstep(radius - 0.02, radius, d)) * above;
float fres = pow(clamp(d / radius, 0.0, 1.0), 3.0);
float scan = step(0.8, fract(q.y * cells * 0.5 + t));
core = (fres + scan * 0.25) * inside + band(d, radius, 0.015) * above + (1.0 - smoothstep(0.0, 0.02, abs(q.y))) * step(abs(q.x), radius * 1.15);
halo = fres * inside * 0.5;
tone = fres;
""", 0.0, ('#fffbe0', '#e0b020')),
        ("escudo_aparar", "Aparar (parry)", "Clarão de defesa perfeita com estrela.", """
float fl = 1.0 - smoothstep(0.0, 0.6, p);
float s = star4(uv, (0.3 + 0.9 * p) * radius) * fl;
float rr = band(length(uv), radius * (0.2 + 0.8 * (1.0 - pow(1.0 - p, 3.0))), 0.03) * (1.0 - p);
core = s + rr;
halo = soft(length(uv), 0.2) * fl;
tone = 1.0 - length(uv);
""", 0.4, ('#ffffff', '#40e0ff')),
        ("escudo_runa", "Escudo de runa", "Círculo protetor com cruz rúnica.", """
float d = length(uv); vec2 q = rot(t * 0.3) * uv;
float cross_ = (1.0 - smoothstep(0.01, 0.025, abs(q.x))) + (1.0 - smoothstep(0.01, 0.025, abs(q.y)));
cross_ *= step(d, radius * 0.8);
core = band(d, radius, 0.02) + band(d, radius * 0.8, 0.012) + cross_ + (1.0 - smoothstep(radius * 0.18, radius * 0.2, d)) * 0.4;
halo = (1.0 - smoothstep(0.0, radius, d)) * 0.25 * (0.7 + 0.3 * sin(t * 2.0));
tone = 1.0 - d;
""", 0.0, ('#fff4e0', '#ffa040')),
        ("escudo_reflexo", "Placa refletora", "Placa retangular com brilho varrendo.", """
vec2 q = rot(0.3) * uv;
float inside = (1.0 - smoothstep(0.55, 0.57, abs(q.x))) * (1.0 - smoothstep(0.75, 0.77, abs(q.y)));
float sheen = 1.0 - smoothstep(0.0, 0.12, abs(q.x + q.y * 0.6 - (fract(t * 0.5) * 3.0 - 1.5)));
float border = inside * (1.0 - smoothstep(0.0, 0.03, min(0.56 - abs(q.x), 0.76 - abs(q.y))));
core = inside * (0.15 + sheen * 0.8) + border;
halo = inside * 0.2;
tone = sheen;
""", 0.0, ('#ffffff', '#80a0c0')),
    ]
    return simple("Escudo", items, [U("radius", 0.3, 1.0, 0.8, "Raio"), U("cells", 2.0, 20.0, 8.0, "Densidade da malha")])

# ---------------------------------------------------------------- 13. Cura e bônus
def heal():
    rising = """
for (int i = 0; i < 40; i++) {{
    if (float(i) >= count) {{ break; }}
    float fi = float(i); float r1 = hash11(fi * 1.7); float r2 = hash11(fi * 4.3 + 1.0);
    float lt = fract(t * 0.3 * (0.7 + r2) + r1);
    vec2 pos = vec2((r1 - 0.5) * 1.2, 0.8 - lt * 1.7);
    float life = sin(lt * PI);
    vec2 lq = (uv - pos) / max(size * (0.6 + r2), 0.001);
    {shape}
}}
"""
    plus = "float m = (1.0 - smoothstep(0.25, 0.35, abs(lq.x))) * step(abs(lq.y), 1.0) + (1.0 - smoothstep(0.25, 0.35, abs(lq.y))) * step(abs(lq.x), 1.0); core += clamp(m, 0.0, 1.0) * life; halo += soft(length(lq), 1.0) * life * 0.1;"
    heartm = "float m = 1.0 - smoothstep(0.0, 0.08, heart(lq * 0.8)); core += m * life; halo += soft(length(lq), 1.2) * life * 0.08;"
    arrow = "float m = (1.0 - smoothstep(0.15, 0.3, abs(abs(lq.x) - (lq.y + 0.6) * 0.8 + 0.0))) * step(abs(lq.x), 0.9) * step(-0.6, lq.y) * step(lq.y, 0.6); core += m * life; halo += soft(length(lq), 1.0) * life * 0.08;"
    leaf = "vec2 lr = rot(t + fi) * lq; lr.x *= 2.0; float m = 1.0 - smoothstep(0.7, 0.9, length(lr)); core += m * life; tone = r2;"
    column = "float col_ = (1.0 - smoothstep(0.25, 0.55, abs(uv.x))) * (1.0 - smoothstep(0.6, 1.0, uv.y)); halo += col_ * 0.5 * (0.8 + 0.2 * sin(t * 3.0));"
    items = [
        ("cura_cruzes_subindo", "Cruzes de cura", "Sinais de mais subindo em volta.", rising.format(shape=plus) + column, 0.0, ('#e0ffe0', '#30d060')),
        ("cura_coracoes", "Corações", "Coraçõezinhos subindo.", rising.format(shape=heartm), 0.0, ('#ffe0ea', '#ff4070')),
        ("cura_setas_bonus", "Setas de bônus", "Setas subindo (aumento de atributo).", rising.format(shape=arrow) + column, 0.0, ('#fff4d0', '#ffb020')),
        ("cura_folhas", "Folhas de regeneração", "Folhas girando e subindo.", rising.format(shape=leaf), 0.0, ('#e8ffd0', '#50b020')),
        ("cura_coluna_brilho", "Coluna de luz", "Coluna suave com brilhos.", """
float col_ = (1.0 - smoothstep(0.2, 0.5, abs(uv.x))) * smoothstep(1.0, 0.2, -uv.y + 0.2);
float tw = step(0.97, hash21(floor(vec2(uv.x * 30.0, uv.y * 30.0 + t * 8.0))));
core = tw * col_ * 1.5 + band(length((uv - vec2(0.0, 0.85)) * vec2(1.0, 3.5)), 0.45, 0.05);
halo = col_ * 0.6;
tone = col_;
""", 0.0, ('#ffffff', '#60ffb0')),
        ("cura_aureola", "Auréola", "Anel de luz acima da cabeça.", """
vec2 q = (uv - vec2(0.0, -0.65)) * vec2(1.0, 3.2);
float d = length(q);
core = band(d, 0.38, 0.05) * (0.8 + 0.2 * sin(t * 4.0));
halo = soft(abs(d - 0.38), 0.08) * 0.6;
tone = 1.0 - abs(d - 0.38) * 6.0;
""", 0.0, ('#fffff0', '#ffd040')),
        ("cura_pulso_coracao", "Pulso vital", "Coração que pulsa com batida.", """
float beat = pow(abs(sin(t * 3.0)), 12.0);
float s = 0.75 + beat * 0.15;
float h = heart(uv / s);
core = (1.0 - smoothstep(0.0, 0.02, h)) * (0.5 + 0.5 * beat) + band(h, 0.08 + beat * 0.15, 0.03) * beat;
halo = soft(max(h, 0.0), 0.1) * (0.4 + beat * 0.6);
tone = 0.5 + beat * 0.5;
""", 0.0, ('#ffe0e8', '#ff2050')),
        ("cura_raios_sagrados", "Bênção", "Raios descendo do alto sobre o alvo.", """
vec2 src = vec2(0.0, -1.3);
vec2 dq = uv - src; float a = atan(dq.x, dq.y);
float rays = pow(abs(sin(a * 14.0 + sin(t) * 0.5)), 8.0) * step(abs(a), 0.5);
float fall = 1.0 - smoothstep(0.5, 2.3, length(dq));
core = rays * fall * 0.8;
halo = fall * (1.0 - smoothstep(0.0, 0.5, abs(a))) * 0.4;
tone = fall;
""", 0.0, ('#fffff0', '#ffe080')),
    ]
    return simple("Cura e bônus", items, [COUNT("count", 1, 40, 14, "Quantidade"), U("size", 0.02, 0.2, 0.07, "Tamanho dos símbolos")])

# ---------------------------------------------------------------- 14. Gelo
def ice():
    items = [
        ("gelo_estilhacos", "Estilhaços de gelo", "Lascas pontudas explodindo para fora.", """
float d = length(uv); float a = atan(uv.y, uv.x);
float cell = floor(a / TAU * count);
float r = hash11(cell);
float ca = (cell + 0.5) / count * TAU;
vec2 q = rot(-ca) * uv;
float len = reach * (0.5 + r * 0.5) * (1.0 - pow(1.0 - p, 3.0));
float tri = step(0.0, q.x) * step(q.x, len) * step(abs(q.y), (len - q.x) * 0.18 * (0.6 + r));
float fade = 1.0 - smoothstep(0.6, 1.0, p);
core = tri * fade * (0.6 + 0.4 * step(0.0, q.y));
halo = soft(d, 0.2) * fade * 0.4;
tone = q.x / max(len, 0.01);
""", 0.6, ('#ffffff', '#40c8ff')),
        ("gelo_geada", "Geada se espalhando", "Gelo cristalino cobrindo a partir do centro.", """
vec2 v = voronoi(uv * 6.0);
float d = length(uv);
float front = (1.0 - pow(1.0 - p, 2.0)) * reach + (v.x - 0.5) * 0.2;
float inside = 1.0 - smoothstep(front - 0.05, front, d);
float edge = 1.0 - smoothstep(0.0, 0.05, v.y);
core = inside * (0.2 + edge * 0.8) * (1.0 - smoothstep(0.8, 1.0, p));
halo = band(d, front, 0.06) * 0.6;
tone = edge;
""", 1.0, ('#ffffff', '#80d0ff')),
        ("gelo_espinhos_chao", "Espinhos de gelo", "Cristais pontudos brotando do chão.", """
float x = uv.x * count * 0.5;
float cell = floor(x); float f = fract(x) - 0.5;
float r = hash11(cell + 3.0);
float h = reach * (0.4 + r * 0.6) * smoothstep(r * 0.3, r * 0.3 + 0.25, p) * (1.0 - smoothstep(0.75, 1.0, p));
float y = 0.9 - uv.y;
float spike = step(0.0, y) * step(y, h) * step(abs(f), (1.0 - y / max(h, 0.001)) * 0.45);
core = spike * (0.6 + 0.4 * step(0.0, f));
halo = spike * 0.3 + (1.0 - smoothstep(0.0, 0.1, abs(y))) * 0.3 * (1.0 - p);
tone = y / max(h, 0.001);
""", 0.9, ('#ffffff', '#30a0e0')),
        ("gelo_floco", "Floco de neve", "Floco de 6 pontas girando.", """
vec2 q = rot(t * 0.3) * uv;
float a = atan(q.y, q.x); float d = length(q);
float sect = mod(a + PI / 6.0, PI / 3.0) - PI / 6.0;
vec2 s = vec2(cos(sect), sin(abs(sect))) * d;
float arm = (1.0 - smoothstep(0.01, 0.025, s.y)) * step(s.x, reach * 0.9);
float br = 0.0;
for (int i = 1; i < 4; i++) { float bx = reach * 0.9 * float(i) / 4.0; br += (1.0 - smoothstep(0.01, 0.025, abs(s.y - (s.x - bx) * 0.8))) * step(bx, s.x) * step(s.x, bx + reach * 0.2 * (1.2 - float(i) * 0.25)); }
core = arm + br + (1.0 - smoothstep(0.05, 0.07, d));
halo = soft(d, 0.2) * 0.3;
tone = 1.0 - d;
""", 0.0, ('#ffffff', '#a0e0ff')),
        ("gelo_anel_congelante", "Anel congelante", "Anel de gelo com cristais na borda.", """
float d = length(uv); float a = atan(uv.y, uv.x);
float r = reach * (1.0 - pow(1.0 - p, 3.0));
float teeth = abs(fract(a / TAU * count) - 0.5) * 2.0;
float ring_m = step(abs(d - r), 0.03 + (1.0 - teeth) * 0.12 * (1.0 - p));
core = ring_m * (1.0 - smoothstep(0.7, 1.0, p));
halo = soft(abs(d - r), 0.05) * (1.0 - p) * 0.5;
tone = 1.0 - abs(d - r) * 5.0;
""", 0.7, ('#ffffff', '#50b8ff')),
        ("gelo_nevoa", "Névoa gelada", "Névoa fria rastejando.", """
float n = fbm(vec2(uv.x * 2.0 - t * 0.4, uv.y * 3.0));
float n2 = fbm(vec2(uv.x * 4.0 + t * 0.3, uv.y * 5.0 + 3.0));
float low = smoothstep(-0.2, 0.9, uv.y);
core = smoothstep(0.35, 0.8, n * n2 * 2.0) * low * 0.6;
halo = low * n * 0.3;
tone = n2;
""", 0.0, ('#ffffff', '#90c8e8'), {'blend': 'mix'}),
        ("gelo_chuva_estalactites", "Chuva de estalactites", "Pingentes de gelo caindo.", """
float x = uv.x * count * 0.5; float cell = floor(x); float f = fract(x) - 0.5;
float r = hash11(cell + 9.0);
float y = fract(t * (0.5 + r * 0.5) + r) * 2.6 - 1.3;
float ly = uv.y - y;
float len = reach * 0.4 * (0.5 + r);
float tri = step(-len, ly) * step(ly, 0.0) * step(abs(f), (-ly / max(len, 0.001)) * 0.0 + (1.0 + ly / max(len, 0.001)) * 0.25);
core = tri * step(0.35, r);
halo = tri * 0.3;
tone = 1.0 + ly / max(len, 0.001);
""", 0.0, ('#ffffff', '#60b0ff')),
        ("gelo_estilhacar", "Gelo se partindo", "Bloco de gelo que racha e se parte.", """
vec2 v = voronoi(uv * 4.0);
vec2 id = floor(uv * 4.0);
float crack = 1.0 - smoothstep(0.0, 0.04 + p * 0.1, v.y);
float block = (1.0 - smoothstep(0.75, 0.8, max(abs(uv.x), abs(uv.y)) + p * hash21(id) * 0.5));
float fall = step(p, 0.95);
core = block * (0.25 + crack * smoothstep(0.0, 0.3, p)) * fall * (1.0 - smoothstep(0.6, 1.0, p));
halo = block * 0.2 * (1.0 - p);
tone = crack;
""", 1.0, ('#ffffff', '#70c0f0')),
    ]
    return simple("Gelo", items, [COUNT("count", 4, 40, 14, "Quantidade"), U("reach", 0.2, 1.2, 0.85, "Alcance")])

# ---------------------------------------------------------------- 15. Fumaça e poeira
def smoke():
    puff = """
float m = 0.0;
for (int i = 0; i < 7; i++) {{
    float fi = float(i); float r = hash11(fi * 3.1 + 1.0);
    vec2 c = vec2((r - 0.5) * spread * {xs}, {y0} - {rise} * p * (0.5 + r)) + vec2({drift} * p * (fi - 3.0) * 0.12, 0.0);
    float rr = size * (0.5 + r) * (0.3 + 1.2 * (1.0 - pow(1.0 - p, 2.0)));
    float n = fbm((uv - c) * 4.0 + fi * 7.0 + p);
    m = max(m, 1.0 - smoothstep(rr * 0.6, rr, length(uv - c) + (n - 0.5) * 0.25));
}}
core = m * (1.0 - smoothstep(0.4, 1.0, p));
halo = 0.0;
tone = 1.0 - m * 0.6;
"""
    items = [
        ("fumaca_arranque", "Fumaça de arranque", "Baforada no pé ao dar dash.", puff.format(xs="1.0", y0="0.75", rise="0.3", drift="-1.5"), 0.7, ('#e8e4dc', '#7a7470')),
        ("fumaca_nuvem_poeira", "Nuvem de poeira", "Poeira levantando em volta.", puff.format(xs="1.6", y0="0.6", rise="0.6", drift="2.0"), 1.0, ('#e0c8a0', '#806040')),
        ("fumaca_poeira_impacto", "Poeira de impacto no chão", "Anel de poeira rente ao chão.", """
vec2 q = (uv - vec2(0.0, 0.75)) * vec2(1.0, 3.0);
float d = length(q);
float r = spread * (1.0 - pow(1.0 - p, 3.0));
float n = fbm(uv * 6.0 + p * 2.0);
float m = (1.0 - smoothstep(size * 2.0, size * 4.0, abs(d - r) + (n - 0.5) * 0.3)) * step(-0.1, uv.y - 0.3);
core = m * (1.0 - smoothstep(0.3, 1.0, p));
tone = 1.0 - n;
""", 0.8, ('#d8c0a0', '#705840')),
        ("fumaca_rastro", "Rastro de fumaça", "Faixa de fumaça horizontal se dissipando.", """
float n = fbm(vec2(uv.x * 3.0 - t * 1.5, uv.y * 4.0));
float w = size * 3.0 * (1.0 + (1.0 - uv.x) * 0.6);
float m = 1.0 - smoothstep(w * 0.4, w, abs(uv.y + (n - 0.5) * 0.3));
core = m * smoothstep(1.0, 0.6, uv.x) * smoothstep(-1.0, -0.3, uv.x) * (0.5 + n * 0.5);
tone = n;
""", 0.0, ('#d0d0d8', '#505058')),
        ("fumaca_vapor", "Vapor", "Vapor branco subindo.", """
vec2 q = vec2(uv.x * 2.0 + sin(uv.y * 3.0 + t) * 0.3, uv.y * 1.5 + t * 1.2);
float n = fbm(q);
float col_ = 1.0 - smoothstep(size * 4.0, size * 8.0, abs(uv.x + (n - 0.5) * 0.4));
core = smoothstep(0.35, 0.7, n) * col_ * smoothstep(1.0, 0.3, uv.y) * smoothstep(-1.0, -0.4, uv.y);
tone = n;
""", 0.0, ('#ffffff', '#b0b8c0')),
        ("fumaca_nevoeiro", "Nevoeiro", "Névoa densa passando devagar.", """
float n = fbm(uv * 1.5 + vec2(t * 0.15, 0.0));
float n2 = fbm(uv * 3.0 - vec2(t * 0.1, t * 0.05));
core = smoothstep(0.3, 0.75, n * 0.6 + n2 * 0.5) * spread;
tone = n2;
""", 0.0, ('#d8dce0', '#7a8088')),
        ("fumaca_tinta", "Nuvem de tinta", "Mancha de tinta preta se espalhando.", """
float n = fbm(uv * 3.0 + p * 1.5);
float d = length(uv);
float r = spread * (1.0 - pow(1.0 - p, 2.0)) * 0.9;
float m = 1.0 - smoothstep(r * 0.8, r, d + (n - 0.5) * 0.5);
core = m * (1.0 - smoothstep(0.6, 1.0, p)) * (0.7 + 0.3 * n);
tone = n;
""", 1.0, ('#202028', '#000000')),
        ("fumaca_cinzas", "Cinzas", "Fumaça escura com cinzas acesas subindo.", """
float n = fbm(vec2(uv.x * 2.0, uv.y * 2.0 + t * 0.8));
float m = smoothstep(0.4, 0.8, n) * smoothstep(1.0, 0.0, -uv.y) * 0.8;
float ember = step(0.985, hash21(floor(vec2(uv.x * 40.0, uv.y * 40.0 + t * 10.0)))) * smoothstep(-0.8, 0.5, uv.y);
core = m + ember * 0.0;
tone = 1.0 - ember;
""", 0.0, ('#ff6a20', '#2a2420')),
    ]
    return simple("Fumaça e poeira", items, [U("size", 0.05, 0.5, 0.2, "Tamanho"), U("spread", 0.2, 1.5, 0.9, "Espalhamento")], blend_default='mix')

# ---------------------------------------------------------------- 16. Água
def water():
    items = [
        ("agua_respingo", "Respingo", "Gotas espirrando em arco a partir do chão.", """
for (int i = 0; i < 30; i++) {
    float fi = float(i); float r1 = hash11(fi * 2.3); float r2 = hash11(fi * 5.1 + 2.0);
    float ang = mix(-2.6, -0.5, r1);
    vec2 v = vec2(cos(ang), sin(ang)) * (0.8 + r2 * 0.9) * spread;
    vec2 pos = vec2(0.0, 0.8) + v * p + vec2(0.0, 2.2 * p * p);
    float sz = size * (0.4 + r2) * (1.0 - p * 0.6);
    core += 1.0 - smoothstep(sz * 0.4, sz, length(uv - pos));
}
core *= 1.0 - smoothstep(0.7, 1.0, p);
halo = core * 0.3;
tone = core;
""", 0.8, ('#ffffff', '#3090ff')),
        ("agua_ondas_circulares", "Ondas circulares", "Anéis de ondulação no chão.", """
vec2 q = (uv - vec2(0.0, 0.5)) * vec2(1.0, 2.5);
float d = length(q);
float w = sin(d * 18.0 - t * 5.0) * 0.5 + 0.5;
core = smoothstep(0.75, 0.95, w) * (1.0 - smoothstep(0.2, spread, d)) ;
halo = core * 0.3;
tone = w;
""", 0.0, ('#e0ffff', '#2080c0')),
        ("agua_onda", "Onda", "Onda horizontal com espuma.", """
float y = sin(uv.x * 3.0 - t * 2.0) * 0.12 + sin(uv.x * 7.0 + t * 1.3) * 0.04;
float surf = uv.y - y - 0.2;
float body_ = step(0.0, surf) * (1.0 - smoothstep(0.6, 0.9, surf));
float foam = (1.0 - smoothstep(0.0, size * 0.5, abs(surf))) * (0.6 + 0.4 * vnoise(vec2(uv.x * 20.0 - t * 4.0, 1.0)));
core = body_ * 0.5 + foam;
halo = foam * 0.4;
tone = 1.0 - surf * 2.0;
""", 0.0, ('#ffffff', '#1060c0')),
        ("agua_bolhas_subindo", "Bolhas na água", "Bolhas de vários tamanhos subindo.", """
for (int i = 0; i < 24; i++) {
    float fi = float(i); float r1 = hash11(fi * 1.9); float r2 = hash11(fi * 6.7 + 3.0);
    float lt = fract(t * 0.3 * (0.5 + r2) + r1);
    vec2 pos = vec2((r1 - 0.5) * spread * 2.0 + sin(lt * 10.0 + fi) * 0.04, 1.0 - lt * 2.0);
    float sz = size * (0.3 + r2);
    float d = length(uv - pos);
    core += band(d, sz, sz * 0.2) + (1.0 - smoothstep(0.0, sz * 0.3, length(uv - pos + vec2(sz * 0.35, sz * 0.35)))) * 0.8;
}
halo = core * 0.2;
tone = 0.6;
""", 0.0, ('#ffffff', '#40b0ff')),
        ("agua_chicote", "Chicote d'água", "Faixa de água em arco varrendo.", """
float head = p * 2.4 - 1.2;
float y = sin(uv.x * 2.5 + p * 4.0) * 0.35;
float d = abs(uv.y - y);
float vis = smoothstep(head - 1.2, head - 0.2, uv.x) * step(uv.x, head);
float n = vnoise(vec2(uv.x * 15.0 - p * 10.0, uv.y * 5.0));
core = (1.0 - smoothstep(size * 0.4, size * (0.8 + n * 0.4), d)) * vis * (1.0 - smoothstep(0.75, 1.0, p));
halo = soft(d, size) * vis * 0.3 * (1.0 - p);
tone = 1.0 - d * 6.0;
""", 0.6, ('#ffffff', '#2080ff')),
        ("agua_chuva", "Chuva", "Chuva inclinada caindo.", """
vec2 q = rot(0.25) * uv;
float x = q.x * 40.0 * spread; float cell = floor(x);
float r = hash11(cell);
float y = fract(q.y * 0.6 - t * (1.5 + r) + r);
float line = (1.0 - smoothstep(0.03, 0.08, abs(fract(x) - 0.5))) * (1.0 - smoothstep(0.0, size * 1.5, y));
core = line * step(0.4, r) * 0.8;
tone = r;
""", 0.0, ('#e0f0ff', '#6080a0')),
        ("agua_gotas_estouro", "Estouro de gotas", "Gotas em gota (formato lágrima) para todos os lados.", """
for (int i = 0; i < 18; i++) {
    float fi = float(i); float ang = fi / 18.0 * TAU + hash11(fi) * 0.3;
    vec2 dir = vec2(cos(ang), sin(ang));
    vec2 pos = dir * spread * (1.0 - pow(1.0 - p, 2.0)) * (0.6 + hash11(fi + 4.0) * 0.4);
    vec2 lq = uv - pos; vec2 lr = vec2(dot(lq, dir), dot(lq, vec2(-dir.y, dir.x)));
    float sz = size * (1.0 - p * 0.5);
    float drop_ = length(vec2(max(lr.x, -lr.x * 0.35), lr.y * (1.0 + max(-lr.x, 0.0) * 6.0)));
    core += 1.0 - smoothstep(sz * 0.4, sz, drop_);
}
core *= 1.0 - smoothstep(0.65, 1.0, p);
halo = core * 0.3;
tone = core;
""", 0.6, ('#ffffff', '#2a80ff')),
        ("agua_mare", "Maré", "Superfície de água ondulando com reflexos.", """
float n = fbm(vec2(uv.x * 3.0 + t * 0.3, uv.y * 8.0 - t * 0.6));
float caust = pow(1.0 - abs(sin(n * 12.0)), 6.0);
float surf = step(0.1, uv.y + sin(uv.x * 4.0 + t) * 0.05);
core = surf * (0.25 + caust * 0.8);
halo = surf * 0.2;
tone = caust;
""", 0.0, ('#c0f8ff', '#0a4a8a')),
    ]
    return simple("Água", items, [U("size", 0.02, 0.3, 0.06, "Tamanho"), U("spread", 0.2, 1.5, 0.9, "Espalhamento")])

# ---------------------------------------------------------------- 17. Sombra e trevas
def shadow():
    items = [
        ("sombra_tentaculos", "Tentáculos sombrios", "Tentáculos escuros subindo do chão.", """
float m = 0.0;
for (int i = 0; i < 7; i++) {
    float fi = float(i); float r = hash11(fi * 2.7);
    float x0 = (fi / 6.0 - 0.5) * spread * 1.6;
    float h = 0.6 + r * 0.9;
    float yy = 0.9 - uv.y;
    float x = x0 + sin(yy * 4.0 + t * 2.0 + fi) * 0.15 * yy;
    float w = size * (1.0 - yy / h);
    m = max(m, (1.0 - smoothstep(w * 0.6, w, abs(uv.x - x))) * step(0.0, yy) * step(yy, h));
}
core = m;
halo = 0.0;
tone = 1.0 - m * 0.5;
""", 0.0, ('#4a1060', '#000000')),
        ("sombra_fendas_vazio", "Fendas do vazio", "Rachaduras escuras com brilho roxo.", """
vec2 v = voronoi(uv * 3.5);
float d = length(uv);
float crack = (1.0 - smoothstep(0.0, size * 0.3, v.y)) * (1.0 - smoothstep(spread * 0.6, spread, d));
core = crack;
halo = crack * 0.6 * (0.7 + 0.3 * sin(t * 3.0));
tone = crack;
""", 0.0, ('#d080ff', '#300050'), {'blend': 'add'}),
        ("sombra_chama_negra", "Chama negra", "Chama escura de energia maldita.", """
vec2 q = uv; q.y -= 0.2;
float n = fbm(vec2(q.x * 4.0, q.y * 3.0 + t * 2.5));
float shape = length(q * vec2(1.0 / (spread * 0.6), 1.0 / 0.85)) - clamp(-q.y, -1.0, 1.0) * 0.5;
core = 1.0 - smoothstep(0.5, 0.9, shape + (n - 0.5) * 0.8);
tone = n;
""", 0.0, ('#2a0838', '#000000')),
        ("sombra_espinhos", "Espinhos de sombra", "Pontas escuras brotando do chão.", """
float x = uv.x * 4.0; float cell = floor(x); float f = fract(x) - 0.5;
float r = hash11(cell + 1.0);
float h = (0.5 + r * 0.9) * spread * smoothstep(r * 0.3, r * 0.3 + 0.2, p) * (1.0 - smoothstep(0.7, 1.0, p));
float y = 0.9 - uv.y;
core = step(0.0, y) * step(y, h) * step(abs(f + (y / max(h, 0.001)) * 0.2 * (r - 0.5)), (1.0 - y / max(h, 0.001)) * 0.4);
tone = 1.0 - y;
""", 0.9, ('#3a0a40', '#000000')),
        ("sombra_corrupcao", "Corrupção", "Mancha escura se espalhando com veias.", """
float n = fbm(uv * 3.0);
float d = length(uv);
float front = spread * (1.0 - pow(1.0 - p, 2.0));
float m = 1.0 - smoothstep(front - 0.1, front, d + (n - 0.5) * 0.6);
float veins = (1.0 - smoothstep(0.0, 0.04, abs(fbm(uv * 6.0) - 0.5))) * m;
core = m * (1.0 - smoothstep(0.8, 1.0, p)) + veins * 0.0;
tone = veins;
""", 1.2, ('#9a20c0', '#080010')),
        ("sombra_marca_maldita", "Marca maldita", "Sigilo escuro pulsando.", """
float d = length(uv); vec2 q = rot(t * 0.2) * uv;
float sig = starpoly(q, 7.0, 3.0, spread * 0.75, size * 0.2) + band(d, spread * 0.8, 0.02) + band(d, spread * 0.3, 0.015);
float pulse = 0.6 + 0.4 * sin(t * 4.0);
core = sig * pulse;
halo = soft(abs(d - spread * 0.8), 0.06) * pulse * 0.5;
tone = 1.0 - d;
""", 0.0, ('#ff3060', '#400010'), {'blend': 'add'}),
        ("sombra_pesadelo", "Névoa de pesadelo", "Névoa roxa com olhos piscando.", """
float n = fbm(uv * 2.0 + vec2(t * 0.2, -t * 0.1));
core = smoothstep(0.35, 0.75, n) * 0.8;
vec2 cell = floor(uv * 3.0); vec2 f = fract(uv * 3.0) - 0.5;
float r = hash21(cell);
float blink = step(0.2, abs(sin(t * (0.5 + r) + r * 10.0)));
float eye = (1.0 - smoothstep(0.08, 0.1, length(f * vec2(1.0, 2.6)))) * step(0.6, r) * blink;
core = max(core, eye);
tone = 1.0 - eye;
""", 0.0, ('#ff2040', '#1a0828')),
        ("sombra_olho", "Olho do abismo", "Um olho que abre no vazio.", """
float open_ = smoothstep(0.0, 0.4, p) * (1.0 - smoothstep(0.8, 1.0, p));
vec2 q = uv * vec2(1.0, 1.0 / max(open_ * 0.45, 0.01));
float lid = 1.0 - smoothstep(0.75, 0.8, length(q * vec2(0.85, 1.0)));
float iris = 1.0 - smoothstep(0.2, 0.24, length(uv * vec2(1.0, 0.8)));
float pupil = 1.0 - smoothstep(0.05, 0.07, length(uv * vec2(2.5, 0.8)));
core = lid * (0.25 + iris * 0.75) * (1.0 - pupil);
halo = soft(abs(length(q * vec2(0.85, 1.0)) - 0.78), 0.05) * open_ * 0.5;
tone = iris;
""", 1.4, ('#ff4030', '#200008'), {'blend': 'add'}),
    ]
    return simple("Sombra", items, [U("size", 0.05, 0.5, 0.18, "Espessura"), U("spread", 0.3, 1.5, 0.9, "Alcance")], blend_default='mix')

FAMILIES = [vortex, circles, shields, heal, ice, smoke, water, shadow]
