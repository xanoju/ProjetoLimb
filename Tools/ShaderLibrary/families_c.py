# Famílias 18–25: luz, terra, glitch, vento, veneno, fogo, cósmico, quadros de golpe.
from shaderlib_core import shader, F, U, COUNT
from families_b import simple

# ---------------------------------------------------------------- 18. Luz e sagrado
def light():
    items = [
        ("luz_raios_divinos", "Raios divinos", "Feixes de luz descendo do alto.", """
vec2 dq = uv - vec2(0.0, -1.4); float a = atan(dq.x, dq.y);
float rays = 0.0;
for (int i = 0; i < 3; i++) { float fi = float(i); rays += pow(abs(sin(a * (6.0 + fi * 5.0) + t * (0.3 + fi * 0.2) + fi)), 10.0) * 0.5; }
float fall = 1.0 - smoothstep(0.4, 2.4, length(dq));
core = rays * fall * step(abs(a), spread * 0.6);
halo = fall * 0.3 * step(abs(a), spread * 0.6);
tone = fall;
""", 0.0, ('#fffff0', '#ffd860')),
        ("luz_aureola_grande", "Halo de luz", "Disco de luz atrás do personagem.", """
float d = length(uv);
float rays = pow(abs(sin(atan(uv.y, uv.x) * 12.0 + t * 0.5)), 20.0) * (1.0 - smoothstep(0.3, 0.95, d));
core = band(d, spread * 0.55, 0.02) + rays * 0.5;
halo = (1.0 - smoothstep(0.0, spread * 0.6, d)) * 0.5;
tone = 1.0 - d;
""", 0.0, ('#ffffff', '#ffe090')),
        ("luz_cruz_brilho", "Brilho em cruz", "Estrela de 4 pontas cintilando.", """
float tw = 0.8 + 0.2 * sin(t * 6.0);
float s = star4(uv, size * 6.0 * tw) + star4(rot(0.785) * uv, size * 3.0 * tw) * 0.5;
core = s;
halo = soft(length(uv), size * 1.5) * 0.6;
tone = 1.0 - length(uv);
""", 0.0, ('#ffffff', '#a0d0ff')),
        ("luz_reflexo_lente", "Reflexo de lente", "Círculos de reflexo alinhados.", """
vec2 src = vec2(sin(t * 0.3) * 0.5, -0.5);
float m = (1.0 - smoothstep(0.0, size * 2.0, length(uv - src))) * 1.5;
for (int i = 1; i < 6; i++) { float fi = float(i); vec2 c = src * (1.0 - fi * 0.45); float r = size * (0.6 + hash11(fi) * 1.4); m += band(length(uv - c), r, r * 0.3) * 0.4 + (1.0 - smoothstep(0.0, r, length(uv - c))) * 0.15; }
core = m;
halo = soft(length(uv - src), 0.3) * 0.5;
tone = 1.0 - length(uv - src);
""", 0.0, ('#ffffff', '#ff90c0')),
        ("luz_sol_raiado", "Sol raiado", "Disco brilhante com raios girando.", """
float d = length(uv); float a = atan(uv.y, uv.x) + t * 0.4;
float disk = 1.0 - smoothstep(size * 3.0, size * 3.4, d);
float rays = pow(abs(sin(a * 8.0)), 6.0) * (1.0 - smoothstep(size * 3.0, spread, d)) * step(size * 3.0, d);
core = disk + rays * 0.7;
halo = soft(d, 0.3) * 0.5;
tone = 1.0 - d;
""", 0.0, ('#fffff0', '#ffa020')),
        ("luz_pilar_divino", "Pilar divino", "Coluna de luz que desce e explode.", """
float drop_ = smoothstep(0.0, 0.25, p);
float w = size * 2.5 * (0.3 + drop_) * (1.0 - smoothstep(0.7, 1.0, p));
float col_ = (1.0 - smoothstep(w * 0.5, w, abs(uv.x))) * step(uv.y, mix(-1.0, 1.0, drop_));
float base_ = (1.0 - smoothstep(0.0, 0.4, length((uv - vec2(0.0, 0.9)) * vec2(1.0, 3.0)))) * smoothstep(0.2, 0.3, p) * (1.0 - p);
core = col_ + base_;
halo = soft(abs(uv.x), w) * step(uv.y, 1.0) * 0.4 * (1.0 - p);
tone = 1.0 - abs(uv.x) * 3.0;
""", 0.9, ('#ffffff', '#ffe070')),
        ("luz_reluz", "Reluzir", "Brilho que varre na diagonal (lâmina, moeda).", """
float x = uv.x + uv.y * 0.6 - mix(-1.8, 1.8, p);
float sheen = 1.0 - smoothstep(0.0, size * 2.0, abs(x));
core = sheen * (1.0 - smoothstep(spread, spread + 0.1, length(uv))) + star4(uv - vec2(mix(-0.8, 0.8, p), mix(-0.4, 0.4, p)), size * 4.0) * (1.0 - abs(p - 0.5) * 2.0);
halo = sheen * 0.3;
tone = sheen;
""", 0.5, ('#ffffff', '#ffe0a0')),
        ("luz_estrelas_cintilando", "Estrelas cintilando", "Várias estrelinhas de 4 pontas piscando.", """
for (int i = 0; i < 9; i++) {
    float fi = float(i);
    vec2 pos = (vec2(hash11(fi * 1.3), hash11(fi * 2.9 + 1.0)) - 0.5) * spread * 1.8;
    float tw = pow(max(0.0, sin(t * (1.5 + hash11(fi) * 2.0) + fi * 2.0)), 4.0);
    core += star4(uv - pos, size * 4.0 * tw);
    halo += soft(length(uv - pos), size * 0.6) * tw * 0.2;
}
tone = 0.7;
""", 0.0, ('#ffffff', '#ffd0ff')),
    ]
    return simple("Luz", items, [U("size", 0.01, 0.2, 0.05, "Tamanho"), U("spread", 0.3, 1.5, 0.9, "Alcance")])

