# Núcleo do gerador da biblioteca de efeitos: esqueleto do shader, funções GLSL comuns e utilitários.
import re

def F(x):
    """Float literal GLSL (sempre com ponto)."""
    s = repr(float(x))
    return s if ('.' in s or 'e' in s) else s + '.0'

def C(hexcolor, a=1.0):
    h = hexcolor.lstrip('#')
    r, g, b = (int(h[i:i + 2], 16) / 255 for i in (0, 2, 4))
    return f"vec4({F(round(r, 3))}, {F(round(g, 3))}, {F(round(b, 3))}, {F(a)})"

def U(name, lo, hi, default, label, step=0.01):
    return f"uniform float {name} : hint_range({F(lo)}, {F(hi)}, {F(step)}) = {F(default)}; // {label}"

def COUNT(name, lo, hi, default, label):
    return U(name, lo, hi, default, label, 1.0)

HELPERS = r"""
float hash11(float n) { n = fract(n * 0.1031); n *= n + 33.33; n *= n + n; return fract(n); }
float hash21(vec2 q) { q = mod(q, 512.0); vec3 p3 = fract(vec3(q.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.x + p3.y) * p3.z); }
vec2 hash22(vec2 q) { q = mod(q, 512.0); vec3 p3 = fract(vec3(q.xyx) * vec3(0.1031, 0.1030, 0.0973)); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.xx + p3.yz) * p3.zy); }
vec2 grad2(vec2 i) { float a = hash21(i) * 6.2831853; return vec2(cos(a), sin(a)); }
float vnoise(vec2 q) {
    vec2 i = floor(q); vec2 f = fract(q); vec2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    float a = dot(grad2(i), f); float b = dot(grad2(i + vec2(1.0, 0.0)), f - vec2(1.0, 0.0));
    float c = dot(grad2(i + vec2(0.0, 1.0)), f - vec2(0.0, 1.0)); float d = dot(grad2(i + vec2(1.0, 1.0)), f - vec2(1.0, 1.0));
    return clamp(mix(mix(a, b, u.x), mix(c, d, u.x), u.y) * 0.9 + 0.5, 0.0, 1.0);
}
float fbm(vec2 q) {
    float v = 0.0; float a = 0.5;
    for (int i = 0; i < 5; i++) { v += a * vnoise(q); q = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8)) * q * 2.03 + vec2(1.7, 9.2); a *= 0.5; }
    return v;
}
mat2 rot(float a) { float c = cos(a); float s = sin(a); return mat2(vec2(c, s), vec2(-s, c)); }
float band(float d, float r, float w) { return 1.0 - smoothstep(0.0, max(w, 0.0001), abs(d - r)); }
float soft(float d, float w) { return w / (max(d, 0.0) + w); }
float seg(vec2 q, vec2 a, vec2 b) {
    vec2 pa = q - a; vec2 ba = b - a;
    float h = clamp(dot(pa, ba) / max(dot(ba, ba), 0.00001), 0.0, 1.0);
    return length(pa - ba * h);
}
float hexd(vec2 q) { q = abs(q); return max(dot(q, normalize(vec2(1.0, 1.732))), q.x); }
float polyd(vec2 q, float n) {
    float a = atan(q.x, -q.y) + PI; float r = TAU / n;
    return cos(floor(0.5 + a / r) * r - a) * length(q);
}
vec2 voronoi(vec2 q) {
    vec2 i = floor(q); vec2 f = fract(q); float d1 = 8.0; float d2 = 8.0;
    for (int y = -1; y <= 1; y++) {
        for (int x = -1; x <= 1; x++) {
            vec2 g = vec2(float(x), float(y));
            vec2 o = hash22(i + g);
            float d = length(g + o - f);
            if (d < d1) { d2 = d1; d1 = d; } else if (d < d2) { d2 = d; }
        }
    }
    return vec2(d1, d2 - d1);
}
float star4(vec2 q, float s) {
    q = abs(q) / max(s, 0.0001);
    return max(0.0, 1.0 - (q.x * q.y * 18.0 + (q.x + q.y) * 0.9));
}
float starpoly(vec2 q, float n, float k, float r, float w) {
    float d = 10.0;
    for (int i = 0; i < 16; i++) {
        if (float(i) >= n) { break; }
        float a0 = TAU * float(i) / n; float a1 = TAU * (float(i) + k) / n;
        d = min(d, seg(q, vec2(sin(a0), -cos(a0)) * r, vec2(sin(a1), -cos(a1)) * r));
    }
    return 1.0 - smoothstep(w * 0.5, w, d);
}
float heart(vec2 q) {
    q.y = -q.y + 0.25; q.x = abs(q.x);
    float a = atan(q.x, q.y) / PI;
    float h = abs(a); float r = (13.0 * h - 22.0 * h * h + 10.0 * h * h * h) / (6.0 - 5.0 * h);
    return length(q) - r * 0.45;
}
"""

