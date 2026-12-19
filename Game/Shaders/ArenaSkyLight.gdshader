shader_type canvas_item;
render_mode unshaded;

uniform bool sky_pass;
uniform bool moon;
uniform bool shadows;
uniform float aspect;
uniform vec2 source;
uniform vec2 ray_dir;
uniform vec4 key_color : source_color;
uniform float strength;
// Horizon, soles, and camera anchor normalized to the arena, then world zoom.
uniform vec4 deck;

float hash21(vec2 p) {
    vec3 q = fract(p.xyx * vec3(.1031, .1030, .0973));
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

float band(float x, float lo, float hi, float softness) {
    return smoothstep(lo - softness, lo + softness, x) * (1.0 - smoothstep(hi - softness, hi + softness, x));
}

float moon_surface(vec2 p) {
    vec2 q = p * 5.;
    vec2 cell = floor(q);
    vec2 offset = vec2(hash21(cell), hash21(cell + 21.)) * .48 + .26;
    float crater = 1. - smoothstep(.12, .28, length(fract(q) - offset));
    float basins = smoothstep(.18, .52, length(p - vec2(-.29,-.34))) *
        smoothstep(.11, .42, length(p - vec2(.35,-.24))) *
        smoothstep(.05, .28, length(p - vec2(-.49,.11)));
    float limb = smoothstep(.72, 1., length(p));
    return .91 - .12 * crater - .23 * (1. - basins) - .29 * limb;
}

vec4 sky(vec2 uv, vec2 to_light) {
    float d = length(to_light);
    float r = moon ? .031 : .029;
    vec2 local = to_light / r;
    float disc = 1.0 - smoothstep(r - .001, r + .001, d);
    float halo = exp(-d * (moon ? 10.0 : 5.2));
    vec3 tint = moon ? vec3(.028, .086, .23) : vec3(.19, .67, 1.);
    float alpha = (moon ? .58 : .35) * (1. - smoothstep(0., .48, uv.y));
    vec3 emission = key_color.rgb * (halo * .72 + .48 * exp(-d * 31.));
    vec3 disk_color = vec3(1., 1., .91);
    if (moon) {
        vec2 cell = uv * vec2(aspect, 1.) * 48.;
        float st = hash21(floor(cell));
        float star = (1. - smoothstep(.016, .095, length(fract(cell) - vec2(st, fract(st*73.))))) * step(.87, st);
        emission += star * vec3(.7, .86, 1.) * (1. - halo);
        if (disc > 0.) disk_color = mix(vec3(.29,.52,.75), vec3(1.), moon_surface(local));
    } else {
        emission += vec3(1.,.91,.56) * .46 * exp(-d * 9.);
        disk_color = vec3(1.,.995,.97);
    }
    float glow = min(1., max(emission.r, emission.b) * strength);
    vec3 col = mix(tint, key_color.rgb, glow * .89);
    col = mix(col, disk_color, disc * min(strength * 2., 1.));
    return vec4(col, max(alpha, max(glow, disc * min(strength * 2., 1.))));
}

vec4 courtyard(vec2 uv, vec2 to_light) {
    float horizon = deck.x;
    float depth = (uv.y - horizon) / max(.08, deck.y - horizon);
    float floor_mask = smoothstep(-.03, .025, depth);
    float haze = exp(-abs(uv.y - horizon) * 12.);
    float d = length(to_light);
    float reach = max(.0, dot(ray_dir, to_light));
    float axis = dot(to_light, vec2(ray_dir.y, -ray_dir.x)) / (.42 + reach);
    // Broad skylight broken by the girders above the yard.
    float shafts = .29 * band(axis, -.43, .2, .17) + .35 * band(axis, -.26, -.11, .035)
                 + .23 * band(axis, -.065, .10, .023) + .28 * band(axis, .18, .38, .042)
                 + .23 * band(axis, -.51, -.48, .014);
    float scatter = (.53 * exp(-d * 4.9) + shafts * .49 * exp(-reach * 1.75)) * (1. - floor_mask);
    // Low-angle glare is confined to the source, never the fighter silhouettes.
    float glare = exp(-abs(to_light.y) * 100. - abs(to_light.x) * 6.) * (moon ? .08 : .38);
    // Anchor each patch of direct light in world coordinates as the camera travels.
    float x = (uv.x - deck.z) * aspect / max(deck.w, .16);
    float slope = ray_dir.x * .58;
    float u = x - slope * depth;
    float edge = (moon ? .044 : .017) + .009 * max(0., depth);
    float open = .82 * band(u, -1.18, -.31, edge) + band(u, -.24, .19, edge)
               + .74 * band(u, .24, .36, edge) + .69 * band(u, .65, 1.06, edge);
    float pools = shadows ? open : .85;
    float falloff = exp(-abs(depth - .64) * .72);
    float glint = exp(-abs(u + .60) * 5.) * falloff;
    float floor_light = floor_mask * (pools * (.36 + .64 * falloff) + glint * .67);
    floor_light *= smoothstep(-.025, .21, depth);
    vec3 air = moon ? vec3(.31,.58,.94) : vec3(1.,.88,.63);
    vec3 color = mix(air, key_color.rgb, clamp(scatter * 2. + floor_mask, 0., 1.));
    float alpha = haze * (moon ? .12 : .15)
        + strength * (glare + scatter * (moon ? .67 : .96) + floor_light * (moon ? .20 : .34));
    return vec4(color, clamp(alpha, 0., .66));
}

void fragment() {
    vec2 ray = (UV - source) * vec2(aspect, 1.);
    if (sky_pass) {
        COLOR = sky(UV, ray);
    } else {
        COLOR = courtyard(UV, ray);
    }
}