# ---------------------------------------------------------------- 19. Terra e rocha
def earth():
    items = [
        ("terra_rachaduras", "Rachaduras no chão", "Trincas saindo do ponto de impacto.", """
vec2 q = (uv - vec2(0.0, 0.7)) * vec2(1.0, 2.2);
float d = length(q); float a = atan(q.y, q.x);
float cell = floor(a / TAU * count); float r = hash11(cell);
float ca = (cell + 0.5) / count * TAU + (vnoise(vec2(d * 8.0, cell)) - 0.5) * 0.25;
float ang_d = abs(sin(a - ca)) * d;
float len = spread * (0.5 + r * 0.5) * smoothstep(0.0, 0.3, p);
float crack = (1.0 - smoothstep(size * 0.05, size * 0.15, ang_d)) * step(d, len);
core = crack * (1.0 - smoothstep(0.7, 1.0, p));
halo = crack * 0.5 * (1.0 - p);
tone = 1.0 - d / max(len, 0.01);
""", 1.0, ('#ffd080', '#ff5010')),
        ("terra_estilhacos_rocha", "Estilhaços de rocha", "Pedras voando a partir do impacto.", """
for (int i = 0; i < 40; i++) {
    if (float(i) >= count) { break; }
    float fi = float(i); float r1 = hash11(fi * 1.1); float r2 = hash11(fi * 3.3 + 1.0); float r3 = hash11(fi * 5.7 + 2.0);
    float ang = mix(-2.8, -0.35, r1);
    vec2 pos = vec2(0.0, 0.8) + vec2(cos(ang), sin(ang)) * spread * (0.6 + r2) * p + vec2(0.0, 1.8 * p * p);
    vec2 lq = rot(p * 10.0 * (r3 - 0.5)) * (uv - pos);
    float sz = size * (0.5 + r3);
    core += 1.0 - smoothstep(sz * 0.9, sz, polyd(lq, 5.0));
}
core = clamp(core, 0.0, 1.0) * (1.0 - smoothstep(0.75, 1.0, p));
tone = 0.4;
""", 1.0, ('#b0a090', '#4a4038'), {'blend': 'mix'}),
        ("terra_fissura", "Fissura de lava", "Linha de fenda brilhante pulsando.", """
float y = (fbm(vec2(uv.x * 3.0, 1.0)) - 0.5) * 0.4 + 0.5;
float d = abs(uv.y - y);
float pulse = 0.7 + 0.3 * sin(t * 3.0 + uv.x * 4.0);
core = (1.0 - smoothstep(size * 0.1, size * 0.3, d)) * pulse;
halo = soft(d, size * 0.6) * pulse * 0.6;
tone = 1.0 - d * 8.0;
""", 0.0, ('#ffe060', '#ff2000')),
        ("terra_cratera", "Cratera", "Anel de terra subindo no impacto.", """
vec2 q = (uv - vec2(0.0, 0.7)) * vec2(1.0, 3.0);
float d = length(q); float a = atan(q.y, q.x);
float r = spread * (1.0 - pow(1.0 - p, 3.0));
float lump = vnoise(vec2(a * 6.0, 1.0)) * 0.15;
core = (1.0 - smoothstep(size * 0.5, size * 1.2, abs(d - r) - lump)) * step(q.y, 0.05) * (1.0 - smoothstep(0.6, 1.0, p));
tone = vnoise(uv * 10.0);
""", 0.9, ('#a08060', '#3a2a1a'), {'blend': 'mix'}),
        ("terra_areia", "Rajada de areia", "Areia jogada em leque para cima.", """
for (int i = 0; i < 60; i++) {
    float fi = float(i); float r1 = hash11(fi * 1.7); float r2 = hash11(fi * 4.1 + 2.0);
    float ang = mix(-2.2, -0.9, r1);
    vec2 pos = vec2(0.0, 0.85) + vec2(cos(ang), sin(ang)) * spread * (0.4 + r2) * (1.0 - pow(1.0 - p, 2.0)) + vec2(0.0, 0.8 * p * p);
    core += 1.0 - smoothstep(size * 0.08, size * 0.18, length(uv - pos));
}
core = clamp(core, 0.0, 1.0) * (1.0 - smoothstep(0.6, 1.0, p));
tone = 0.6;
""", 0.9, ('#f0d8a0', '#a08050'), {'blend': 'mix'}),
        ("terra_pilar_pedra", "Pilar de pedra", "Coluna de pedra brotando do chão.", """
float rise_ = smoothstep(0.0, 0.25, p) * (1.0 - smoothstep(0.8, 1.0, p));
float top = mix(1.0, 1.0 - spread * 1.6, rise_);
float w = size * 1.5;
float tex = fbm(uv * vec2(6.0, 3.0) + 2.0);
float m = step(abs(uv.x), w * (1.0 - (uv.y - top) * 0.0) + (tex - 0.5) * 0.05) * step(top + abs(uv.x) * 0.6, uv.y);
core = m;
tone = tex;
""", 1.0, ('#a89888', '#3a3028'), {'blend': 'mix'}),
        ("terra_arco_detritos", "Arco de detritos", "Pedrinhas descrevendo um arco de lado.", """
for (int i = 0; i < 30; i++) {
    float fi = float(i); float r1 = hash11(fi * 2.1); float r2 = hash11(fi * 6.3);
    float u = p * (0.7 + r1 * 0.5) - r2 * 0.2;
    vec2 pos = vec2(-0.8 + u * 1.8 * spread, 0.6 - sin(clamp(u, 0.0, 1.0) * PI) * 0.9 + (r2 - 0.5) * 0.2);
    core += (1.0 - smoothstep(size * 0.3, size * 0.5, polyd(uv - pos, 4.0))) * step(0.0, u) * step(u, 1.0);
}
core = clamp(core, 0.0, 1.0) * (1.0 - smoothstep(0.8, 1.0, p));
tone = 0.5;
""", 1.0, ('#c0a888', '#5a4a3a'), {'blend': 'mix'}),
        ("terra_veios_magma", "Veios de magma", "Rocha escura com veios incandescentes.", """
vec2 v = voronoi(uv * 3.0 + vec2(0.0, t * 0.05));
float vein = 1.0 - smoothstep(0.0, size * 0.3, v.y);
float pulse = 0.6 + 0.4 * sin(t * 2.0 + v.x * 6.0);
core = vein * pulse * (1.0 - smoothstep(spread * 0.7, spread, length(uv)));
halo = core * 0.5;
tone = vein;
""", 0.0, ('#ffd040', '#ff1000')),
    ]
    return simple("Terra", items, [COUNT("count", 3, 40, 12, "Quantidade"), U("size", 0.02, 0.3, 0.08, "Tamanho"), U("spread", 0.3, 1.5, 0.9, "Alcance")])

