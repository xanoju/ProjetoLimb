shader_type canvas_item;
render_mode blend_add, unshaded;

uniform vec4 aura_color : source_color = vec4(0.13, 0.72, 1.0, 1.0);
uniform vec4 core_color : source_color = vec4(0.92, 0.98, 1.0, 1.0);
uniform float time_sec = 0.0;
uniform float intensity = 1.0;
uniform float speed = 1.0;
uniform float envelope = 1.0;
// 0 = back half (behind fighter), 1 = front half (in front of fighter), 2 = combined preview
uniform int layer_pass = 2;
uniform float ring_y = 0.86;

float hash12(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

// Evaluates one helical half-shell (side_sign = +1.0 front, -1.0 back) with zero center seam.
void eval_helix_side(
    vec2 uv,
    float h_raw,
    float t,
    float side_sign,
    out float glow_out,
    out float core_out
) {
    glow_out = 0.0;
    core_out = 0.0;

    float h_clamped = clamp(h_raw, -0.05, 1.08);
    // Gentle barrel swell around hips/torso and clean inward taper toward head
    float radius = mix(0.325, 0.375, sin(clamp(h_clamped, 0.0, 1.0) * 2.55)) * (1.0 - 0.17 * pow(clamp(h_clamped, 0.0, 1.0), 1.35));
    float dx = uv.x - 0.5;
    float cx_unclamped = dx / max(radius, 0.05);
    float cx = clamp(cx_unclamped, -0.999, 0.999);

    float rim_pad = max(0.0, abs(cx_unclamped) - 1.0);
    float rim_mask = exp(-rim_pad * rim_pad * 260.0);
    if (rim_mask < 0.002) {
        return;
    }

    // Branch-free angle parameterization across x=0:
    // Front (+1): phi in [-PI/2, +PI/2], Back (-1): phi in [PI/2, 3*PI/2]
    float a_sin = asin(cx);
    float phi = (side_sign > 0.0) ? a_sin : (3.14159265 - a_sin);
    float z_cos = sqrt(max(0.0001, 1.0 - cx * cx)) * side_sign;

    float persp_y_lift = z_cos * 0.042;
    float h = h_raw - persp_y_lift;
    if (h < -0.04 || h > 1.06) {
        return;
    }

    float v_env = smoothstep(-0.01, 0.09, h) * (1.0 - smoothstep(0.64, 1.01, h));
    if (v_env <= 0.001) {
        return;
    }

    // Keep silhouette limb sleek and needle-tapered instead of ballooning at cx = +-1
    float limb_taper = mix(1.0, 0.72, pow(abs(cx), 2.8));

    // 4 main + twin-edged sweeping energy crescents (integer angular turns = 1.0 ensures seamless wrap!)
    for (int i = 0; i < 4; i++) {
        float fi = float(i);
        float lane_speed = speed * (0.44 + 0.06 * sin(fi * 1.9));
        float phase_seed = fi * 0.25 + 0.07 * sin(fi * 2.3);

        // Exact integer frequency in phi (TAU) guarantees zero seam at phi=0, +-PI/2, or PI
        float helix_coord = h * 1.25 - (phi / TAU) * 1.0 - t * lane_speed + phase_seed;
        float ribbon_phase = fract(helix_coord);
        float dist_h = abs(ribbon_phase - 0.5);

        // Crescent arc envelope along the helix (integer phi multiplier = 1.0)
        float theta_travel = phi + t * speed * (2.2 + 0.3 * fi) + fi * 1.57 + h * 4.2;
        float arc_wave = 0.5 + 0.5 * cos(theta_travel);
        float crescent = smoothstep(0.24, 0.90, arc_wave);

        // Tight razor-sharp energy ribbon + thin trailing twin filament (like Limbus/anime aura ref)
        float band_w = mix(0.008, 0.028, crescent) * mix(1.10, 0.68, clamp(h, 0.0, 1.0));
        float primary = exp(-pow(dist_h / max(0.006, band_w), 1.95));
        float twin = exp(-pow(abs(dist_h - 0.030) / max(0.005, band_w * 0.55), 2.0)) * 0.62 * crescent;

        float filament = 0.76 + 0.24 * cos(phi * 2.0 + h * 12.0 - t * speed * 4.8 + fi * 1.9);
        float hot_core = pow(clamp((primary * 1.05 + twin * 0.65) * crescent * filament, 0.0, 1.0), 3.1);

        float w_glow = (primary + twin) * crescent * v_env * rim_mask * limb_taper * 0.68;
        float w_core = hot_core * v_env * rim_mask * limb_taper * 1.35;

        glow_out += w_glow;
        core_out += w_core;
    }

    // Crisp kinetic slash tails whipping upward
    for (int s = 0; s < 3; s++) {
        float fs = float(s);
        float ang_target = t * speed * (1.7 + 0.25 * fs) + fs * 2.094 + h * 4.8;
        // Branch-free angular cosine proximity (1 at crest, drops sharply away)
        float ang_cos = 0.5 + 0.5 * cos(phi - ang_target);
        float ang_thin = pow(ang_cos, 36.0);
        float spark_h = fract(h * 1.1 - t * speed * 0.72 + fs * 0.33);
        float spark_len = smoothstep(0.03, 0.14, spark_h) * (1.0 - smoothstep(0.14, 0.38, spark_h));
        float tail = ang_thin * spark_len * v_env * rim_mask * limb_taper;
        glow_out += tail * 0.90;
        core_out += pow(clamp(tail, 0.0, 1.0), 1.6) * 1.30;
    }
}

void fragment() {
    vec2 uv = UV;
    float t = time_sec;

    float edge_x = smoothstep(0.0, 0.05, uv.x) * (1.0 - smoothstep(0.95, 1.0, uv.x));
    float edge_y = smoothstep(0.01, 0.08, uv.y) * (1.0 - smoothstep(0.96, 1.0, uv.y));
    float safe_box = edge_x * edge_y;

    float total_glow = 0.0;
    float total_core = 0.0;

    // Double concentric elliptical foot ring at uv.y = ring_y
    vec2 ring_p = vec2((uv.x - 0.5) / 0.34, (uv.y - ring_y) / 0.052);
    float ring_r = length(ring_p);
    float ring_ang = atan(ring_p.y, ring_p.x);

    bool ring_back_ok = (layer_pass == 0 || layer_pass == 2);
    bool ring_front_ok = (layer_pass == 1 || layer_pass == 2);
    float back_weight = smoothstep(0.14, -0.14, ring_p.y);
    float front_weight = smoothstep(-0.14, 0.14, ring_p.y);
    float ring_pass_mask = 0.0;
    if (ring_back_ok) ring_pass_mask += back_weight;
    if (ring_front_ok) ring_pass_mask += front_weight;
    ring_pass_mask = clamp(ring_pass_mask, 0.0, 1.0);

    float ring_pulse = 0.68 + 0.32 * cos(ring_ang * 3.0 - t * speed * 4.0) + 0.16 * sin(ring_ang * 7.0 + t * speed * 6.2);
    float outer_core = exp(-pow((ring_r - 1.0) / 0.024, 2.0)) * 1.45 * ring_pulse;
    float outer_halo = exp(-pow((ring_r - 1.0) / 0.105, 2.0)) * 0.90 * mix(0.85, 1.15, ring_pulse);
    float inner_ring = exp(-pow((ring_r - 0.84) / 0.018, 2.0)) * 0.72 * (0.76 + 0.24 * sin(ring_ang * 4.0 + t * speed * 3.5));
    // Keep the center inside the boots dark so contact shadows stay firmly planted on the floor.
    float floor_bloom = exp(-pow((ring_r - 0.94) / 0.14, 2.0)) * 0.18 * smoothstep(0.66, 0.88, ring_r);

    total_glow += (outer_halo + inner_ring * 0.8 + floor_bloom) * ring_pass_mask;
    total_core += (outer_core + inner_ring * 0.70) * ring_pass_mask;

    float h_norm = (ring_y - uv.y) / max(0.25, ring_y - 0.07);
    if (layer_pass == 0 || layer_pass == 2) {
        float g_back, c_back;
        eval_helix_side(uv, h_norm, t, -1.0, g_back, c_back);
        total_glow += g_back * 0.82;
        total_core += c_back * 0.74;
    }
    if (layer_pass == 1 || layer_pass == 2) {
        float g_front, c_front;
        eval_helix_side(uv, h_norm, t, 1.0, g_front, c_front);
        total_glow += g_front * 1.05;
        total_core += c_front * 1.05;
    }

    // Crisp upward spark dust specks
    vec2 dust_uv = vec2(uv.x * 16.0, uv.y * 24.0 + t * speed * 2.2);
    vec2 cell = floor(dust_uv);
    vec2 fuv = fract(dust_uv) - 0.5;
    float rnd = hash12(cell);
    if (rnd > 0.88) {
        float rad_fade = smoothstep(0.44, 0.12, abs(uv.x - 0.5));
        float vert_fade = smoothstep(0.08, 0.28, uv.y) * smoothstep(ring_y + 0.03, ring_y - 0.14, uv.y);
        float side_bucket = step(0.5, fract(rnd * 13.7));
        float pass_ok = (layer_pass == 2) ? 1.0 : (layer_pass == 1 ? side_bucket : 1.0 - side_bucket);
        float spark = exp(-dot(fuv * vec2(2.8, 1.0), fuv * vec2(2.8, 1.0)) * 28.0) * rad_fade * vert_fade * pass_ok;
        total_glow += spark * 0.85;
        total_core += spark * 1.25;
    }

    float scale = max(0.0, intensity) * clamp(envelope, 0.0, 1.0) * safe_box;
    vec3 rgb = (aura_color.rgb * total_glow + core_color.rgb * total_core) * scale;
    float alpha = clamp((total_glow * 0.80 + total_core) * scale, 0.0, 1.0);
    COLOR = vec4(rgb, alpha);
}
