shader_type canvas_item;

varying vec4 v_modulate;

uniform float ink_outline : hint_range(0.0, 1.0) = 0.0;
uniform float ink_thickness : hint_range(0.0, 1.0) = 0.4;
uniform float weathering : hint_range(0.0, 1.0) = 0.0;
uniform float saturation : hint_range(0.0, 2.0) = 1.0;
uniform float contrast : hint_range(0.5, 1.8) = 1.0;
uniform float warmth : hint_range(-1.0, 1.0) = 0.0;
uniform vec4 tint_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float tint_strength : hint_range(0.0, 1.0) = 0.0;
uniform float posterize : hint_range(0.0, 1.0) = 0.0;
uniform float halftone : hint_range(0.0, 1.0) = 0.0;
uniform float seed : hint_range(0.0, 9999.0) = 1337.0;

float hash12(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031 + seed * 0.0017);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

float value_noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    float a = hash12(i);
    float b = hash12(i + vec2(1.0, 0.0));
    float c = hash12(i + vec2(0.0, 1.0));
    float d = hash12(i + vec2(1.0, 1.0));
    return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

vec4 sample_safe(sampler2D tex, vec2 uv) {
    if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) {
        return vec4(0.0);
    }
    return texture(tex, uv);
}

float luma(vec3 c) {
    return dot(c, vec3(0.299, 0.587, 0.114));
}

void vertex() {
    v_modulate = COLOR;
}