# ---------------------------------------------------------------- 20. Glitch e tecnologia
def tech():
    items = [
        ("tech_glitch_fatias", "Glitch em fatias", "Faixas horizontais deslocadas e piscando.", """
float row = floor(uv.y * 14.0);
float r = hash11(row + floor(t * 12.0));
float shift = (r - 0.5) * amount * step(0.7, r);
vec2 q = uv + vec2(shift, 0.0);
float shape = 1.0 - smoothstep(0.55, 0.57, max(abs(q.x), abs(q.y) * 0.8));
float rgb = step(0.85, hash11(row * 3.0 + floor(t * 20.0)));
core = shape * (0.4 + 0.6 * step(0.5, fract(q.y * 40.0))) + rgb * shape * 0.5;
tone = r;
""", 0.0, ('#ff2a6a', '#20e0ff')),
        ("tech_holograma", "Holograma", "Projeção holográfica com linhas de varredura.", """
float d = length(uv * vec2(1.0, 0.7));
float cone = (1.0 - smoothstep(0.3, 0.6, abs(uv.x) - (uv.y + 0.9) * 0.3)) * step(uv.y, 0.85);
float scan = 0.6 + 0.4 * step(0.5, fract(uv.y * 30.0 - t * 2.0));
float flick = 0.85 + 0.15 * step(0.9, hash11(floor(t * 15.0)));
core = cone * scan * flick * 0.5 + band(length((uv - vec2(0.0, 0.85)) * vec2(1.0, 4.0)), 0.5, 0.05);
halo = cone * 0.3;
tone = scan;
""", 0.0, ('#c0ffff', '#2080ff')),
        ("tech_quadrados_digitais", "Quadrados digitais", "Grade de quadrados acendendo ao acaso.", """
vec2 cell = floor(uv * cells); vec2 f = fract(uv * cells);
float r = hash21(cell + floor(t * 4.0 + hash21(cell) * 4.0));
float on = step(1.0 - amount * 0.5, r) * (1.0 - smoothstep(0.5, 1.0, length(uv)));
core = on * (1.0 - smoothstep(0.38, 0.45, max(abs(f.x - 0.5), abs(f.y - 0.5))));
halo = on * 0.3;
tone = r;
""", 0.0, ('#ffffff', '#20ff90')),
        ("tech_chuva_dados", "Chuva de dados", "Colunas de caracteres caindo.", """
float colx = floor(uv.x * cells); float r = hash11(colx);
float y = uv.y * cells * 0.5 + t * (2.0 + r * 4.0);
float cellY = floor(y);
vec2 f = fract(vec2(uv.x * cells, y));
float glyph = step(0.5, hash21(vec2(colx, cellY) + floor(f * 3.0) * 0.1)) * step(0.15, f.x) * step(f.x, 0.85) * step(0.15, f.y) * step(f.y, 0.85);
float trail = fract(-y * 0.1 + r);
core = glyph * pow(trail, 3.0) * step(0.3, r);
halo = core * 0.3;
tone = trail;
""", 0.0, ('#d0ffd0', '#10a040')),
        ("tech_grade_cyber", "Grade cibernética", "Chão de grade em perspectiva correndo.", """
float horizon = -0.1;
float y = uv.y - horizon;
float z = 1.0 / max(y, 0.02);
vec2 g = vec2(uv.x * z, z + t * 2.0);
vec2 l = abs(fract(g * cells * 0.1) - 0.5);
float line = (1.0 - smoothstep(0.0, 0.04 * z * 0.3, min(l.x, l.y))) * step(0.0, y);
core = line * smoothstep(0.0, 0.5, y);
halo = (1.0 - smoothstep(0.0, 0.1, abs(y))) * 0.6;
tone = y;
""", 0.0, ('#ff60ff', '#4020ff')),
        ("tech_trava_mira", "Trava de mira", "Cantoneiras fechando sobre o alvo.", """
float s = mix(0.95, 0.45, smoothstep(0.0, 0.5, p));
vec2 q = abs(uv) - vec2(s);
float corner = (1.0 - smoothstep(0.0, 0.02, abs(max(q.x, q.y)))) * step(max(abs(uv.x), abs(uv.y)) - min(abs(uv.x), abs(uv.y)), s) * step(s * 0.6, min(abs(uv.x), abs(uv.y)));
float blink = step(0.5, fract(p * 8.0)) * step(0.5, p);
float dot_ = 1.0 - smoothstep(0.02, 0.04, length(uv));
core = corner * (1.0 - blink * 0.6) + dot_ * step(0.5, p);
halo = corner * 0.4;
tone = p;
""", 0.8, ('#ff4040', '#ffa040')),
        ("tech_dissolver_pixels", "Dissolver em pixels", "Disco que se desfaz em blocos.", """
vec2 cell = floor(uv * cells * 2.0);
float r = hash21(cell);
float d = length((cell + 0.5) / (cells * 2.0));
float alive = step(p * 1.2, r + (1.0 - d) * 0.3);
core = (1.0 - smoothstep(0.6, 0.62, d)) * alive;
halo = core * 0.3;
tone = r;
""", 1.0, ('#ffffff', '#40c0ff')),
        ("tech_ruido_erro", "Ruído de erro", "Blocos de ruído e cor saturada.", """
vec2 block = floor(uv * vec2(6.0, 12.0) + floor(t * 10.0));
float r = hash21(block);
vec2 cell = floor(uv * 60.0);
float n = hash21(cell + floor(t * 30.0));
core = step(1.0 - amount, r) * n * (1.0 - smoothstep(0.7, 1.0, length(uv)));
tone = step(0.5, hash21(block + 7.0));
""", 0.0, ('#ff0060', '#00ffd0')),
    ]
    return simple("Glitch e tecnologia", items, [U("amount", 0.0, 1.0, 0.5, "Intensidade do glitch"), U("cells", 2.0, 30.0, 10.0, "Densidade da grade")])

