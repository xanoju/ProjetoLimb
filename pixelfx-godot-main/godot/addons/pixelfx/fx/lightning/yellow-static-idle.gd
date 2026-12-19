extends RefCounted

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE

static var meta := {
	"name": "Yellow static idle",
	"desc": "Looping residual yellow static electricity: 1px thin filaments and crackling snaps flickering rapidly in the light layer with no solid core.",
	"tags": ["lightning", "electric", "static", "idle", "loop", "aura", "gold"],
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

	# Staggered evenly around the loop so every frame has 2-4 crisp 1px filaments crackling (no dead gaps)
	var count := 14
	for idx in count:
		var g := Px.rng(o.seed, idx + 1, 911)
		var born := (float(idx) / float(count)) * D + g.range(-0.02, 0.02)
		var life := g.range(0.11, 0.18)
		var age := fmod(fmod(t - born, D) + D, D)
		if age >= life:
			continue

		var rem := 1.0 - Px.clamp(age / life)
		var cx := g.range(-13.0, 13.0)
		var cy := g.range(-13.0, 13.0)
		var ang := g.range(0.0, TAU)
		var ln := g.range(6.5, 13.0)

		var sub_step := floori(age * float(meta.fps))
		var fr := Px.rng(o.seed, idx * 31 + 7, sub_step)
		var p0x := clampf(cx - cos(ang) * ln * 0.5, -19.0, 19.0)
		var p0y := clampf(cy - sin(ang) * ln * 0.5, -19.0, 19.0)
		var p3x := clampf(cx + cos(ang) * ln * 0.5, -19.0, 19.0)
		var p3y := clampf(cy + sin(ang) * ln * 0.5, -19.0, 19.0)
		var nx := -sin(ang)
		var ny := cos(ang)
		var j1 := fr.range(-3.2, 3.2)
		var j2 := fr.range(-3.2, 3.2)
		var p1x := clampf(Px.lerp(p0x, p3x, 0.35) + nx * j1, -19.0, 19.0)
		var p1y := clampf(Px.lerp(p0y, p3y, 0.35) + ny * j1, -19.0, 19.0)
		var p2x := clampf(Px.lerp(p0x, p3x, 0.68) + nx * j2, -19.0, 19.0)
		var p2y := clampf(Px.lerp(p0y, p3y, 0.68) + ny * j2, -19.0, 19.0)

		var hot := rem > 0.58 and ((sub_step + idx) % 2 == 0)
		var col: int = WHITE if hot else (C[6] if rem > 0.45 else (C[5] if rem > 0.22 else C[3]))
		var a := 1.0 if rem > 0.40 else Px.clamp(rem / 0.40)

		p.line(p0x, p0y, p1x, p1y, C[4] if hot else col, a)
		p.line(p1x, p1y, p2x, p2y, col, a)
		p.line(p2x, p2y, p3x, p3y, C[4] if hot else col, a)

		# Rapid additive light flash along the filament
		p.glow(p1x, p1y, 4.0, WHITE if hot else C[5], (0.68 if hot else 0.42) * rem)
		p.glow(p2x, p2y, 3.5, C[4], 0.38 * rem)

	# Tiny 1px static pops distributed around the loop
	var pop_count := 12
	for idx in pop_count:
		var g := Px.rng(int(o.seed) + 99, idx + 1, 733)
		var born := (float(idx) / float(pop_count)) * D
		var life := g.range(0.07, 0.12)
		var age := fmod(fmod(t - born, D) + D, D)
		if age >= life:
			continue
		var rem := 1.0 - Px.clamp(age / life)
		var sx := clampf(g.range(-16.0, 16.0), -19.0, 19.0)
		var sy := clampf(g.range(-16.0, 16.0), -19.0, 19.0)
		p.dot(sx, sy, WHITE if rem > 0.6 else C[5], rem)
		p.glow(sx, sy, 2.5, C[4], 0.35 * rem)
