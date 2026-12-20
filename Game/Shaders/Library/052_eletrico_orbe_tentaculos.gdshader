shader_type canvas_item;
render_mode blend_add, unshaded;
// @name: Orbe com tentáculos
// @category: Elétrico
// @desc: Esfera de energia soltando raios em volta.
// Gerado por Tools/ShaderLibrary/gerar_biblioteca.py — edite o gerador, não este arquivo.

uniform float fx_time = 0.0; // Tempo em segundos (dirigido pelo jogo)
uniform vec4 color_a : source_color = vec4(1.0, 1.0, 1.0, 1.0); // Cor principal
uniform vec4 color_b : source_color = vec4(0.251, 0.816, 1.0, 1.0); // Cor secundária
uniform float intensity : hint_range(0.0, 4.0, 0.01) = 1.2; // Emissão
uniform float glow : hint_range(0.0, 3.0, 0.01) = 1.0; // Força do brilho
uniform float hot_core : hint_range(0.0, 2.0, 0.01) = 0.6; // Núcleo branco
uniform float speed : hint_range(0.0, 4.0, 0.01) = 1.0; // Velocidade
uniform float width : hint_range(0.005, 0.15, 0.01) = 0.035; // Espessura
uniform float jitter : hint_range(0.0, 1.0, 0.01) = 0.35; // Agitação
uniform float flicker : hint_range(1.0, 40.0, 0.01) = 14.0; // Piscadas por segundo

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


float bolt_d(vec2 q, float seed, float tt) {
    float n = (fbm(vec2(q.x * 3.0 + seed, floor(tt * 14.0) * 1.7 + seed)) - 0.5) * 2.0;
    float n2 = (vnoise(vec2(q.x * 14.0 + seed, floor(tt * 14.0) + seed * 3.0)) - 0.5) * 0.3;
    float env = sin(clamp(q.x * 0.5 + 0.5, 0.0, 1.0) * PI);
    return abs(q.y - (n + n2) * jitter * env);
}

void fragment() {
    vec2 uv = (UV - 0.5) * 2.0;
    float p = 0.0;
    float t = fx_time * speed;
    float core = 0.0; float halo = 0.0; float tone = 0.5;
    float flick = step(0.25, hash11(floor(t * flicker) + 0.7));
    float r = length(uv); float a = atan(uv.y, uv.x);
    float core_o = 1.0 - smoothstep(0.18, 0.24, r);
    float d = 10.0;
    for (int i = 0; i < 6; i++) {
        float fi = float(i);
        float aa = fi / 6.0 * TAU + floor(t * 3.0) * 0.9 + hash11(fi + floor(t * 3.0));
        vec2 q = rot(-aa) * uv; q.x = q.x * 1.6 - 0.6;
        d = min(d, bolt_d(q, fi * 3.0, t) + step(q.x, -1.0 + 0.28 * 1.6) * 10.0);
    }
    core = core_o + (1.0 - smoothstep(width * 0.3, width, d)) * flick;
    halo = soft(r - 0.2, 0.15) * 0.6 + soft(d, width * 2.0) * 0.3;
    tone = 1.0 - r;
    tone = clamp(tone, 0.0, 1.0);
    vec3 base = mix(color_b.rgb, color_a.rgb, tone);
    float energy = max(core, 0.0) + max(halo, 0.0) * glow;
    vec3 col = base * energy * intensity + vec3(pow(clamp(core, 0.0, 1.0), 3.0) * hot_core * intensity);
    COLOR = vec4(col, clamp(energy, 0.0, 1.0) * color_a.a);
}