# ---------------------------------------------------------------- 21. Vento
def wind():
    items = [
        ("vento_tornado", "Tornado", "Funil girando com listras.", """
float y = uv.y + 1.0;
float w = mix(0.08, 0.7, 1.0 - y * 0.5) * spread;
float inside = 1.0 - smoothstep(w * 0.8, w, abs(uv.x + sin(uv.y * 3.0 + t * 2.0) * 0.08));
float stripes = sin(uv.x / max(w, 0.01) * 3.0 + uv.y * 10.0 - t * 12.0) * 0.5 + 0.5;
core = inside * smoothstep(0.4, 0.9, stripes) * step(abs(uv.y), 0.95);
halo = inside * 0.25;
tone = stripes;
""", 0.0, ('#f0f8ff', '#8090a0')),
        ("vento_rajadas", "Rajadas de vento", "Linhas curvas de vento passando.", """
float m = 0.0;
for (int i = 0; i < 6; i++) {
    float fi = float(i); float r = hash11(fi * 3.3);
    float y0 = (r - 0.5) * 1.4;
    float x = fract(t * (0.4 + r * 0.4) + r) * 3.0 - 1.5;
    float yy = y0 + sin((uv.x - x) * 4.0) * 0.06;
    float vis = smoothstep(x - 0.9, x - 0.2, uv.x) * (1.0 - smoothstep(x, x + 0.05, uv.x));
    m += (1.0 - smoothstep(size * 0.1, size * 0.2, abs(uv.y - yy))) * vis;
}
core = m;
halo = m * 0.3;
tone = 0.6;
""", 0.0, ('#ffffff', '#a0e0ff')),
        ("vento_folhas", "Vento com folhas", "Folhas voando de lado.", """
for (int i = 0; i < 16; i++) {
    float fi = float(i); float r1 = hash11(fi * 1.3); float r2 = hash11(fi * 4.7);
    vec2 pos = vec2(fract(t * 0.3 * (0.6 + r2) + r1) * 2.8 - 1.4, (r1 - 0.5) * 1.6 + sin(t * 3.0 + fi) * 0.1);
    vec2 lq = rot(t * 4.0 + fi) * (uv - pos); lq.x *= 2.2;
    core += 1.0 - smoothstep(size * 0.3, size * 0.4, length(lq));
}
tone = 0.4;
""", 0.0, ('#a0e060', '#407020'), {'blend': 'mix'}),
        ("vento_ciclone", "Anel de ciclone", "Anel de vento girando em volta.", """
float d = length(uv * vec2(1.0, 2.2)); float a = atan(uv.y * 2.2, uv.x);
float n = fbm(vec2(a * 3.0 - t * 4.0, d * 4.0));
float r = spread * 0.7;
core = (1.0 - smoothstep(size * 0.3, size, abs(d - r) + (n - 0.5) * 0.2)) * smoothstep(0.3, 0.7, n);
halo = soft(abs(d - r), size) * 0.3;
tone = n;
""", 0.0, ('#ffffff', '#80c0e0')),
        ("vento_corte_ar", "Corte de ar", "Lâmina de vento fina e transparente.", """
vec2 q = rot(-0.3) * uv;
float r = 0.9;
vec2 c = vec2(0.0, r * 0.8); vec2 rr = q - c;
float ang = atan(rr.x, -rr.y); float u = ang / 1.4 * 0.5 + 0.5;
float head = p * 1.7; float vis = smoothstep(head - 1.0, head - 0.6, u) * step(u, head) * step(0.0, u) * step(u, 1.0);
float d = abs(length(rr) - r);
float w = size * 0.6 * sin(clamp(u, 0.0, 1.0) * PI);
core = (1.0 - smoothstep(w * 0.2, w, d)) * vis * 0.7 + band(d, w, 0.01) * vis * 0.5;
halo = soft(d, w) * vis * 0.2;
tone = 1.0 - d * 10.0;
""", 0.35, ('#ffffff', '#c0f0ff')),
        ("vento_onda_pressao", "Onda de pressão", "Faixas de distorção indo para o lado.", """
float x = uv.x - mix(-1.3, 1.3, p);
float m = 0.0;
for (int i = 0; i < 3; i++) { float fi = float(i); m += band(x + fi * 0.15, 0.0, size * 0.15) * (1.0 - fi * 0.3) * (1.0 - smoothstep(0.6 - abs(uv.y) * 0.3, 0.9, abs(uv.y) + abs(x) * 0.2)); }
core = m * (1.0 - smoothstep(0.7, 1.0, p));
halo = core * 0.3;
tone = 0.5;
""", 0.6, ('#ffffff', '#b0d0ff')),
        ("vento_redemoinhos", "Redemoinhos", "Cachinhos de vento em espiral.", """
float m = 0.0;
for (int i = 0; i < 5; i++) {
    float fi = float(i); vec2 c = (vec2(hash11(fi), hash11(fi + 7.0)) - 0.5) * 1.4;
    vec2 q = uv - c; float d = length(q); float a = atan(q.y, q.x) + t * 3.0;
    float sp_ = abs(fract(a / TAU + d * 4.0) - 0.5);
    m += (1.0 - smoothstep(0.03, 0.08, sp_)) * (1.0 - smoothstep(size, size * 1.2, d)) * smoothstep(0.02, 0.06, d);
}
core = m;
tone = 0.6;
""", 0.0, ('#ffffff', '#90c8e0')),
        ("vento_brisa", "Brisa", "Fluxo suave de ar com partículas.", """
float n = fbm(vec2(uv.x * 2.0 - t * 1.2, uv.y * 5.0));
float streak = smoothstep(0.55, 0.75, n) * 0.5;
float dust = step(0.993, hash21(floor(vec2(uv.x * 50.0 - t * 30.0, uv.y * 50.0))));
core = streak + dust;
tone = n;
""", 0.0, ('#ffffff', '#c0d8e8')),
    ]
    return simple("Vento", items, [U("size", 0.05, 0.6, 0.25, "Tamanho"), U("spread", 0.3, 1.5, 0.9, "Alcance")])