void fragment() {
    vec4 base = texture(TEXTURE, UV);
    float a = base.a;
    vec3 col = base.rgb;

    // 1. Posterize (comic cel-shading)
    if (posterize > 0.005 && a > 0.01) {
        float levels = mix(18.0, 4.0, clamp(posterize, 0.0, 1.0));
        vec3 stepped = floor(col * levels + 0.5) / levels;
        col = mix(col, stepped, clamp(posterize * 0.9, 0.0, 1.0));
    }

    // 2. Color grading: saturation, contrast, warmth, tint
    float y = luma(col);
    col = clamp(mix(vec3(y), col, saturation), 0.0, 1.0);
    col = clamp((col - 0.5) * contrast + 0.5, 0.0, 1.0);
    if (abs(warmth) > 0.005) {
        vec3 warm_shift = vec3(warmth * 0.14, warmth * 0.03, -warmth * 0.14);
        col = clamp(col + warm_shift, 0.0, 1.0);
    }
    if (tint_strength > 0.005) {
        vec3 tinted = mix(col, col * tint_color.rgb * 1.15, 0.55) * 0.5 + mix(col, tint_color.rgb, 0.5) * 0.5;
        col = mix(col, clamp(tinted, 0.0, 1.0), clamp(tint_strength, 0.0, 1.0));
    }

    // 3. Deterministic weathering (paint chips, scratches, rust)
    vec2 px_coord = UV / max(TEXTURE_PIXEL_SIZE, vec2(0.0001));
    if (weathering > 0.005 && a > 0.05) {
        float n_coarse = value_noise(px_coord * 0.055);
        float n_fine = value_noise(px_coord * 0.24 + vec2(17.3, 9.1));
        float scratch = value_noise(vec2(px_coord.x * 0.02 + px_coord.y * 0.14, px_coord.y * 0.03));

        // Edge proximity boosts chipping on plate corners/rims
        vec2 r_edge = TEXTURE_PIXEL_SIZE * 4.0;
        float neighbor_min_a = min(
            min(sample_safe(TEXTURE, UV + vec2(r_edge.x, 0.0)).a, sample_safe(TEXTURE, UV - vec2(r_edge.x, 0.0)).a),
            min(sample_safe(TEXTURE, UV + vec2(0.0, r_edge.y)).a, sample_safe(TEXTURE, UV - vec2(0.0, r_edge.y)).a)
        );
        float rim_bias = (1.0 - neighbor_min_a) * 0.45;

        float chip_mask = smoothstep(0.84 - weathering * 0.36 - rim_bias * 0.35, 0.92 - weathering * 0.32, n_coarse * 0.72 + n_fine * 0.28);
        vec3 primer_steel = vec3(0.224, 0.251, 0.290); // #39404A
        col = mix(col, primer_steel, chip_mask * weathering * 0.85);

        float rust_mask = smoothstep(0.80 - weathering * 0.32, 0.94 - weathering * 0.28, n_fine * 0.65 + n_coarse * 0.35);
        vec3 rust_col = vec3(0.549, 0.290, 0.153); // #8C4A27
        col = mix(col, rust_col, rust_mask * weathering * 0.72);

        float scratch_line = smoothstep(0.89 - weathering * 0.15, 0.95 - weathering * 0.12, scratch);
        col = mix(col, vec3(0.08, 0.09, 0.11), scratch_line * weathering * 0.55);
    }

    // 4. Comic halftone & paper grain
    if (halftone > 0.005 && a > 0.05) {
        vec2 rot = mat2(vec2(0.7071, -0.7071), vec2(0.7071, 0.7071)) * (px_coord * 0.48);
        float dot_pattern = sin(rot.x) * sin(rot.y);
        float shadow_weight = clamp(1.0 - luma(col) * 1.15, 0.0, 1.0);
        float grain = (hash12(floor(px_coord * 0.5)) - 0.5) * 0.14;
        col = clamp(col + (dot_pattern * shadow_weight * 0.16 + grain) * halftone, 0.0, 1.0);
    }

    // 5. Crisp IAPunk ink outline (outer silhouette + interior sharp crease)
    float out_a = a;
    if (ink_outline > 0.005) {
        vec2 step_uv = TEXTURE_PIXEL_SIZE * (1.0 + ink_thickness * 3.5);
        float n0 = sample_safe(TEXTURE, UV + vec2(step_uv.x, 0.0)).a;
        float n1 = sample_safe(TEXTURE, UV - vec2(step_uv.x, 0.0)).a;
        float n2 = sample_safe(TEXTURE, UV + vec2(0.0, step_uv.y)).a;
        float n3 = sample_safe(TEXTURE, UV - vec2(0.0, step_uv.y)).a;
        float n4 = sample_safe(TEXTURE, UV + vec2(step_uv.x, step_uv.y) * 0.707).a;
        float n5 = sample_safe(TEXTURE, UV + vec2(-step_uv.x, step_uv.y) * 0.707).a;
        float n6 = sample_safe(TEXTURE, UV + vec2(step_uv.x, -step_uv.y) * 0.707).a;
        float n7 = sample_safe(TEXTURE, UV + vec2(-step_uv.x, -step_uv.y) * 0.707).a;
        float max_na = max(max(max(n0, n1), max(n2, n3)), max(max(n4, n5), max(n6, n7)));

        float outer_ring = clamp(max_na - a, 0.0, 1.0);
        vec3 ink_col = vec3(0.067, 0.075, 0.094); // #111318

        // Interior comic line detection on high luminance transitions
        float lc = luma(base.rgb);
        float lx = abs(luma(sample_safe(TEXTURE, UV + vec2(step_uv.x, 0.0)).rgb) - luma(sample_safe(TEXTURE, UV - vec2(step_uv.x, 0.0)).rgb));
        float ly = abs(luma(sample_safe(TEXTURE, UV + vec2(0.0, step_uv.y)).rgb) - luma(sample_safe(TEXTURE, UV - vec2(0.0, step_uv.y)).rgb));
        float crease = smoothstep(0.28, 0.65, lx + ly) * step(0.12, lc) * a;

        col = mix(col, ink_col, clamp(crease * ink_outline * 0.85, 0.0, 1.0));
        if (outer_ring > 0.05) {
            float ring_a = outer_ring * ink_outline;
            col = mix(col, ink_col, clamp(ring_a + (1.0 - a), 0.0, 1.0));
            out_a = max(a, ring_a);
        }
    }

    COLOR = vec4(col, clamp(out_a, 0.0, 1.0)) * v_modulate;
}