def shader(slug, name, category, desc, body, *, duration=0.0, blend='add', colors=('#ffffff', '#88ccff'),
           extra=(), intensity=1.2, glow=1.0, hot=0.6, speed=1.0):
    lines = ["shader_type canvas_item;",
             "render_mode blend_add, unshaded;" if blend == 'add' else "render_mode blend_mix, unshaded;",
             f"// @name: {name}", f"// @category: {category}", f"// @desc: {desc}"]
    if duration > 0:
        lines.append(f"// @duration: {F(duration)}")
    lines.append("// Gerado por Tools/ShaderLibrary/gerar_biblioteca.py — edite o gerador, não este arquivo.")
    lines.append("")
    if duration > 0:
        lines.append("uniform float progress : hint_range(0.0, 1.0) = 0.0; // Progresso do golpe (0 a 1)")
    lines.append("uniform float fx_time = 0.0; // Tempo em segundos (dirigido pelo jogo)")
    lines.append(f"uniform vec4 color_a : source_color = {C(colors[0])}; // Cor principal")
    lines.append(f"uniform vec4 color_b : source_color = {C(colors[1])}; // Cor secundária")
    lines.append(U("intensity", 0, 4, intensity, "Emissão"))
    lines.append(U("glow", 0, 3, glow, "Força do brilho"))
    if blend == 'add':
        lines.append(U("hot_core", 0, 2, hot, "Núcleo branco"))
    else:
        lines.append(U("opacity", 0, 1, 1.0, "Opacidade"))
    if duration == 0:
        lines.append(U("speed", 0, 4, speed, "Velocidade"))
    lines.extend(extra)
    lines.append(HELPERS)
    lines.append("void fragment() {")
    lines.append("    vec2 uv = (UV - 0.5) * 2.0;")
    lines.append("    float p = " + ("progress;" if duration > 0 else "0.0;"))
    lines.append("    float t = fx_time" + (";" if duration > 0 else " * speed;"))
    lines.append("    float core = 0.0; float halo = 0.0; float tone = 0.5;")
    lines.append("    " + body.strip().replace("\n", "\n    "))
    lines.append("    tone = clamp(tone, 0.0, 1.0);")
    lines.append("    vec3 base = mix(color_b.rgb, color_a.rgb, tone);")
    if blend == 'add':
        lines.append("    float energy = max(core, 0.0) + max(halo, 0.0) * glow;")
        lines.append("    vec3 col = base * energy * intensity + vec3(pow(clamp(core, 0.0, 1.0), 3.0) * hot_core * intensity);")
        lines.append("    COLOR = vec4(col, clamp(energy, 0.0, 1.0) * color_a.a);")
    else:
        lines.append("    float alpha = clamp(max(core, 0.0) + max(halo, 0.0) * glow, 0.0, 1.0) * opacity * color_a.a;")
        lines.append("    COLOR = vec4(base * (0.55 + 0.45 * intensity), alpha);")
    lines.append("}")
    return dict(slug=slug, code="\n".join(lines) + "\n")

def check_literals(code):
    """Pega inteiros soltos em contas de float (erro comum de GLSL do Godot)."""
    bad = re.findall(r"[\*\/\+\-]\s*\b\d+\b(?![\.\d])", code)
    return bad