# ---------------------------------------------------------------- 22. Veneno e ácido
def poison():
    items = [
        ("veneno_borbulhando", "Poça borbulhando", "Poça com bolhas estourando.", """
vec2 q = (uv - vec2(0.0, 0.75)) * vec2(1.0, 3.0);
float pool = 1.0 - smoothstep(spread * 0.75, spread * 0.8, length(q) + (vnoise(uv * 5.0 + t) - 0.5) * 0.1);
float m = pool * 0.7;
for (int i = 0; i < 10; i++) {
    float fi = float(i); float r = hash11(fi * 3.7);
    float lt = fract(t * (0.4 + r * 0.4) + r);
    vec2 pos = vec2((r - 0.5) * spread * 1.4, 0.75 - lt * 0.5);
    float sz = size * (0.5 + hash11(fi + 2.0)) * (0.5 + lt);
    m += band(length(uv - pos), sz, sz * 0.25) * (1.0 - lt);
}
core = m;
halo = pool * 0.3;
tone = 1.0 - pool * 0.5;
""", 0.0, ('#c0ff40', '#307010')),
        ("veneno_gotejar_acido", "Ácido pingando", "Gotas de ácido caindo e respingando.", """
float m = 0.0;
for (int i = 0; i < 8; i++) {
    float fi = float(i); float r = hash11(fi * 5.3);
    float x = (r - 0.5) * spread * 1.6;
    float lt = fract(t * 0.6 + r);
    float y = -1.0 + lt * 1.9;
    vec2 lq = uv - vec2(x, y); lq.y *= 0.6;
    m += 1.0 - smoothstep(size * 0.25, size * 0.35, length(lq));
    float sp_ = smoothstep(0.85, 0.9, lt) * (1.0 - smoothstep(0.9, 1.0, lt));
    m += band(length((uv - vec2(x, 0.9)) * vec2(1.0, 3.0)), (lt - 0.85) * 3.0 * size * 2.0, 0.03) * sp_ * 3.0;
}
core = m;
halo = m * 0.3;
tone = 0.7;
""", 0.0, ('#e0ff60', '#60a000')),
        ("veneno_nuvem_toxica", "Nuvem tóxica", "Nuvem verde densa e lenta.", """
float n = fbm(uv * 2.0 + vec2(t * 0.2, -t * 0.15));
float n2 = fbm(uv * 4.0 - t * 0.1 + 5.0);
float d = length(uv);
core = smoothstep(0.35, 0.7, n * 0.7 + n2 * 0.4) * (1.0 - smoothstep(spread * 0.6, spread, d));
tone = n2;
""", 0.0, ('#b0e040', '#2a4a10'), {'blend': 'mix'}),
        ("veneno_corrosao", "Corrosão", "Borda brilhante de ácido corroendo.", """
float n = fbm(uv * 3.0);
float front = (1.0 - pow(1.0 - p, 2.0)) * 1.1;
float d = length(uv) + (n - 0.5) * 0.5;
float edge = band(d, front, size * 0.3);
float eaten = 1.0 - smoothstep(front - 0.02, front, d);
core = edge * 1.5 + eaten * 0.2;
halo = edge * 0.5;
tone = edge;
""", 1.0, ('#f0ff80', '#408000')),
        ("veneno_esporos", "Esporos", "Esporos flutuando em volta.", """
for (int i = 0; i < 30; i++) {
    float fi = float(i); float r1 = hash11(fi * 2.3); float r2 = hash11(fi * 7.1);
    vec2 pos = (vec2(r1, r2) - 0.5) * spread * 2.0 + vec2(sin(t * 0.7 + fi), cos(t * 0.5 + fi * 1.3)) * 0.1;
    float sz = size * 0.3 * (0.5 + hash11(fi + 3.0));
    core += 1.0 - smoothstep(sz * 0.3, sz, length(uv - pos));
    halo += soft(length(uv - pos), sz) * 0.1;
}
tone = 0.6;
""", 0.0, ('#ffe080', '#a0c020')),
        ("veneno_gosma", "Gosma", "Bolha de gosma que estoura em respingos.", """
float d = length(uv * vec2(1.0, 1.2));
float n = vnoise(vec2(atan(uv.y, uv.x) * 3.0, p * 3.0));
float r = spread * 0.5 * (0.3 + smoothstep(0.0, 0.3, p)) * (1.0 - smoothstep(0.5, 1.0, p)) ;
float blob = 1.0 - smoothstep(r * 0.9, r, d + (n - 0.5) * 0.1);
float drops = 0.0;
for (int i = 0; i < 10; i++) { float fi = float(i); float ang = fi / 10.0 * TAU; vec2 pos = vec2(cos(ang), sin(ang)) * spread * smoothstep(0.4, 1.0, p) + vec2(0.0, p * p * 0.6); drops += (1.0 - smoothstep(size * 0.2, size * 0.3, length(uv - pos))) * step(0.4, p) * (1.0 - smoothstep(0.85, 1.0, p)); }
core = blob + drops;
halo = blob * 0.2;
tone = 1.0 - d;
""", 1.0, ('#d0ff60', '#40a010')),
        ("veneno_anel", "Anel venenoso", "Anel de veneno com bolhas girando.", """
float d = length(uv); float a = atan(uv.y, uv.x) + t;
float r = spread * 0.7;
float ring_m = band(d, r, size * 0.3 + (vnoise(vec2(a * 4.0, t)) - 0.5) * 0.05);
float bub = band(length(vec2(fract(a / TAU * 10.0) - 0.5, (d - r) * 6.0)), 0.25, 0.08) * (1.0 - smoothstep(0.1, 0.3, abs(d - r)));
core = ring_m + bub;
halo = soft(abs(d - r), size * 0.4) * 0.4;
tone = ring_m;
""", 0.0, ('#c0ff40', '#6a0090')),
        ("veneno_miasma", "Miasma", "Névoa roxa e verde rodopiando.", """
vec2 q = rot(t * 0.2) * uv;
float n = fbm(q * 2.5 + vec2(sin(t * 0.3), cos(t * 0.2)));
float n2 = fbm(q * 3.5 - 3.0);
core = smoothstep(0.4, 0.75, n) * (1.0 - smoothstep(spread * 0.5, spread, length(uv)));
tone = n2;
""", 0.0, ('#80ff40', '#600080'), {'blend': 'mix'}),
    ]
    return simple("Veneno", items, [U("size", 0.03, 0.3, 0.1, "Tamanho"), U("spread", 0.3, 1.5, 0.9, "Alcance")])

