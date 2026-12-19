shader_type canvas_item;

uniform float progress : hint_range(0.0, 1.0) = 0.0;
uniform float ring_width = 0.085;
uniform vec4 ring_color : source_color = vec4(1.0, 0.90, 0.68, 0.92);

void fragment() {
    vec2 centered = UV - vec2(0.5);
    float dist = length(centered);
    float radius = mix(0.05, 0.46, progress);
    float half_w = ring_width * (1.0 - progress * 0.65);
    float ring = 1.0 - smoothstep(half_w * 0.35, half_w, abs(dist - radius));
    float inner_flare = (1.0 - smoothstep(0.0, radius, dist)) * (1.0 - progress) * 0.22;
    float fade = pow(max(0.0, 1.0 - progress), 1.45);
    float alpha = clamp((ring + inner_flare) * fade * ring_color.a, 0.0, 1.0);
    COLOR = vec4(ring_color.rgb, alpha);
}
