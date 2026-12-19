extends RefCounted

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE

static var meta := {
	"name": "Yellow orb idle",
	"desc": "Stationary pulsing yellow-gold electric orb with orbiting 1px crackling arcs and dithered 1px micro-sparks.",
	"tags": ["lightning", "electric", "orb", "idle", "loop", "aura", "gold"],
	"size": [48, 48],
	"origin": [24, 24],
	"duration": 0.8,
	"loop": true,
	"fps": 24,
	"bg": "dark",
	"options": {"palette": Px.PAL.gold, "seed": 1},
}


static func draw(p: Px.Painter, t: float, o: Dictionary) -> void:
	var C := Px.fit(o.palette, 8)
	var D := float(meta.duration)
	var phase := Px.wrap(t / D, 1.0)
	var frame_idx := floori(phase * float(meta.fps) + 1e-4)
	var pulse := 0.5 + 0.5 * sin(phase * TAU * 2.0)

	# 1) Orbiting 1px crackling arcs around the circumference (seeded per loop frame)
	var r := Px.rng(o.seed, 11, frame_idx)
	var base_rot := phase * TAU
	for i in 3:
		var a0 := base_rot + (float(i) / 3.0) * TAU + r.range(-0.22, 0.22)
		var rad := 8.5 + 2.2 * sin(phase * TAU * 3.0 + float(i) * 2.1)
		var span := r.range(0.75, 1.25)
		var pts := []
		var steps := 5
		for s in steps + 1:
			var u := float(s) / float(steps)
			var ang := a0 + u * span
			var jitter_r := rad + (r.range(-1.6, 1.6) if (s > 0 and s < steps) else 0.0)
			pts.append([clampf(cos(ang) * jitter_r, -18.0, 18.0), clampf(sin(ang) * jitter_r, -18.0, 18.0)])
		for s in steps:
			var col: int = C[6] if (s == 2 and r.chance(0.5)) else C[4]
			p.line(pts[s][0], pts[s][1], pts[s + 1][0], pts[s + 1][1], col)
		var mid: Array = pts[2]
		p.glow(mid[0], mid[1], 4.5, C[4], 0.45)

	# 2) Micro-sparks of 1px drifting outward and dissipating with ordered dithering
	Px.cycle(t, D, 14, o.seed, func(g: Px.Rng): return g.range(0.28, 0.55), func(age: float, life: float, g: Px.Rng, _i: int):
		var u := Px.clamp(age / life)
		var rem := 1.0 - u
		var ang := g.range(0.0, TAU)
		var dist := 5.0 + (1.0 - rem * rem) * g.range(7.0, 13.0)
		var sx := clampf(cos(ang) * dist, -20.0, 20.0)
		var sy := clampf(sin(ang) * dist, -20.0, 20.0)
		var col: int = WHITE if rem > 0.72 else (C[6] if rem > 0.45 else (C[5] if rem > 0.22 else C[3]))
		var a := 1.0 if rem > 0.48 else Px.clamp(rem / 0.48)
		p.dot(sx, sy, col, a)
		if rem > 0.45:
			p.glow(sx, sy, 2.2, C[4], 0.28 * rem)
	)

	# 3) Pulsing circular yellow/white core
	var core_r := 4.4 + 0.8 * pulse
	p.circle(0.0, 0.0, core_r, C[3])
	p.circle(0.0, 0.0, core_r - 1.1, C[5])
	p.circle(0.0, 0.0, core_r - 2.3, C[6] if pulse < 0.75 else WHITE)
	p.px(0.0, 0.0, WHITE)
	if pulse > 0.65:
		Px.sparkle(p, 0.0, 0.0, 3.2, C[5], C[6], 0.45)

	# Tight additive golden-white glow inside 48x48
	p.glow(0.0, 0.0, 9.5, C[4], 0.55 + 0.20 * pulse)
	p.glow(0.0, 0.0, 4.0, WHITE, 0.35 + 0.25 * pulse)