# ---------------------------------------------------------------- 23. Fogo
def fire():
    flame = """
vec2 q = uv; {pre}
float n = fbm(vec2(q.x * scale, q.y * scale + t * 3.0));
float n2 = fbm(vec2(q.x * scale * 2.0, q.y * scale * 2.0 + t * 5.0));
float f = {mask};
f = f + (n * 0.6 + n2 * 0.4 - 0.5) * turbulence;
core = smoothstep(0.35, 0.65, f);
halo = smoothstep(0.1, 0.5, f) * 0.5;
tone = smoothstep(0.4, 1.0, f);
"""
    def fl(pre, mask):
        return flame.format(pre=pre, mask=mask)
    items = [
        ("fogo_chama", "Chama", "Chama clássica subindo do chão.", fl("q.y -= 0.6;", "(1.0 - length(q * vec2(1.0 / 0.35, 1.0 / 0.9)) - min(q.y, 0.0) * 0.6)"), 0.0, ('#fff0a0', '#ff3000')),
        ("fogo_pilar", "Pilar de fogo", "Coluna alta de fogo.", fl("", "(1.0 - abs(q.x) / 0.3) * smoothstep(1.0, 0.6, q.y) * 1.2 - 0.2"), 0.0, ('#ffe080', '#ff2000')),
        ("fogo_anel", "Anel de fogo", "Círculo de chamas em volta.", fl("float d_ = length(uv); float a_ = atan(uv.y, uv.x); q = vec2(a_ * 2.0, 0.75 - d_);", "(1.0 - abs(q.y) * 4.0)"), 0.0, ('#ffe080', '#ff4000')),
        ("fogo_onda", "Onda de fogo", "Muralha de fogo varrendo de lado.", fl("q.x -= mix(-1.6, 1.6, fract(t * 0.25));", "(1.0 - abs(q.x) / 0.35) * smoothstep(-1.0, 0.8, q.y) * 1.3 - 0.3"), 0.0, ('#fff0a0', '#ff2000')),
        ("fogo_azul", "Fogo azul", "Chama azulada e quente.", fl("q.y -= 0.6;", "(1.0 - length(q * vec2(1.0 / 0.3, 1.0 / 0.95)) - min(q.y, 0.0) * 0.6)"), 0.0, ('#e0ffff', '#2050ff')),
        ("fogo_brasas_espiral", "Espiral de brasas", "Brasas girando em espiral para cima.", """
for (int i = 0; i < 40; i++) {
    float fi = float(i);
    float lt = fract(t * 0.25 + fi / 40.0);
    float ang = lt * TAU * 2.0 + fi;
    vec2 pos = vec2(cos(ang) * 0.45 * (1.0 - lt * 0.5), 0.9 - lt * 1.8);
    float sz = 0.03 * (1.0 - lt) * (0.5 + hash11(fi));
    core += 1.0 - smoothstep(sz * 0.3, sz, length(uv - pos));
    halo += soft(length(uv - pos), sz) * 0.1;
}
tone = 0.6;
""", 0.0, ('#ffd060', '#ff3000')),
        ("fogo_inferno_chao", "Inferno no chão", "Chamas baixas cobrindo o chão.", fl("", "1.0 + (uv.y - 0.9) * 1.8"), 0.0, ('#ffe060', '#c01000')),
        ("fogo_tornado", "Tornado de fogo", "Funil de fogo girando.", fl("q.x += sin(q.y * 4.0 + t * 3.0) * 0.12; q.x /= mix(0.15, 0.6, (1.0 - q.y) * 0.5);", "(1.0 - abs(q.x)) * step(abs(q.y), 0.95)"), 0.0, ('#fff0a0', '#ff3000')),
    ]
    return simple("Fogo", items, [U("scale", 1.0, 10.0, 4.0, "Escala das chamas"), U("turbulence", 0.0, 1.5, 0.8, "Turbulência")])

