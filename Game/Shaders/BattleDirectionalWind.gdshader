shader_type canvas_item;

// 0=Original, 1..6=Base Styles, 7..16=Two-Phase Clash Burst Variants
uniform int style_id = 0;

// 12+ procedural battle-wind parameters
uniform float direction = 1.0;
uniform float speed = 2.9;
uniform float intensity = 1.2;
uniform float density = 1.0;
uniform float thickness = 1.0;
uniform float length_scale = 1.0;
uniform float curvature = 0.25;
uniform float turbulence = 0.5;
uniform vec4 primary_color : source_color = vec4(0.95, 0.91, 0.78, 1.0);
uniform vec4 secondary_color : source_color = vec4(0.49, 0.82, 0.91, 1.0);
uniform float opacity = 0.92;
uniform float zone_ratio = 0.22;
uniform float flow_time = 0.0;
uniform float envelope_alpha = 1.0;
uniform float seed_offset = 17.0;
uniform float duration_sec = 1.6;
uniform float impact_delay = 0.34;

float hash12(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

float noise1(float x) {
    float i = floor(x);
    float f = fract(x);
    float u = f * f * (3.0 - 2.0 * f);
    return mix(hash12(vec2(i, seed_offset)), hash12(vec2(i + 1.0, seed_offset)), u);
}

float noise2(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    float a = hash12(i + vec2(0.0, 0.0));
    float b = hash12(i + vec2(1.0, 0.0));
    float c = hash12(i + vec2(0.0, 1.0));
    float d = hash12(i + vec2(1.0, 1.0));
    return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

// Signed tapered streak along u_coord (0..1 wrapped)
float tapered_streak(float lane_f, float trail_u, float reach, float half_w) {
    float head = smoothstep(0.0, reach * 0.16, trail_u);
    float tail = 1.0 - smoothstep(reach * 0.16, reach, trail_u);
    float shape = head * tail;
    float w = max(0.015, half_w * (0.28 + 0.95 * shape));
    float profile = 1.0 - smoothstep(w * 0.25, w, abs(lane_f - 0.5));
    return shape * profile;
}

float sd_segment(vec2 p, vec2 a, vec2 b) {
    vec2 pa = p - a;
    vec2 ba = b - a;
    float h = clamp(dot(pa, ba) / max(0.00001, dot(ba, ba)), 0.0, 1.0);
    return length(pa - ba * h);
}

// Phase 1 dual converging opposing winds rushing from left & right borders toward x = 0.5
vec4 eval_converging_winds(vec2 uv, float across, float xc, float side_tag, float front_reach, float burst_t, float th, float dens, float len_s, float turb) {
    float side_left = smoothstep(0.055, -0.055, xc);
    float side_hard = uv.x < 0.5 ? 1.0 : 0.0;
    float dist_from_edge = side_hard > 0.5 ? uv.x : (1.0 - uv.x);
    float front_mask = 1.0 - smoothstep(front_reach * 0.50 - 0.10, front_reach * 0.50 + 0.02, dist_from_edge);
    float tip_surge = exp(-abs(dist_from_edge - front_reach * 0.50) * 24.0) * smoothstep(0.0, 0.08, front_reach) * (1.0 - smoothstep(0.0, 0.25, burst_t));

    float converge_dir = mix(-1.0, 1.0, side_hard);
    float c_phase = flow_time * speed * converge_dir;
    float converge_arc = across + curvature * abs(xc) * 0.65;
    float top_bot_band = 1.0 - smoothstep(0.76, 1.32, converge_arc);
    float mid_stream_band = smoothstep(0.65, 1.45, across) * 0.48;
    float lane_env = max(top_bot_band, mid_stream_band * front_mask);

    float lanes = 8.5 * dens;
    float lp = converge_arc * lanes + sin(uv.x * 10.0 * converge_dir - c_phase) * 0.08 * turb;
    float lid = floor(lp);
    float lh = hash12(vec2(lid, side_tag + side_hard * 19.0 + seed_offset));
    float tr = fract(uv.x * (1.15 + lh * 1.35) / len_s - c_phase * (0.82 + lh * 0.45) + lh * 8.3);
    float spear = tapered_streak(fract(lp), tr, clamp(0.50 * len_s, 0.20, 0.92), 0.14 * th);

    float mid_lanes = 14.0 * dens;
    float mid_lp = uv.y * mid_lanes;
    float mid_h = hash12(vec2(floor(mid_lp), side_hard * 31.0 + seed_offset + 5.0));
    float mid_tr = fract(uv.x * (1.35 + mid_h * 1.2) / len_s - c_phase * (0.95 + mid_h * 0.4) + mid_h * 5.7);
    float mid_spear = tapered_streak(fract(mid_lp), mid_tr, clamp(0.45 * len_s, 0.18, 0.88), 0.10 * th) * smoothstep(0.20, 0.0, abs(uv.y - 0.52) - 0.12) * 0.65;

    float streak_energy = spear * top_bot_band * 1.15 + mid_spear;
    vec3 side_col = mix(secondary_color.rgb, primary_color.rgb, side_left);
    vec3 head_col = mix(side_col, vec3(1.0, 0.97, 0.90), clamp(tip_surge * 0.75, 0.0, 0.85));
    float wind_e = streak_energy * (1.0 + tip_surge * 0.90) * front_mask * lane_env * intensity;
    return vec4(head_col, clamp(wind_e, 0.0, 1.0));
}

void fragment() {
    vec2 uv = UV;
    float x = uv.x;
    float xc = x - 0.5;
    bool is_top = uv.y < 0.5;
    float side_sign = is_top ? 1.0 : -1.0;
    float side_tag = is_top ? 1.0 : 7.0;

    float y_edge = is_top ? uv.y : (1.0 - uv.y); // 0 at outer border, 0.5 at mid
    float z_h = clamp(zone_ratio, 0.10, 0.40);
    float across = y_edge / z_h; // 0 at border, 1 at inner zone cut, >1 inside center arena

    float dir = direction >= 0.0 ? 1.0 : -1.0;
    float ph = flow_time * speed * dir;
    float th = max(0.25, thickness);
    float dens = max(0.2, density);
    float len_s = max(0.3, length_scale);
    float turb = max(0.0, turbulence);

    vec3 out_rgb = vec3(0.0);
    float out_a = 0.0;

    // Gentle shared edge grounding only at outer 18% of zone (never muddy center)
    float outer_rim = (1.0 - smoothstep(0.0, 0.34, across));

    if (style_id == 0) {
        // 0 · ORIGINAL: thin straight horizontal streaks along top/bottom lanes
        float band = 1.0 - smoothstep(0.75, 1.08, across);
        float lanes = mix(5.0, 13.0, clamp(dens * 0.55, 0.0, 1.0));
        float lane_p = across * lanes;
        float lane_id = floor(lane_p);
        float lane_f = fract(lane_p);
        float lh = hash12(vec2(lane_id, side_tag + seed_offset));

        float trail = fract(x * (1.2 + lh * 1.6) / len_s - ph * (0.35 + lh * 0.35) + lh * 7.1);
        float reach = clamp(0.24 + 0.22 * lh, 0.12, 0.85);
        float s = tapered_streak(lane_f, trail, reach, 0.09 * th);

        float edge_line = 1.0 - smoothstep(0.0, 0.045 * th, abs(across - 0.96));
        float mask = (s * 0.88 + edge_line * 0.55) * band * intensity;
        out_rgb = mix(primary_color.rgb, secondary_color.rgb, 0.25 * lh) * (0.9 + 0.35 * s);
        out_a = clamp(max(mask, outer_rim * 0.35), 0.0, 1.0);
        if (outer_rim > 0.02 && mask < 0.08) {
            out_rgb = mix(vec3(0.02, 0.025, 0.035), out_rgb, mask * 4.0);
        }
    } else if (style_id == 1) {
        // 1 · CLASSIC WIND: 3-tier parallax anime speed spears + parabolic curve + bright core
        float curve_y = curvature * (xc * xc - 0.08) * 0.55;
        float a_norm = across + curve_y;
        float zone_fade = (1.0 - smoothstep(0.72, 1.18, a_norm)) * smoothstep(-0.08, 0.12, a_norm);

        float core_sum = 0.0;
        float halo_sum = 0.0;

        // Tier A: Bold foreground speed spears
        float lanes_a = 6.0 * dens;
        float lp_a = a_norm * lanes_a;
        float id_a = floor(lp_a);
        float ha = hash12(vec2(id_a, side_tag + 11.0 + seed_offset));
        float wave_a = sin(x * 18.0 - ph * 1.8 + ha * 6.28) * 0.03 * turb;
        float tr_a = fract(x * (0.9 + ha * 1.1) / len_s - ph * (0.55 + ha * 0.45) + ha * 9.3);
        float s_a = tapered_streak(fract(lp_a) + wave_a, tr_a, clamp(0.45 * len_s, 0.20, 0.92), 0.14 * th);
        core_sum += pow(s_a, 1.65) * 1.15;
        halo_sum += s_a * 0.72;

        // Tier B: Ultra-fast supersonic hairline needles
        float lanes_b = 14.0 * dens;
        float lp_b = a_norm * lanes_b + 0.37;
        float id_b = floor(lp_b);
        float hb = hash12(vec2(id_b, side_tag + 37.0 + seed_offset));
        float tr_b = fract(x * (1.8 + hb * 2.1) / len_s - ph * (0.85 + hb * 0.55) + hb * 13.7);
        float s_b = tapered_streak(fract(lp_b), tr_b, clamp(0.32 * len_s, 0.15, 0.85), 0.065 * th);
        core_sum += s_b * 0.95;

        // Edge velocity rush glow
        float edge_rush = (1.0 - smoothstep(0.0, 0.25, abs(a_norm - 0.18))) * 0.30 * intensity;
        float total_lum = (core_sum + halo_sum * 0.6) * zone_fade * intensity + edge_rush * outer_rim;

        out_rgb = mix(secondary_color.rgb, primary_color.rgb, clamp(core_sum * 0.85, 0.0, 1.0));
        out_rgb = mix(out_rgb, vec3(1.0, 0.99, 0.95), clamp(core_sum * 0.55, 0.0, 0.85));
        out_a = clamp(total_lum, 0.0, 1.0);
    } else if (style_id == 2) {
        // 2 · CINEMATIC WIND: Limbus-inspired sweeping multi-layer aerodynamic ribbons & wisps
        float band = 1.0 - smoothstep(0.68, 1.28, across);
        float arc = curvature * (sin(xc * 3.14159 + dir * 0.6) * 0.34);
        float wave1 = sin(x * 7.5 - ph * 1.15 + side_tag) * (0.09 + 0.14 * turb);
        float wave2 = (noise2(vec2(x * 4.5 - ph * 0.65, across * 2.5 + side_tag)) - 0.5) * 0.28 * turb;
        float ribbon_y = across + arc + wave1 + wave2;

        float stream_count = mix(2.2, 4.8, clamp(dens * 0.55, 0.0, 1.0));
        float sp = ribbon_y * stream_count;
        float sid = floor(sp);
        float sf = fract(sp);
        float sh = hash12(vec2(sid, side_tag + 51.0 + seed_offset));

        // Long undulating aerodynamic wake + sharp upper luminous crest
        float body_flow = 0.5 + 0.5 * sin(x * (4.2 + sh * 2.4) / len_s - ph * (0.52 + sh * 0.35) + sh * 6.28);
        float crest = smoothstep(0.22 * th, 0.015, abs(sf - 0.35)) * (0.45 + 0.55 * body_flow);
        float wake = smoothstep(0.45 * th, 0.0, abs(sf - 0.45)) * smoothstep(0.15, 0.85, body_flow) * 0.48;

        // Curling atmospheric mist wisps along the wake
        float mist = noise2(vec2(x * 6.0 / len_s - ph * 0.48, across * 3.8 - side_sign * flow_time * 0.35));
        float wisp = smoothstep(0.52, 0.88, mist) * band * 0.55;

        float lum = (crest * 1.15 + wake + wisp * 0.65) * band * intensity;
        out_rgb = mix(secondary_color.rgb * 0.85, primary_color.rgb, clamp(crest * 0.9 + body_flow * 0.35, 0.0, 1.0));
        out_rgb += vec3(1.0, 0.98, 0.92) * pow(crest, 2.0) * 0.45;
        out_a = clamp(lum, 0.0, 1.0);
    } else if (style_id == 3) {
        // 3 · INK WIND: Bold graphic-novel nanquim black calligraphy slashes + bone/amber rim + splatters
        float curve_off = curvature * (xc * xc * 0.65 - 0.06);
        float ink_y = across + curve_off + sin(x * 9.0 - ph * 0.95) * 0.06 * turb;
        float band = 1.0 - smoothstep(0.75, 1.32, ink_y);

        float strokes = mix(2.5, 5.5, clamp(dens * 0.55, 0.0, 1.0));
        float ip = ink_y * strokes;
        float iid = floor(ip);
        float ifrac = fract(ip);
        float ih = hash12(vec2(iid, side_tag + 97.0 + seed_offset));

        // Dry-brush split bristles modulating the ink stroke edge
        float bristles = noise2(vec2(x * 24.0 / len_s - ph * 0.6, ifrac * 14.0 + ih * 10.0));
        float tr = fract(x * (0.85 + ih * 0.75) / len_s - ph * (0.58 + ih * 0.32) + ih * 5.7);
        float reach = clamp(0.55 * len_s, 0.25, 0.92);
        float ink_body = tapered_streak(ifrac, tr, reach, (0.20 + 0.08 * bristles) * th);
        float dry_cut = step(0.28, bristles + ink_body * 0.65);
        float ink_mask = smoothstep(0.18, 0.52, ink_body * dry_cut) * band;

        // Crisp bone/amber calligraphy rim highlight hugging the top of each black slash
        float rim_edge = smoothstep(0.10, 0.32, ink_body) * (1.0 - smoothstep(0.32, 0.62, ink_body)) * band;

        // Flying angular ink flecks / droplets
        float fleck_uv = noise2(vec2(x * 28.0 / len_s - ph * 1.05, across * 16.0 + side_tag * 3.0));
        float flecks = smoothstep(0.84 - clamp(dens * 0.06, 0.0, 0.12), 0.94, fleck_uv) * band;

        vec3 ink_col = primary_color.rgb; // dark nanquim #0D1017
        vec3 rim_col = secondary_color.rgb; // amber/bone accent
        float comb_mask = max(ink_mask, max(rim_edge * 0.85, flecks));

        out_rgb = mix(ink_col, rim_col, clamp(rim_edge * 0.95, 0.0, 1.0));
        out_rgb = mix(out_rgb, vec3(0.96, 0.92, 0.82), clamp(rim_edge * 0.35, 0.0, 1.0));
        out_a = clamp(comb_mask * intensity * 0.98, 0.0, 1.0);
    } else if (style_id == 4) {
        // 4 · PRESSURE WIND: Bowed Mach compression fronts + dark vacuum troughs + kinetic vibration
        float bow = (0.36 + 0.45 * abs(curvature)) * (1.0 - 4.0 * xc * xc);
        float p_coord = across - bow * 0.55;
        float zone_clip = (1.0 - smoothstep(0.65, 1.25, across));

        float freq = mix(5.0, 11.0, clamp(dens * 0.55, 0.0, 1.0)) / max(0.35, th);
        float shock_wave = sin(p_coord * freq * 3.14159 - ph * 1.7 + xc * 4.0 * dir);
        float turb_jitter = (noise2(vec2(x * 16.0 - ph * 1.4, across * 8.0)) - 0.5) * 0.55 * turb;
        float crest = smoothstep(0.35, 0.96, shock_wave + turb_jitter);
        float trough = smoothstep(0.35, 0.95, -(shock_wave + turb_jitter));

        // High-frequency horizontal kinetic shear lines inside the shock envelope
        float shear_tr = fract(x * 2.2 / len_s - ph * 1.25 + floor(across * 18.0) * 0.37);
        float shear = (1.0 - smoothstep(0.0, 0.25, abs(fract(across * 18.0) - 0.5))) * smoothstep(0.0, 0.35, shear_tr) * (1.0 - smoothstep(0.35, 0.75, shear_tr));

        vec3 shock_col = mix(secondary_color.rgb, primary_color.rgb, crest);
        vec3 dark_vac = vec3(0.04, 0.05, 0.08);
        float vis = (crest * 0.92 + trough * 0.52 + shear * 0.75) * zone_clip * intensity;
        out_rgb = mix(dark_vac, shock_col, clamp((crest * 0.95 + shear * 0.65) / max(0.05, crest + trough * 0.7), 0.0, 1.0));
        out_a = clamp(vis, 0.0, 1.0);
    } else if (style_id == 5) {
        // 5 · INDUSTRIAL WIND: IAPunk diagonal hazard shears, angular slipstreams & hot metal embers
        float slant = across + xc * dir * (0.28 + 0.35 * curvature);
        float band = 1.0 - smoothstep(0.76, 1.20, across);

        // Staggered angular slipstream plates
        float channels = mix(3.0, 6.5, clamp(dens * 0.55, 0.0, 1.0));
        float cp = slant * channels;
        float cid = floor(cp);
        float cf = fract(cp);
        float ch = hash12(vec2(cid, side_tag + 131.0 + seed_offset));

        float plate_tr = fract(x * (1.35 + ch * 0.85) / len_s - ph * (0.62 + ch * 0.30) + ch * 4.3);
        float plate = step(0.18 * th, cf) * (1.0 - step(0.68, cf)) * smoothstep(0.0, 0.06, plate_tr) * (1.0 - smoothstep(0.32, 0.58 * clamp(len_s, 0.5, 1.6), plate_tr));

        // Caution diagonal stripes inside outer industrial channel
        float hazard_band = (1.0 - smoothstep(0.28, 0.44, across)) * band;
        float diag = fract((x * 14.0 + side_sign * across * 2.2) - ph * 0.85);
        float stripes = smoothstep(0.45, 0.52, diag) * (1.0 - smoothstep(0.86, 0.93, diag)) * hazard_band;

        // Streaking amber-orange metallic embers
        float emb_n = noise2(vec2(x * 16.0 / len_s - ph * 1.15, across * 20.0 + side_tag));
        float embers = smoothstep(0.82, 0.93, emb_n) * band;

        vec3 dark_soot = vec3(0.05, 0.06, 0.08);
        vec3 amber_bar = primary_color.rgb;
        vec3 rust_spark = secondary_color.rgb;

        float lum = (plate * 0.85 + stripes * 0.72 + embers * 1.15) * band * intensity;
        out_rgb = mix(dark_soot, amber_bar, clamp(plate * 0.75 + stripes * 0.9, 0.0, 1.0));
        out_rgb = mix(out_rgb, rust_spark, clamp(embers * 0.95 + (1.0 - ch) * plate * 0.4, 0.0, 1.0));
        out_a = clamp(max(lum, outer_rim * 0.55), 0.0, 1.0);
        if (outer_rim > 0.02 && lum < 0.05) {
            out_rgb = mix(dark_soot, out_rgb, lum * 4.0);
        }
    } else if (style_id == 6) {
        // 6 · CLASH BURST: Dual opposing winds colliding at x = 0.5 + kinetic lightning lashes + impact core
        float side_left = x < 0.5 ? 1.0 : 0.0;
        float clash_prox = exp(-abs(xc) * 8.5);
        float jitter = (noise1(across * 16.0 + flow_time * 18.0) - 0.5) * 0.14 * (0.6 + turb);
        float seam_dist = abs(xc + jitter * (0.25 + across));
        float seam_bolt = exp(-seam_dist * 46.0 / max(0.4, th));

        // Left wind moves RIGHT (+), Right wind moves LEFT (-) toward center clash seam
        float converge_dir = mix(-1.0, 1.0, side_left);
        float c_phase = flow_time * speed * converge_dir;
        float converge_arc = across + curvature * abs(xc) * 0.65;
        float band = 1.0 - smoothstep(0.74, 1.28, converge_arc);

        float lanes = 8.0 * dens;
        float lp = converge_arc * lanes;
        float lid = floor(lp);
        float lh = hash12(vec2(lid, side_tag + side_left * 19.0 + seed_offset));
        float tr = fract(x * (1.2 + lh * 1.4) / len_s - c_phase * (0.78 + lh * 0.5) + lh * 8.3);
        float spear = tapered_streak(fract(lp), tr, clamp(0.48 * len_s, 0.20, 0.92), 0.13 * th);

        // Radiating shock rings around center top & bottom collision nodes
        float r_center = length(vec2(xc * 1.65, across * 0.72));
        float burst_ring = exp(-abs(r_center - fract(flow_time * speed * 0.45) * 0.85) * 14.0) * (1.0 - fract(flow_time * speed * 0.45));

        vec3 side_col = mix(secondary_color.rgb, primary_color.rgb, side_left);
        float energy = (spear * band * 1.05 + seam_bolt * (0.85 + 0.45 * band) + burst_ring * 0.85) * intensity;

        out_rgb = mix(side_col, vec3(1.0, 0.97, 0.88), clamp(seam_bolt * 0.85 + clash_prox * burst_ring * 0.75, 0.0, 1.0));
        out_a = clamp(energy, 0.0, 1.0);
    } else {
        // 7..16 · TWO-PHASE CLASH BURST VARIANTS:
        // Phase 1: dual converging winds sweep in from left & right. Phase 2: center collision phenomenon erupts.
        float dur = max(0.35, duration_sec);
        float cycle_t = duration_sec > 0.001 ? clamp(flow_time / dur, 0.0, 1.0) : fract(flow_time / 1.6);
        float delay = clamp(impact_delay, 0.05, 0.80);
        float front_reach = smoothstep(0.0, delay, cycle_t);
        float burst_raw = (cycle_t - delay) / max(0.05, 1.0 - delay);
        float burst_active = step(delay, cycle_t);
        float burst_t = clamp(burst_raw, 0.0, 1.0);
        float burst_env = burst_active * smoothstep(0.0, 0.04, burst_t) * (1.0 - smoothstep(0.72, 1.0, burst_t));
        float impact_flash = burst_active * exp(-burst_t * 9.0);

        vec4 wind_fx = eval_converging_winds(uv, across, xc, side_tag, front_reach, burst_t, th, dens, len_s, turb);
        vec3 center_rgb = vec3(0.0);
        float center_a = 0.0;
        float solid_mask = 0.0;

        vec2 p = vec2((uv.x - 0.5) * 1.7778, uv.y - 0.52);
        float r = length(p);
        float ang = atan(p.y, p.x);

        if (burst_env > 0.001) {
            if (style_id == 7) {
                // 07 · CLASH NOVA: expanding fireball + dual shockwave rings + radial starburst rays
                float fire_r = mix(0.04, 0.40, pow(burst_t, 0.55));
                float n_edge = (noise2(vec2(cos(ang) * 3.5 + seed_offset, sin(ang) * 3.5 + burst_t * 5.0)) - 0.5) * 0.10 * (0.5 + turb);
                float ball = 1.0 - smoothstep(fire_r * 0.35, fire_r + n_edge, r);
                float core_w = 1.0 - smoothstep(0.0, fire_r * 0.45, r);
                float ring1 = exp(-abs(r - burst_t * 0.82) * 28.0) * (1.0 - burst_t * 0.65);
                float ring2 = exp(-abs(r - max(0.0, burst_t - 0.14) * 0.72) * 34.0) * step(0.14, burst_t);
                float rays = pow(abs(cos(ang * 6.0 + burst_t * 1.5)), 10.0) * exp(-r * 3.8) * (1.0 - burst_t * 0.4);
                float sparks = smoothstep(0.84, 0.95, noise2(vec2(ang * 7.0, r * 14.0 - burst_t * 9.0))) * (1.0 - smoothstep(0.15, 0.75, r));

                float e_nova = (ball * 1.15 + ring1 * 1.25 + ring2 * 0.90 + rays * 0.95 + sparks * 1.10 + impact_flash * exp(-r * 6.0)) * burst_env * intensity;
                center_rgb = mix(secondary_color.rgb, primary_color.rgb, clamp(ball * 0.8 + ring1 * 0.6, 0.0, 1.0));
                center_rgb = mix(center_rgb, vec3(1.0, 0.98, 0.90), clamp(core_w * 0.95 + impact_flash * 0.8 + rays * 0.5, 0.0, 1.0));
                center_a = clamp(e_nova, 0.0, 1.0);
            } else if (style_id == 8) {
                // 08 · CLASH THUNDER: jagged vertical lightning bolt + 3 forked branches + electric core
                float tick = floor(flow_time * 24.0 + seed_offset);
                float j1 = (noise1(uv.y * 16.0 + tick) - 0.5) * 0.08 * (0.7 + turb);
                float j2 = (noise1(uv.y * 42.0 + tick * 1.7) - 0.5) * 0.03;
                float main_dist = abs(p.x + j1 + j2);
                float main_bolt = exp(-main_dist * (52.0 / max(0.5, th * 0.75))) * smoothstep(0.0, 0.18, burst_t + 0.05);

                float branch_sum = 0.0;
                for (int bi = 0; bi < 4; bi++) {
                    float bf = float(bi);
                    float b_ang = (bf - 1.5) * 0.92 + (hash12(vec2(bf, tick * 0.5)) - 0.5) * 0.4;
                    vec2 b_dir = vec2(sin(b_ang), cos(b_ang) * (mod(bf, 2.0) < 0.5 ? -1.0 : 1.0));
                    vec2 mid_pt = b_dir * 0.24 + vec2((hash12(vec2(tick, bf + 3.0)) - 0.5) * 0.07, 0.0);
                    vec2 end_pt = b_dir * (0.48 * min(1.0, burst_t * 2.2));
                    float bd = min(sd_segment(p, vec2(0.0), mid_pt), sd_segment(p, mid_pt, end_pt));
                    branch_sum += exp(-bd * 64.0 / max(0.5, th * 0.8));
                }
                float orb = exp(-r * 10.0) * (0.8 + 0.5 * sin(burst_t * 40.0));
                float elec = (main_bolt * 1.25 + branch_sum * 0.95 + orb * 1.15) * burst_env * intensity;
                center_rgb = mix(secondary_color.rgb, primary_color.rgb, clamp(main_bolt * 0.7 + orb * 0.5, 0.0, 1.0));
                center_rgb = mix(center_rgb, vec3(0.95, 0.99, 1.0), clamp(main_bolt * 0.85 + orb * 0.65, 0.0, 1.0));
                center_a = clamp(elec, 0.0, 1.0);
            } else if (style_id == 9) {
                // 09 · CLASH X-SLASH: razor-tapered dual anime diagonal blades + white-hot cross core
                float arm_reach = mix(0.10, 0.82, smoothstep(0.0, 0.22, burst_t));
                vec2 dir1 = normalize(vec2(1.0, 0.68));
                vec2 dir2 = normalize(vec2(1.0, -0.68));
                float u1 = abs(dot(p, dir1));
                float v1 = abs(dot(p, vec2(-dir1.y, dir1.x)));
                float u2 = abs(dot(p, dir2));
                float v2 = abs(dot(p, vec2(-dir2.y, dir2.x)));
                float taper1 = max(0.002, (1.0 - smoothstep(0.0, arm_reach, u1)) * mix(0.048, 0.022, burst_t) * th);
                float taper2 = max(0.002, (1.0 - smoothstep(0.0, arm_reach, u2)) * mix(0.048, 0.022, burst_t) * th);
                float blade1 = (1.0 - smoothstep(taper1 * 0.25, taper1, v1)) * step(u1, arm_reach);
                float blade2 = (1.0 - smoothstep(taper2 * 0.25, taper2, v2)) * step(u2, arm_reach);
                float glow1 = exp(-v1 * 38.0 / max(0.5, th)) * (1.0 - smoothstep(arm_reach * 0.5, arm_reach * 1.08, u1));
                float glow2 = exp(-v2 * 38.0 / max(0.5, th)) * (1.0 - smoothstep(arm_reach * 0.5, arm_reach * 1.08, u2));
                float core_x = exp(-(abs(p.x) + abs(p.y)) * 11.0) + exp(-r * 16.0);
                float e_x = (max(blade1, blade2) * 1.25 + (glow1 + glow2) * 0.55 + core_x * 0.95) * burst_env * intensity;

                vec3 b1_col = primary_color.rgb * (blade1 * 0.85 + glow1 * 0.75);
                vec3 b2_col = secondary_color.rgb * (blade2 * 0.85 + glow2 * 0.75);
                float b_sum = max(0.001, blade1 + glow1 + blade2 + glow2);
                center_rgb = (b1_col + b2_col) / b_sum * 1.25;
                center_rgb = mix(center_rgb, vec3(1.0, 0.99, 0.96), clamp(pow(max(blade1, blade2), 1.8) * 0.75 + core_x * 0.75, 0.0, 1.0));
                center_a = clamp(e_x, 0.0, 1.0);
            } else if (style_id == 10) {
                // 10 · CLASH VORTEX: twin counter-color logarithmic spiral arms + eye ring
                float max_r = mix(0.08, 0.62, pow(burst_t, 0.6));
                float radial_mask = 1.0 - smoothstep(max_r * 0.45, max_r, r);
                float swirl = ang * 2.0 - log(max(0.025, r)) * 5.2 - burst_t * 14.0;
                float n_sw = (noise2(vec2(ang * 3.0, r * 12.0 - burst_t * 6.0)) - 0.5) * 0.8 * turb;
                float arm_a = pow(max(0.0, sin(swirl + n_sw)), 2.5) * radial_mask;
                float arm_b = pow(max(0.0, sin(swirl + 3.14159 + n_sw)), 2.5) * radial_mask;
                float eye_ring = exp(-abs(r - mix(0.05, 0.14, burst_t)) * 36.0);
                float e_vort = ((arm_a + arm_b) * 1.15 + eye_ring * 1.25) * burst_env * intensity;

                center_rgb = mix(secondary_color.rgb, primary_color.rgb, clamp(arm_a / max(0.01, arm_a + arm_b), 0.0, 1.0));
                center_rgb = mix(center_rgb, vec3(1.0, 0.98, 0.94), clamp(eye_ring * 0.85, 0.0, 1.0));
                center_a = clamp(e_vort, 0.0, 1.0);
            } else if (style_id == 11) {
                // 11 · CLASH SHATTER: radial glass/space cracks + cracked web rings + prism shards
                float crack_reach = mix(0.06, 0.68, smoothstep(0.0, 0.25, burst_t));
                float cracks = 0.0;
                for (int ci = 0; ci < 9; ci++) {
                    float cf = float(ci);
                    float c_ang = cf * 0.69813 + hash12(vec2(cf, seed_offset)) * 0.35;
                    vec2 d_ray = vec2(cos(c_ang), sin(c_ang));
                    vec2 perp_ray = vec2(-d_ray.y, d_ray.x);
                    vec2 k1 = d_ray * (crack_reach * 0.45) + perp_ray * (hash12(vec2(cf + 7.0, seed_offset)) - 0.5) * 0.09;
                    vec2 k2 = d_ray * crack_reach;
                    float dc = min(sd_segment(p, vec2(0.0), k1), sd_segment(p, k1, k2));
                    cracks += exp(-dc * 72.0 / max(0.5, th * 0.8));
                }
                float web_r1 = exp(-abs(r - crack_reach * 0.34 + 0.02 * sin(ang * 5.0)) * 55.0) * step(r, crack_reach);
                float web_r2 = exp(-abs(r - crack_reach * 0.68 + 0.03 * cos(ang * 4.0)) * 45.0) * step(r, crack_reach);
                float shard_n = noise2(vec2(floor(ang * 6.0), floor(r * 10.0 - burst_t * 4.0)));
                float shards = smoothstep(0.76, 0.88, shard_n) * (1.0 - smoothstep(0.10, crack_reach, r)) * 0.85;

                float e_sh = (cracks * 1.15 + (web_r1 + web_r2) * 0.90 + shards + exp(-r * 14.0) * 0.8) * burst_env * intensity;
                center_rgb = mix(secondary_color.rgb, primary_color.rgb, clamp(shards + web_r1 * 0.5, 0.0, 1.0));
                center_rgb = mix(center_rgb, vec3(0.97, 0.99, 1.0), clamp(cracks * 0.75 + exp(-r * 18.0) * 0.8, 0.0, 1.0));
                center_a = clamp(e_sh, 0.0, 1.0);
            } else if (style_id == 12) {
                // 12 · CLASH PILLAR: sharp vertical energy beam + streaming core + crisp pressure rings
                float col_h = mix(0.08, 0.58, smoothstep(0.0, 0.20, burst_t));
                float col_w = mix(0.11, 0.06, burst_t) * th;
                float vert_mask = 1.0 - smoothstep(col_h * 0.75, col_h + 0.06, abs(p.y));
                float stream = 0.78 + 0.22 * sin(abs(p.y) * 34.0 - burst_t * 24.0 + p.x * 20.0);
                float beam_core = (1.0 - smoothstep(col_w * 0.22, col_w * 0.65, abs(p.x))) * vert_mask;
                float beam_wall = exp(-abs(abs(p.x) - col_w * 0.78) * 52.0 / max(0.5, th)) * vert_mask;
                float beam_aura = exp(-abs(p.x) * 14.0 / max(0.5, th)) * vert_mask * 0.42;

                float rings = 0.0;
                for (int ri = 0; ri < 3; ri++) {
                    float rf = fract(burst_t * 1.5 + float(ri) * 0.33);
                    float ry = (mod(float(ri), 2.0) < 0.5 ? -1.0 : 1.0) * rf * 0.36;
                    float el_r = length(vec2(p.x / max(0.09, 0.14 + rf * 0.34), (p.y - ry) * 4.2));
                    rings += exp(-abs(el_r - 1.0) * 22.0) * (1.0 - rf);
                }
                float e_pil = ((beam_core * 1.15 + beam_wall * 1.15) * stream + beam_aura + rings * 1.25) * burst_env * intensity;
                center_rgb = mix(secondary_color.rgb, primary_color.rgb, clamp(beam_wall + beam_aura, 0.0, 1.0));
                center_rgb = mix(center_rgb, secondary_color.rgb, clamp(rings * 0.85, 0.0, 1.0));
                center_rgb = mix(center_rgb, vec3(1.0, 0.99, 0.94), clamp(beam_core * 0.85 + rings * 0.35, 0.0, 1.0));
                center_a = clamp(e_pil, 0.0, 1.0);
            } else if (style_id == 13) {
                // 13 · CLASH SINGULARITY: black eclipse vacuum core + glowing accretion ring + pull lines
                float void_r = mix(0.04, 0.17, smoothstep(0.0, 0.25, burst_t)) * (1.0 - smoothstep(0.75, 1.0, burst_t) * 0.4);
                float void_core = (1.0 - smoothstep(void_r * 0.75, void_r, r));
                float accretion = exp(-abs(r - void_r * 1.15) * 32.0) * (0.85 + 0.25 * sin(ang * 4.0 + burst_t * 12.0));
                float pull_lines = pow(abs(sin(ang * 9.0 + r * 8.0 + burst_t * 8.0)), 8.0) * smoothstep(void_r, void_r + 0.05, r) * (1.0 - smoothstep(0.22, 0.58, r));
                float outer_ring = exp(-abs(r - burst_t * 0.65) * 24.0) * (1.0 - burst_t);

                float bright_e = (accretion * 1.35 + pull_lines * 0.85 + outer_ring * 0.90) * burst_env * intensity;
                solid_mask = void_core * burst_env;
                vec3 rim_col = mix(secondary_color.rgb, primary_color.rgb, 0.5 + 0.5 * cos(ang * 2.0 + burst_t * 6.0));
                center_rgb = mix(rim_col, vec3(1.0, 0.94, 0.86), clamp(accretion * 0.55, 0.0, 1.0));
                center_rgb = mix(center_rgb, vec3(0.02, 0.02, 0.04), solid_mask);
                center_a = clamp(max(bright_e, solid_mask * 0.98), 0.0, 1.0);
            } else if (style_id == 14) {
                // 14 · CLASH INK IMPACT: manga heavy black sumi-e impact star + pale outline + ink flecks
                float star_r = mix(0.06, 0.52, smoothstep(0.0, 0.22, burst_t));
                float spikes = 0.55 + 0.45 * pow(abs(cos(ang * 7.0 + seed_offset * 0.1)), 1.6);
                float jagged = (noise1(ang * 5.0 + seed_offset) - 0.5) * 0.14;
                float star_bound = star_r * (spikes + jagged);
                float ink_fill = (1.0 - smoothstep(star_bound - 0.025, star_bound, r));
                float rim_band = smoothstep(star_bound - 0.032, star_bound - 0.006, r) * (1.0 - smoothstep(star_bound - 0.002, star_bound + 0.026, r));
                float ink_ring = exp(-abs(r - burst_t * 0.66) * 28.0) * (1.0 - burst_t * 0.6);
                float flecks = smoothstep(0.84, 0.92, noise2(vec2(ang * 9.0, r * 18.0 - burst_t * 7.0))) * smoothstep(star_r * 0.5, star_r * 0.9, r) * (1.0 - smoothstep(star_r, 0.82, r));

                solid_mask = ink_fill * burst_env;
                center_rgb = mix(secondary_color.rgb, primary_color.rgb, clamp(ink_fill * 0.9, 0.0, 1.0));
                center_rgb = mix(center_rgb, secondary_color.rgb, clamp(rim_band * 1.1 + ink_ring * 0.8, 0.0, 1.0));
                center_rgb = mix(center_rgb, vec3(0.98, 0.96, 0.90), clamp(exp(-r * 16.0) * impact_flash, 0.0, 0.85));
                center_a = clamp(max(solid_mask * 0.96, (rim_band * 1.2 + ink_ring * 0.95 + flecks * 1.1) * burst_env * intensity), 0.0, 1.0);
            } else if (style_id == 15) {
                // 15 · CLASH DIAMOND: crisp IAPunk bevelled diamond & octagon double-rings + reticle flare
                float dia_r = (abs(p.x) + abs(p.y)) * 0.7071;
                float oct_r = max(max(abs(p.x), abs(p.y)), dia_r);
                float r_wave1 = mix(0.06, 0.56, pow(burst_t, 0.65));
                float r_wave2 = mix(0.04, 0.42, pow(max(0.0, burst_t - 0.10), 0.70));
                float d1 = smoothstep(0.022 * th, 0.002, abs(oct_r - r_wave1)) + exp(-abs(oct_r - r_wave1) * 42.0) * 0.65;
                float d2 = (smoothstep(0.018 * th, 0.002, abs(dia_r - r_wave2)) + exp(-abs(dia_r - r_wave2) * 44.0) * 0.55) * step(0.10, burst_t);
                float d3 = 1.0 - smoothstep(0.025, 0.095, oct_r);
                float cross_h = exp(-abs(p.y) * 72.0) * smoothstep(0.58, 0.0, abs(p.x));
                float cross_v = exp(-abs(p.x) * 72.0) * smoothstep(0.46, 0.0, abs(p.y));
                float e_dia = (d1 * 1.25 + d2 * 1.15 + d3 * 0.95 + (cross_h + cross_v) * 0.95) * burst_env * intensity;

                center_rgb = mix(secondary_color.rgb, primary_color.rgb, clamp(d2 * 0.85 + d3 * 0.75, 0.0, 1.0));
                center_rgb = mix(center_rgb, vec3(1.0, 0.98, 0.92), clamp((cross_h + cross_v) * 0.7 + d3 * 0.8 + d1 * 0.35, 0.0, 1.0));
                center_a = clamp(e_dia, 0.0, 1.0);
            } else {
                // 16 · CLASH PLASMA BEAM: two crisp opposing horizontal energy beams clashing at jagged center barrier
                float beam_grow = smoothstep(0.0, 0.14, burst_t);
                float x_left_reach = mix(-0.92, -0.01, beam_grow);
                float x_right_reach = mix(0.92, 0.01, beam_grow);
                float seam_wobble = (noise1(uv.y * 18.0 + floor(flow_time * 22.0)) - 0.5) * 0.055;
                float beam_h = (0.036 + 0.012 * sin(p.x * 26.0 - flow_time * 22.0)) * th;
                float left_mask = smoothstep(0.025, -0.025, p.x - seam_wobble);
                float right_mask = 1.0 - left_mask;
                float left_core = left_mask * smoothstep(beam_h * 0.55, 0.0, abs(p.y)) * smoothstep(-0.95, x_left_reach + 0.05, p.x);
                float right_core = right_mask * smoothstep(beam_h * 0.55, 0.0, abs(p.y)) * (1.0 - smoothstep(x_right_reach - 0.05, 0.95, p.x));
                float left_glow = left_mask * exp(-abs(p.y) * 24.0 / max(0.5, th));
                float right_glow = right_mask * exp(-abs(p.y) * 24.0 / max(0.5, th));

                float sphere_r = 0.13 + 0.035 * sin(burst_t * 32.0);
                float sphere = 1.0 - smoothstep(sphere_r * 0.25, sphere_r, r);
                float barrier = exp(-abs(p.x - seam_wobble) * 42.0) * exp(-abs(p.y) * 9.0);
                float e_beam = (max(left_core, right_core) * 1.30 + (left_glow + right_glow) * 0.55 + sphere * 1.25 + barrier * 1.15) * burst_env * intensity;

                vec3 b_col = mix(secondary_color.rgb, primary_color.rgb, left_mask);
                center_rgb = mix(b_col, vec3(1.0, 0.98, 0.96), clamp(max(left_core, right_core) * 0.72 + sphere * 0.80 + barrier * 0.75, 0.0, 1.0));
                center_a = clamp(e_beam, 0.0, 1.0);
            }
        }

        // Composite converging Phase 1 winds with Phase 2 central collision effect
        out_rgb = mix(wind_fx.rgb, center_rgb, clamp(center_a * 0.92 + solid_mask, 0.0, 1.0));
        out_a = clamp(max(wind_fx.a, center_a), 0.0, 1.0);
    }

    float final_a = clamp(out_a * opacity * envelope_alpha, 0.0, 1.0);
    COLOR = vec4(out_rgb, final_a);
}
