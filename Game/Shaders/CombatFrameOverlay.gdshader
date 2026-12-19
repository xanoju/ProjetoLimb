shader_type canvas_item;

uniform sampler2D SCREEN_TEXTURE : hint_screen_texture, filter_linear_mipmap;

// Normalized region inside the viewport where the overlay renders (0,0,1,1 in full duel)
uniform vec4 overlay_rect = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec2 viewport_size = vec2(1440.0, 900.0);

// Legacy compatibility uniforms
uniform float top_bottom_crop = 0.0;
uniform float side_crop = 0.0;
uniform vec2 frame_offset = vec2(0.0, 0.0);
uniform float border_thickness = 2.5;
uniform float border_glow = 0.0;

// Dynamic Mosaic & Blur uniforms
uniform float stage_fade = 1.0;
uniform vec4 contact_focus = vec4(0.5, 0.5, 0.0, 1.0); // local UV, pulse, direction
uniform float mosaic_blend = 0.0;      // 0 = idle/planning, 1 = active combat
uniform int mosaic_style = 0;          // 0=Limbus, 1=Glass/Prism, 2=SpeedBeams, 3=CinematicImpact, 4=PureBlur
uniform float zone_ratio = 0.16;       // top & bottom band fraction
uniform float edge_softness = 0.12;    // gradient softness into sharp center
uniform float blur_strength = 2.0;     // subtle blur magnitude
uniform float dark_tint = 0.04;        // optional faint darkening tint inside zone
uniform float dark_base_opacity = 0.94; // thin black base at outer top & bottom edges fading into speed beams
uniform float dark_base_width = 0.78;  // gradient reach from outer border toward speed-beam cut edge
uniform float top_slope = 0.0;         // tangent angle of top diagonal cut
uniform float bottom_slope = 0.0;      // tangent angle of bottom diagonal cut
uniform float flow_phase = 0.0;        // accumulated scrolling phase along the cut direction
uniform float line_opacity = 0.72;     // opacity of animated diagonal/horizontal cut lines
uniform float mosaic_density = 0.55;   // secondary shards/streaks density
uniform float action_sweep = 0.0;      // 0..1 fast flash sweep on impact/dash/defense
uniform float sweep_dir = 1.0;         // +1 right, -1 left

uniform vec4 letterbox_color : source_color = vec4(0.025, 0.030, 0.045, 0.94);
uniform vec4 border_color : source_color = vec4(0.91, 0.84, 0.68, 0.92);
uniform vec4 impact_glow_color : source_color = vec4(1.0, 0.72, 0.30, 1.0);