# ---------------------------------------------------------------- 24. Cósmico
def cosmic():
    items = [
        ("cosmico_campo_estrelas", "Campo de estrelas", "Estrelas em camadas cintilando.", """
for (int i = 0; i < 3; i++) {
    float fi = float(i); float sc = 8.0 + fi * 10.0;
    vec2 g = uv * sc + vec2(t * (0.2 + fi * 0.2), 0.0);
    vec2 cell = floor(g); vec2 f = fract(g) - 0.5;
    vec2 o = (hash22(cell) - 0.5) * 0.7;
    float r = hash21(cell + fi);
    float tw = 0.5 + 0.5 * sin(t * 3.0 + r * 20.0);
    core += (1.0 - smoothstep(0.0, 0.08, length(f - o))) * step(0.7, r) * tw;
}
tone = 0.8;
""", 0.0, ('#ffffff', '#a0c0ff')),
        ("cosmico_nebulosa", "Nebulosa", "Nuvem colorida de gás espacial.", """
float n = fbm(uv * 2.0 + vec2(t * 0.05, 0.0));
float n2 = fbm(uv * 3.0 + n * 2.0);
core = smoothstep(0.4, 0.9, n2) * 0.8 * (1.0 - smoothstep(0.6, 1.0, length(uv)));
halo = n * 0.3 * (1.0 - smoothstep(0.5, 1.0, length(uv)));
tone = n;
""", 0.0, ('#ff80d0', '#4020c0')),
        ("cosmico_meteoro", "Meteoro", "Meteoro caindo na diagonal com rastro.", """
vec2 head = mix(vec2(-1.2, -1.2), vec2(0.3, 0.6), p);
vec2 dir = normalize(vec2(1.5, 1.8));
vec2 lq = uv - head; float along = dot(lq, dir); float across = dot(lq, vec2(-dir.y, dir.x));
float trail = step(along, 0.0) * (1.0 - smoothstep(0.0, size * (1.0 + along * 0.5), abs(across))) * (1.0 - smoothstep(0.0, 1.2, -along));
float rock = 1.0 - smoothstep(size * 0.8, size, length(lq));
float boom = (1.0 - smoothstep(0.0, 0.5, length(uv - vec2(0.3, 0.6)))) * smoothstep(0.92, 1.0, p);
core = trail * (1.0 - smoothstep(0.9, 1.0, p)) + rock + boom;
halo = trail * 0.5 + soft(length(lq), size * 2.0) * 0.5;
tone = 1.0 + along;
""", 0.9, ('#fff0a0', '#ff5010')),
        ("cosmico_cometa", "Cometa", "Cometa atravessando em laço.", """
float x = fract(t * 0.3) * 3.0 - 1.5;
vec2 head = vec2(x, sin(x * 2.0) * 0.3);
vec2 lq = uv - head;
float trail = step(lq.x, 0.0) * (1.0 - smoothstep(0.0, size * (1.0 - lq.x * 1.5), abs(lq.y - (sin(uv.x * 2.0) * 0.3 - head.y)))) * (1.0 - smoothstep(0.0, 1.2, -lq.x));
core = trail * 0.7 + (1.0 - smoothstep(size * 0.5, size, length(lq)));
halo = trail * 0.5;
tone = 1.0 + lq.x;
""", 0.0, ('#ffffff', '#40c0ff')),
        ("cosmico_constelacao", "Constelação", "Estrelas ligadas por linhas.", """
vec2 pts[6];
for (int i = 0; i < 6; i++) { float fi = float(i); pts[i] = (vec2(hash11(fi * 1.7), hash11(fi * 3.9 + 1.0)) - 0.5) * 1.6; }
float m = 0.0;
for (int i = 0; i < 6; i++) {
    float tw = 0.7 + 0.3 * sin(t * 2.0 + float(i));
    m += star4(uv - pts[i], size * 4.0 * tw);
    if (i < 5) { m += (1.0 - smoothstep(0.003, 0.008, seg(uv, pts[i], pts[i + 1]))) * 0.5; }
}
core = m;
halo = m * 0.3;
tone = 0.7;
""", 0.0, ('#ffffff', '#80a0ff')),
        ("cosmico_supernova", "Supernova", "Estrela que colapsa e explode em anel.", """
float d = length(uv);
float collapse = 1.0 - smoothstep(0.0, 0.3, p);
float bang = smoothstep(0.3, 0.35, p);
float rr = spread * smoothstep(0.3, 1.0, p);
float star_ = 1.0 - smoothstep(0.05 + 0.15 * collapse, 0.08 + 0.15 * collapse, d);
float shell = band(d, rr, 0.05 + 0.1 * fbm(uv * 4.0)) * bang * (1.0 - smoothstep(0.7, 1.0, p));
core = star_ * (1.0 - bang * 0.6) + shell + (1.0 - smoothstep(0.0, 0.6, d)) * bang * (1.0 - smoothstep(0.3, 0.6, p)) * 1.5;
halo = soft(d, 0.2) * 0.5 + shell * 0.5;
tone = 1.0 - d;
""", 1.5, ('#ffffff', '#ff40a0')),
        ("cosmico_planeta_anel", "Planeta com anel", "Planeta com anel inclinado.", """
vec2 q = rot(-0.3) * uv;
float d = length(q);
float planet = 1.0 - smoothstep(0.38, 0.4, d);
float shade = clamp(dot(normalize(vec3(q, sqrt(max(0.0, 0.16 - dot(q, q))))), normalize(vec3(-0.5, -0.5, 0.7))), 0.0, 1.0);
float rd = length(q * vec2(1.0, 3.5));
float ring_m = band(rd, 0.65, 0.1) * (step(0.0, q.y) + step(0.4, d) * step(q.y, 0.0));
float bands = 0.5 + 0.5 * sin(q.y * 30.0 + fbm(q * 4.0 + t * 0.1) * 3.0);
core = planet * (0.3 + shade * 0.7) * (0.7 + bands * 0.3) + ring_m * 0.8;
halo = soft(abs(d - 0.4), 0.05) * 0.3;
tone = shade;
""", 0.0, ('#ffe0b0', '#a05030')),
        ("cosmico_aurora", "Aurora", "Cortinas de aurora ondulando.", """
float m = 0.0; float edge = 0.0;
for (int i = 0; i < 3; i++) {
    float fi = float(i);
    float y = sin(uv.x * (1.5 + fi * 0.7) + t * (0.4 + fi * 0.15) + fi * 2.0) * 0.2 + 0.1 + fi * 0.15;
    float up = y - uv.y;
    float rays = 0.55 + 0.45 * sin(uv.x * 40.0 + fbm(vec2(uv.x * 3.0, t * 0.3 + fi)) * 6.0);
    float c = step(0.0, up) * exp(-up * (2.5 + fi)) * rays;
    m += c * 0.45;
    edge = max(edge, (1.0 - smoothstep(0.0, 0.03, abs(up))) * 0.6);
}
core = m + edge;
halo = m * 0.5;
tone = 1.0 - (m - edge) * 0.8;
""", 0.0, ('#a0ffd0', '#8040ff')),
    ]
    return simple("Cósmico", items, [U("size", 0.01, 0.2, 0.05, "Tamanho"), U("spread", 0.3, 1.5, 0.9, "Alcance")])

