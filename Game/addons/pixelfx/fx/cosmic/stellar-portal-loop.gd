extends RefCounted

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE
const COSMIC_PAL := ["#120926", "#2a1252", "#59219c", "#b836cc", "#3eb8ff", "#9cecff", "#ffe082", "#ffffff"]

static var meta := {
	"name": "Stellar portal loop",
	"desc": "Isometric elliptical dimensional portal: clockwise-rotating blinking 1px micro-stars around a deep vacuum center with scintillating edge stardust.",
	"tags": ["cosmic", "portal", "stellar", "space", "loop", "magic"],
	"size": [64, 64],
	"origin": [32, 32],
	"duration": 1.0,
	"loop": true,
	"fps": 24,
	"bg": "dark",
	"options": {"palette": COSMIC_PAL, "seed": 1},
}


static func draw(p: Px.Painter, t: float, o: Dictionary) -> void:
	var C := Px.fit(o.palette, 8)
	var D := float(meta.duration)
	var phase := Px.wrap(t / D, 1.0)
	var frame_idx := floori(phase * float(meta.fps) + 1e-4)

	var rx := 21.0
	var ry := 10.5
	var tilt := -0.22

	# 1) Deep vacuum center void + subtle dark blue/violet light aura
	p.ellipse(0.0, 0.0, 14.5, 6.8, C[0], 0.92)
	p.glow(0.0, 0.0, 12.0, C[1], 0.45)
	p.glow(0.0, 0.0, 7.0, C[2], 0.28)

	# 2) Clockwise-rotating elliptical ring of alternating blinking 1px micro-stars
	var star_count := 28
	for i in star_count:
		var base_a := (float(i) / float(star_count)) * TAU
		var a := base_a + phase * TAU
		var rad_j := 1.0 + 0.06 * sin(base_a * 5.0 + float(o.seed))
		var ex := cos(a) * rx * rad_j
		var ey := sin(a) * ry * rad_j
		var px := clampf(ex * cos(tilt) - ey * sin(tilt), -26.0, 26.0)
		var py := clampf(ex * sin(tilt) + ey * cos(tilt), -26.0, 26.0)

		var blink := 0.5 + 0.5 * sin(phase * TAU * 3.0 + float(i) * 1.7 + float(o.seed))
		var col: int
		if blink > 0.84:
			col = WHITE
		elif blink > 0.60:
			col = C[6] if (i % 3 == 0) else C[5]
		elif blink > 0.35:
			col = C[4] if (i % 2 == 0) else C[3]
		else:
			col = C[2]

		p.dot(px, py, col, 0.45 + 0.55 * blink)
		if blink > 0.72:
			p.glow(px, py, 3.2, C[4] if (i % 2 == 0) else C[3], 0.38 * blink)

	# Subtle inner & outer faint orbital rim dots
	var rim_count := 16
	for i in rim_count:
		var a := (float(i) / float(rim_count)) * TAU - phase * TAU * 0.5
		var ex := cos(a) * (rx - 3.5)
		var ey := sin(a) * (ry - 2.0)
		var px := clampf(ex * cos(tilt) - ey * sin(tilt), -25.0, 25.0)
		var py := clampf(ex * sin(tilt) + ey * cos(tilt), -25.0, 25.0)
		if (i + frame_idx) % 2 == 0:
			p.dot(px, py, C[2], 0.65)

	# 3) Scintillating 1px stardust particles escaping from portal edges
	Px.cycle(t, D, 16, o.seed, func(g: Px.Rng): return g.range(0.32, 0.58), func(age: float, life: float, g: Px.Rng, idx: int):
		var u := Px.clamp(age / life)
		var rem := 1.0 - u
		var a := g.range(0.0, TAU)
		var ex := cos(a) * (rx + u * g.range(2.5, 6.0))
		var ey := sin(a) * (ry + u * g.range(2.0, 5.0))
		var sx := clampf(ex * cos(tilt) - ey * sin(tilt), -27.0, 27.0)
		var sy := clampf(ex * sin(tilt) + ey * cos(tilt) - u * 3.5, -27.0, 27.0)
		var col: int = WHITE if rem > 0.72 else (C[6] if (idx % 3 == 0 and rem > 0.40) else (C[5] if rem > 0.35 else C[3]))
		p.dot(sx, sy, col, 1.0 if rem > 0.45 else Px.clamp(rem / 0.45))
		if rem > 0.50:
			p.glow(sx, sy, 2.2, C[4], 0.25 * rem)
	)