float hash12(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

vec3 sample_blurred_screen(vec2 base_uv, vec2 rect_min, vec2 rect_max, float radius_uv, float lod_bias, vec3 center_sample) {
    vec2 pad = vec2(1.5) / max(viewport_size, vec2(1.0));
    vec2 lo = rect_min + pad;
    vec2 hi = max(lo + pad, rect_max - pad);

    // 5-tap center + 4 diagonal mipmap kernel (halves texture bandwidth while staying creamy smooth)
    vec2 tex_aspect = vec2(viewport_size.y / max(1.0, viewport_size.x), 1.0);
    vec2 r = radius_uv * tex_aspect * 0.78;
    vec3 acc = center_sample * 0.24;
    acc += textureLod(SCREEN_TEXTURE, clamp(base_uv + vec2( r.x,  r.y), lo, hi), lod_bias).rgb * 0.19;
    acc += textureLod(SCREEN_TEXTURE, clamp(base_uv + vec2(-r.x,  r.y), lo, hi), lod_bias).rgb * 0.19;
    acc += textureLod(SCREEN_TEXTURE, clamp(base_uv + vec2( r.x, -r.y), lo, hi), lod_bias).rgb * 0.19;
    acc += textureLod(SCREEN_TEXTURE, clamp(base_uv + vec2(-r.x, -r.y), lo, hi), lod_bias).rgb * 0.19;
    return acc;
}

void fragment() {
    vec2 rect_min = overlay_rect.xy;
    vec2 rect_max = overlay_rect.zw;
    vec2 rect_span = max(rect_max - rect_min, vec2(0.0001));
    vec2 local_uv = clamp((SCREEN_UV - rect_min) / rect_span, 0.0, 1.0);
    vec2 region_px = rect_span * viewport_size;
    vec2 px = local_uv * region_px;

    float active_mosaic = clamp(mosaic_blend, 0.0, 1.0);
    bool has_legacy_only = (active_mosaic <= 0.001) && (top_bottom_crop > 0.5 || border_glow > 0.01);

    if (active_mosaic <= 0.001 && !has_legacy_only) {
        COLOR = vec4(0.0);
    } else if (has_legacy_only) {
        // Backward-compatible mode when Mosaic is disabled
        float top_edge = top_bottom_crop + frame_offset.y;
        float bottom_edge = region_px.y - top_bottom_crop + frame_offset.y;
        float left_edge = side_crop + frame_offset.x;
        float right_edge = region_px.x - side_crop + frame_offset.x;
        bool in_box = (px.y < top_edge || px.y > bottom_edge || px.x < left_edge || px.x > right_edge);
        float inset = 10.0;
        float dist_h = min(abs(px.y - (top_edge + inset)), abs(px.y - (bottom_edge - inset)));
        float dist_v = min(abs(px.x - (left_edge + inset)), abs(px.x - (right_edge - inset)));
        float edge_dist = min(dist_h, dist_v);
        float crop_alpha = clamp(max(top_bottom_crop, side_crop) / 16.0, 0.0, 1.0);
        vec4 col = in_box ? vec4(letterbox_color.rgb, letterbox_color.a * crop_alpha) : vec4(0.0);
        float line_mask = 1.0 - smoothstep(border_thickness * 0.5, border_thickness + 1.0, edge_dist);
        float glow_mask = (1.0 - smoothstep(0.0, 26.0, edge_dist)) * border_glow;
        vec3 line_rgb = mix(border_color.rgb, impact_glow_color.rgb, clamp(border_glow, 0.0, 1.0));
        float line_a = line_mask * border_color.a * max(crop_alpha, border_glow);
        float glow_a = glow_mask * 0.55;
        COLOR = vec4(mix(col.rgb, line_rgb, clamp(line_a + glow_a, 0.0, 1.0)), clamp(max(col.a, max(line_a, glow_a)), 0.0, 1.0));
    } else {
        float xc = local_uv.x - 0.5;
        float aspect = region_px.x / max(1.0, region_px.y);
        float slope_scale = 0.52;
        vec2 norm_shift = frame_offset / max(region_px, vec2(1.0));

        float active_zone = zone_ratio * active_mosaic;
        float top_edge_uv = active_zone + top_slope * xc * slope_scale + norm_shift.y;
        float bot_edge_uv = 1.0 - active_zone + bottom_slope * xc * slope_scale + norm_shift.y;

        float d_top = top_edge_uv - local_uv.y;
        float d_bot = local_uv.y - bot_edge_uv;
        float signed_d = max(d_top, d_bot);

        // Smooth blur & tint gradient toward the clear combat center
        float soft = max(0.015, edge_softness);
        float zone_mask = smoothstep(-soft * 0.45, soft * 0.75, signed_d) * active_mosaic;
        float dist_cut_px = abs(signed_d) * region_px.y;
        float rim_dist_uv = min(local_uv.y, 1.0 - local_uv.y);

        // Early-out clean center pixels outside blur zone, dark rim, cut lines, and sweep wave
        if (zone_mask <= 0.002 && dist_cut_px > 26.0 && action_sweep <= 0.005 && (dark_base_opacity <= 0.005 || rim_dist_uv > 0.06)) {
            COLOR = vec4(0.0);
        } else {
            // Coordinate along each cut (parallel to the diagonal or horizontal edge)
            bool is_top = d_top >= d_bot;
            float active_slope = (is_top ? top_slope : bottom_slope) * slope_scale;
            vec2 cut_tangent = normalize(vec2(1.0, active_slope / max(0.4, aspect)));

            // Graded dark base: thin black band right at top & bottom outer borders, smoothly fading lighter
            // and completely transparent before reaching the base of the speed beams.
            float outer_span = is_top ? max(0.03, top_edge_uv) : max(0.03, 1.0 - bot_edge_uv);
            float depth_in_band = clamp(signed_d / outer_span, 0.0, 1.0);
            float fade_start = clamp(1.0 - dark_base_width, 0.02, 0.85);
            float black_band = pow(smoothstep(fade_start, 0.96, depth_in_band), 1.55);
            float outer_rim = 1.0 - smoothstep(0.008, 0.052, rim_dist_uv);
            float dark_base_mask = clamp(max(black_band, outer_rim * 0.88) * dark_base_opacity * active_mosaic, 0.0, 0.98);

            vec2 world_p = vec2(local_uv.x * aspect, local_uv.y) + vec2(norm_shift.x * aspect, 0.0);
            float along = dot(world_p, cut_tangent);
            float across = abs(signed_d);

            // Subtle refractive shard offset in Glass/Prism Mosaic mode
            vec2 shard_uv_offset = vec2(0.0);
            float shard_edge = 0.0;
            if (mosaic_style == 1 && zone_mask > 0.01) {
                float cell_freq = mix(8.0, 18.0, mosaic_density);
                vec2 m_uv = vec2(along * cell_freq - flow_phase * 0.65, across * cell_freq * 1.6);
                vec2 cell = floor(m_uv);
                vec2 f = fract(m_uv);
                float h = hash12(cell + (is_top ? vec2(1.0, 3.0) : vec2(7.0, 11.0)));
                shard_uv_offset = vec2(h - 0.5, fract(h * 13.7) - 0.5) * 0.008 * active_mosaic * zone_mask;
                float border_f = min(min(f.x, 1.0 - f.x), min(f.y, 1.0 - f.y));
                shard_edge = (1.0 - smoothstep(0.0, 0.09, border_f)) * step(1.0 - mosaic_density * 0.85, h) * zone_mask;
            }

            // Animated cutting lines running along top & bottom edge and inside the blurred bands
            float line_acc = 0.0;
            float glow_acc = 0.0;

            float main_th = max(1.0, border_thickness * (mosaic_style == 4 ? 0.55 : 0.95));
            float main_line = 1.0 - smoothstep(main_th * 0.4, main_th + 1.2, dist_cut_px);

            // Rhythmic broken streak modulation along the cut (metallic Limbus-style edge highlights)
            float seg_coord = along * mix(2.2, 5.2, mosaic_density) - flow_phase * 1.15;
            float seg_pulse = smoothstep(0.18, 0.45, abs(sin(seg_coord * 3.14159)));
            float primary_weight = mosaic_style == 4 ? 0.38 : mix(0.55, 1.0, seg_pulse);
            line_acc += main_line * primary_weight * active_mosaic;

            // Secondary offset cut line + speed streaks
            if (mosaic_style != 4) {
                float off_px = mosaic_style == 3 ? 11.0 : 8.5;
                float sec_line = 1.0 - smoothstep(0.5, 2.2, abs(dist_cut_px - off_px));
                float sec_dash = smoothstep(0.35, 0.85, sin((along * 6.5 - flow_phase * 1.9) * 3.14159) * 0.5 + 0.5);
                line_acc += sec_line * sec_dash * (0.45 + 0.45 * mosaic_density) * active_mosaic;
            }

            // Flowing speed beams / mosaic lines inside the top & bottom bands (and lightly grazing center)
            if (mosaic_style == 0 || mosaic_style == 2 || mosaic_style == 3) {
                float lane_count = mosaic_style == 2 ? mix(6.0, 14.0, mosaic_density) : mix(3.0, 8.0, mosaic_density);
                float lane_pos = across * lane_count * 4.5;
                float lane_id = floor(lane_pos);
                float lane_fract = fract(lane_pos);
                float lane_h = hash12(vec2(lane_id, is_top ? 2.0 : 9.0));
                float speed_var = 1.0 + lane_h * 1.35;
                // Narrow luminous tips with longer, dimmer tails. Stagger lanes
                // so that an impact travels along the edge instead of bleaching it.
                float trail = fract(along * (1.1 + lane_h * 1.7) - flow_phase * speed_var * .55 + lane_h * 7.1);
                float reach = .27 + .18 * lane_h + .14 * mosaic_density;
                float dash = smoothstep(0.0, .045, trail) * (1.0 - smoothstep(.045, reach, trail));
                float width = mix(.055, .17, lane_h) * (.45 + .75 * dash);
                float thin = 1.0 - smoothstep(.012, width, abs(lane_fract - .5));
                float band_fade = smoothstep(.04, .5, zone_mask);
                float beam_boost = mosaic_style == 2 ? .95 : .66;
                line_acc += thin * dash * band_fade * beam_boost * active_mosaic;
                glow_acc += thin * dash * dash * band_fade * action_sweep * .42;
            }

            line_acc += shard_edge * 0.72;

            // Fast sweeping slash / wave passing across the screen on impact / action change
            if (action_sweep > 0.005) {
                float sweep_progress = 1.0 - action_sweep; // 0 -> 1 quickly
                float travel = mix(-0.85, 0.85, sweep_progress) * sweep_dir;
                float band_dist = abs((along - 0.5 * aspect) - travel);
                float sweep_wave = exp(-band_dist * 10.5) * action_sweep;
                float border_focus = smoothstep(-.03, .09, signed_d);
                line_acc += sweep_wave * border_focus * 1.15;
                glow_acc += sweep_wave * border_focus * 0.85;
            }

            glow_acc += (1.0 - smoothstep(0.0, 22.0, dist_cut_px)) * border_glow * active_mosaic;

            float final_line_a = clamp(line_acc * line_opacity, 0.0, 1.0);
            float final_glow_a = clamp(glow_acc * (0.55 + 0.45 * line_opacity), 0.0, 1.0);

            if (zone_mask <= 0.003 && final_line_a <= 0.003 && final_glow_a <= 0.003) {
                COLOR = vec4(0.0);
            } else {
                vec2 pad = vec2(1.5) / max(viewport_size, vec2(1.0));
                vec2 clamped_uv = clamp(SCREEN_UV + shard_uv_offset, rect_min + pad, max(rect_min + pad, rect_max - pad));
                vec3 sharp_col = textureLod(SCREEN_TEXTURE, clamped_uv, 0.0).rgb;

                vec3 region_col = sharp_col;
                if (zone_mask > 0.004 && blur_strength > 0.05) {
                    float blur_px = blur_strength * zone_mask * mix(1.0, 1.35, action_sweep);
                    float radius_uv = blur_px / max(1.0, viewport_size.y);
                    float lod = clamp(blur_strength * 0.42 * zone_mask, 0.0, 2.4);
                    vec3 blurred = sample_blurred_screen(clamped_uv, rect_min, rect_max, radius_uv, lod, sharp_col);
                    region_col = mix(sharp_col, blurred, zone_mask);
                }

                // Very light atmospheric depth tint + graded black edge base fading cleanly into speed beams
                if (dark_tint > 0.001 && zone_mask > 0.002) {
                    region_col = mix(region_col, letterbox_color.rgb, clamp(dark_tint * zone_mask, 0.0, 0.85));
                }
                if (dark_base_mask > 0.002) {
                    vec3 base_black = vec3(0.008, 0.010, 0.014);
                    region_col = mix(region_col, base_black, dark_base_mask);
                }

                vec3 tint_rgb = mix(border_color.rgb, impact_glow_color.rgb, clamp(border_glow * 0.85 + action_sweep * 0.65, 0.0, 1.0));
                float edge_weight = smoothstep(.13, .48, abs(local_uv.x - .5));
                float emphasis = .80 + .20 * edge_weight;
                vec3 final_rgb = region_col + tint_rgb * (final_line_a * .90 + final_glow_a * .49) * emphasis;

                // In sharp center outside blur & dark base zones, let lines blend cleanly in alpha without mutating sharp bg pixels
                float zone_cover = max(smoothstep(0.0, 0.08, zone_mask), smoothstep(0.0, 0.05, dark_base_mask));
                float out_a = clamp(max(zone_cover, max(final_line_a, final_glow_a)), 0.0, 1.0);
                if (zone_cover < 0.02) {
                    final_rgb = tint_rgb * max(final_line_a, final_glow_a * 0.75);
                } else {
                    final_rgb = clamp(final_rgb, 0.0, 1.35);
                }
                COLOR = vec4(final_rgb, out_a);
            }
        }
    }

    // Tapered peripheral rays point back to the projected impact. Keep the actors clear.
    if (contact_focus.z > 0.002 && active_mosaic > 0.01 && (mosaic_style == 0 || mosaic_style == 2 || mosaic_style == 3)) {
        vec2 v = (local_uv - contact_focus.xy) * vec2(region_px.x / max(1.0, region_px.y), 1.0);
        float radius = length(v);
        float edge = smoothstep(0.35, 0.88, radius) * smoothstep(0.20, 0.56, abs(v.x));
        // Soft warm scattering in the air. Screen blend preserves whites and the ink under the spark.
        if (radius < 0.23) {
            float bloom = (1.0 - smoothstep(0.0, 0.23, radius)) * contact_focus.z * active_mosaic;
            float core = (1.0 - smoothstep(0.0, 0.074, radius)) * bloom;
            vec3 base = mix(textureLod(SCREEN_TEXTURE, SCREEN_UV, 0.0).rgb, COLOR.rgb, COLOR.a);
            vec3 scatter = impact_glow_color.rgb * (0.17 * bloom * bloom + 0.27 * core);
            COLOR = vec4(base + max(vec3(0.0), 1.0 - base) * scatter, 1.0);
        } else if (edge > 0.001) {
            float angle = atan(v.y, abs(v.x)) * 35.0;
            float seed = hash12(vec2(floor(angle), sign(v.x)));
            float target = 0.5 + 0.5 * sign(v.x) * contact_focus.w;
            float beam = 1.0 - smoothstep(0.0, (0.035 + 0.19 * seed) * edge, abs(fract(angle) - 0.5));
            float head = 0.30 + seed * 0.40 + (1.0 - contact_focus.z) * 0.23;
            float clean_band = smoothstep(0.09, 0.32, min(local_uv.y, 1.0 - local_uv.y));
            float streak = beam * clean_band * smoothstep(head, head + 0.18, radius) * step(0.57 - mosaic_density * 0.22, seed);
            float weight = edge * contact_focus.z * active_mosaic;
            vec3 base = mix(textureLod(SCREEN_TEXTURE, SCREEN_UV, 0.0).rgb, COLOR.rgb, COLOR.a);
            vec3 ink = mix(base, vec3(0.035, 0.025, 0.082), 0.46 * weight);
            vec3 hot = mix(border_color.rgb, impact_glow_color.rgb, target);
            COLOR = vec4(ink + hot * streak * weight * line_opacity * (0.46 + 0.57 * target), 1.0);
        }
    }
    COLOR.a *= stage_fade;
}