# ---------------------------------------------------------------- 25. Quadros de golpe
def hits():
    items = [
        ("golpe_clarao_anime", "Clarão de acerto", "Losango branco com riscos, acerto de anime.", """
float fl = 1.0 - smoothstep(0.0, 0.7, p);
float s = 1.0 - smoothstep(0.0, 0.03, abs(uv.x) * 0.25 + abs(uv.y) - size * 3.0 * (0.4 + p));
float lines_ = pow(abs(cos(atan(uv.y, uv.x) * 6.0)), 40.0) * (1.0 - smoothstep(0.2, spread, length(uv)));
core = (s + lines_) * fl;
halo = soft(length(uv), 0.2) * fl;
tone = 1.0 - length(uv);
""", 0.35, ('#ffffff', '#ffe060')),
        ("golpe_balao_quadrinhos", "Balão de impacto", "Estrela serrilhada com contorno, estilo HQ.", """
float a = atan(uv.y, uv.x);
float jag = 0.75 + 0.25 * abs(fract(a / TAU * 12.0 + hash11(floor(a / TAU * 12.0)) * 0.3) * 2.0 - 1.0);
float s_ = spread * 0.75 * smoothstep(0.0, 0.2, p) * (1.0 + 0.05 * sin(p * 40.0));
float d = length(uv) / max(jag, 0.01);
float fill = 1.0 - smoothstep(s_ - 0.01, s_, d);
float outline = band(d, s_, 0.03);
core = (fill * 0.6 + outline) * (1.0 - smoothstep(0.8, 1.0, p));
tone = fill - outline;
""", 0.6, ('#fff060', '#ff3020')),
        ("golpe_quadro_impacto", "Quadro de impacto", "Raios de alto contraste preto e branco.", """
float a = atan(uv.y, uv.x);
float r = hash11(floor(a / TAU * 60.0));
float rays = step(0.5, r) * smoothstep(0.1, 0.4, length(uv));
float on = step(p, 0.6);
core = rays * on;
tone = rays;
""", 0.4, ('#ffffff', '#000000'), {'blend': 'mix'}),
        ("golpe_estrela_rachada", "Estrela rachada", "Rachaduras de vidro saindo do acerto.", """
float d = length(uv); float a = atan(uv.y, uv.x);
float cell = floor(a / TAU * 9.0);
float ca = (cell + 0.5 + (hash11(cell) - 0.5) * 0.6) / 9.0 * TAU;
float crack = (1.0 - smoothstep(0.004, 0.012, abs(sin(a - ca)) * d)) * step(d, spread * (0.5 + hash11(cell) * 0.5)) * smoothstep(0.0, 0.15, p);
float rings_ = band(d, spread * 0.35, 0.008) * step(0.5, hash11(floor(a / TAU * 9.0 * 2.0)));
core = (crack + rings_ * smoothstep(0.1, 0.2, p)) * (1.0 - smoothstep(0.7, 1.0, p));
halo = (1.0 - smoothstep(0.0, 0.2, d)) * (1.0 - p);
tone = 1.0 - d;
""", 0.8, ('#ffffff', '#a0d0ff')),
        ("golpe_estrelas_tontura", "Estrelas de tontura", "Estrelinhas girando em volta da cabeça.", """
for (int i = 0; i < 5; i++) {
    float fi = float(i); float ang = t * 2.5 + fi / 5.0 * TAU;
    vec2 pos = vec2(cos(ang) * spread * 0.5, -0.55 + sin(ang) * spread * 0.12);
    float sz = size * (0.8 + 0.3 * sin(ang));
    vec2 lq = rot(t * 3.0) * (uv - pos);
    float st = 1.0 - smoothstep(sz * 0.95, sz, polyd(lq, 5.0) + abs(sin(atan(lq.x, -lq.y) * 2.5)) * sz * 0.4);
    core += st * (0.6 + 0.4 * step(0.0, sin(ang)));
}
tone = 0.7;
""", 0.0, ('#fff080', '#ffa000')),
        ("golpe_parada_impacto", "Clarão de hit-stop", "Clarão que toma tudo no instante do golpe.", """
float fl = 1.0 - smoothstep(0.0, 0.5, p);
float lines_ = step(0.9, hash11(floor(uv.y * 40.0) + floor(p * 20.0))) * fl;
core = fl * 0.8 + lines_;
halo = fl;
tone = 1.0 - p;
""", 0.25, ('#ffffff', '#ffe0c0')),
        ("golpe_contra_cruzado", "Contra-ataque cruzado", "Dois feixes em X cruzando com clarão.", """
vec2 q1 = rot(0.785) * uv; vec2 q2 = rot(-0.785) * uv;
float reach = smoothstep(0.0, 0.3, p) * spread * 1.4;
float w = size * (1.0 - smoothstep(0.4, 1.0, p));
float x1 = (1.0 - smoothstep(w * 0.3, w, abs(q1.y))) * step(abs(q1.x), reach);
float x2 = (1.0 - smoothstep(w * 0.3, w, abs(q2.y))) * step(abs(q2.x), reach);
core = x1 + x2 + (1.0 - smoothstep(0.0, 0.25, length(uv))) * (1.0 - smoothstep(0.2, 0.6, p));
halo = (soft(abs(q1.y), w) + soft(abs(q2.y), w)) * 0.3 * (1.0 - p);
tone = 1.0 - length(uv);
""", 0.5, ('#ffffff', '#ff3040')),
        ("golpe_critico", "Acerto crítico", "Estrela grande, anel e brilhos: golpe crítico.", """
float d = length(uv);
float big = star4(uv, size * 12.0 * smoothstep(0.0, 0.15, p) * (1.0 - smoothstep(0.5, 0.9, p)));
float rr = band(d, spread * (1.0 - pow(1.0 - p, 3.0)), 0.03) * (1.0 - p);
float sp_ = 0.0;
for (int i = 0; i < 8; i++) { float fi = float(i); float ang = fi / 8.0 * TAU + 0.3; vec2 pos = vec2(cos(ang), sin(ang)) * spread * 0.8 * (1.0 - pow(1.0 - p, 2.0)); sp_ += star4(uv - pos, size * 2.5 * (1.0 - p)); }
core = big + rr + sp_;
halo = soft(d, 0.2) * (1.0 - p);
tone = 1.0 - d;
""", 0.7, ('#ffffff', '#ff2a2a')),
    ]
    return simple("Golpe", items, [U("size", 0.02, 0.3, 0.08, "Tamanho"), U("spread", 0.3, 1.5, 0.9, "Alcance")])

FAMILIES = [light, earth, tech, wind, poison, fire, cosmic, hits]
