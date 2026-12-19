extends "../../core/effect.gd"

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE

static var meta := {
	"name": "Ground slam eruption",
	"desc": "Ground-anchored explosion: flat ground flash, 45-deg conical column of fire and 1-2px debris, plus left/right low dust waves.",
	"tags": ["explosion", "ground", "slam", "eruption", "fire", "one-shot"],
	"size": [64, 48],
	"origin": [32, 42],
	"duration": 0.48,
	"loop": false,
	"fps": 24,
	"bg": "ground",
	"options": {"palette": Px.PAL.fire, "seed": 1},
}

const FLASH_END := 0.084
const CLEAR_END := 0.455

var o: Dictionary
var C: Array
var DUST_DARK: int
var DUST_LIGHT: int
var R: Px.Rng
var debris: Array
var plumes: Array
var t := 0.0


func create(o_: Dictionary) -> void:
	o = o_
	C = Px.fit(o.palette, 8)
	DUST_DARK = Px.mix(Px.hex("#3b3d4a"), C[1], 0.18)
	DUST_LIGHT = Px.mix(Px.hex("#7a7e8f"), C[2], 0.22)
	R = Px.Rng.new(o.seed)
	t = 0.0

	# 5 asymmetrical seeded fire plumes erupting upward in a ~45-deg fan
	plumes = [
		{"cx": R.range(-1.5, 1.5), "cy": -8.0, "dx": R.range(-2.0, 2.0), "dy": -18.0, "r0": 5.5, "r1": 8.5, "hx": R.range(-1.5, 1.5), "hy": -1.2, "delay": 0.02, "life": 0.30},
		{"cx": -4.0, "cy": -5.0, "dx": R.range(-13.0, -9.0), "dy": R.range(-14.0, -10.0), "r0": 4.0, "r1": 6.8, "hx": -1.4, "hy": -0.8, "delay": 0.04, "life": 0.27},
		{"cx": 4.0, "cy": -5.5, "dx": R.range(9.0, 13.0), "dy": R.range(-15.0, -11.0), "r0": 4.2, "r1": 7.2, "hx": 1.4, "hy": -0.8, "delay": 0.03, "life": 0.29},
		{"cx": R.range(-2.0, 2.0), "cy": -13.0, "dx": R.range(-3.0, 3.0), "dy": -17.0, "r0": 3.5, "r1": 6.0, "hx": 0.8, "hy": -1.4, "delay": 0.06, "life": 0.26},
		{"cx": 0.0, "cy": -3.5, "dx": 0.0, "dy": -5.0, "r0": 5.2, "r1": 6.5, "hx": 0.0, "hy": 0.5, "delay": 0.00, "life": 0.20},
	]

	debris = []
	for i in 16:
		var ang := deg_to_rad(R.range(-132.0, -48.0))
		var sp := R.range(48.0, 105.0)
		debris.append({
			"x": R.range(-5.0, 5.0),
			"y": R.range(-3.0, 0.0),
			"vx": cos(ang) * sp,
			"vy": sin(ang) * sp,
			"age": 0.0,
			"life": R.range(0.22, 0.36),
			"big": R.chance(0.35),
		})


func update(dt: float) -> void:
	t += dt
	for d: Dictionary in debris:
		if t < 0.03:
			continue
		d.age += dt
		if d.age >= d.life:
			continue
		d.vy += 260.0 * dt
		d.x = Px.clamp(d.x + d.vx * dt, -28.0, 28.0)
		d.y = Px.clamp(d.y + d.vy * dt, -38.0, 2.0)


func draw(p: Px.Painter) -> void:
	if t >= CLEAR_END:
		return

	# Frames 0-1: flattened horizontal ground flash
	if t < FLASH_END:
		var is_first := t < 0.042
		p.ellipse(0.0, -1.5, 16.0 if is_first else 14.0, 3.2, C[5])
		p.ellipse(0.0, -1.5, 11.0 if is_first else 8.5, 2.0, WHITE)
		p.glow(0.0, -2.0, 10.0, WHITE if is_first else C[6], 0.85)
		p.glow(0.0, -3.0, 12.0, C[4], 0.55)

	# Conical fire column with hollowing top tufts
	var active := []
	for pl: Dictionary in plumes:
		var age: float = t - pl.delay
		if age < 0.0 or age >= pl.life:
			continue
		var u := Px.clamp(age / pl.life)
		var ease := 1.0 - pow(1.0 - u, 2.2)
		var r: float = Px.lerp(pl.r0, pl.r1, ease)
		var hr := 0.0 if u < 0.34 else r * Px.clamp((u - 0.34) / 0.66) * 0.92
		active.append({
			"cx": pl.cx + pl.dx * ease,
			"cy": pl.cy + pl.dy * ease,
			"r": r,
			"hx": pl.cx + pl.dx * ease + pl.hx,
			"hy": pl.cy + pl.dy * ease + pl.hy,
			"hr": hr,
			"rem": 1.0 - u,
		})

	if not active.is_empty():
		p.shade(-25.0, -37.0, 25.0, 2.0, func(px: float, py: float, out: Px.Painter.Out):
			if py > 1.0:
				return
			var best_d := 999.0
			var best_pl: Dictionary = active[0]
			for pl: Dictionary in active:
				var d_out: float = sqrt((px - pl.cx) * (px - pl.cx) + (py - pl.cy) * (py - pl.cy)) - pl.r
				var d_final := maxf(d_out, -(sqrt((px - pl.hx) * (px - pl.hx) + (py - pl.hy) * (py - pl.hy)) - pl.hr)) if pl.hr > 0.4 else d_out
				if d_final < best_d:
					best_d = d_final
					best_pl = pl
			if best_d > 0.0:
				return
			var rem: float = best_pl.rem
			var col: int = C[6] if rem > 0.68 else (C[5] if rem > 0.45 else (C[3] if rem > 0.22 else C[1]))
			out.c = col
			out.a = 1.0 if rem > 0.40 else Px.clamp(rem / 0.40)
		)

	# Two low ground-hugging dust waves racing left and right
	if t >= 0.04 and t < 0.42:
		var wu := Px.clamp((t - 0.04) / 0.38)
		var wrem := 1.0 - wu
		var wease := 1.0 - pow(1.0 - wu, 2.3)
		var dist := Px.lerp(6.0, 25.0, wease)
		var wr := Px.lerp(3.5, 5.2, wease)
		var wa := 1.0 if wrem > 0.45 else Px.clamp(wrem / 0.45)
		for side: float in [-1.0, 1.0]:
			var wx := clampf(side * dist, -27.0, 27.0)
			p.ellipse(wx, -1.8, wr, wr * 0.55, DUST_LIGHT if wrem > 0.5 else DUST_DARK, wa)

	# 1px-2px debris flying up/outward
	for d: Dictionary in debris:
		if d.age <= 0.0 or d.age >= d.life:
			continue
		var rem := 1.0 - Px.clamp(d.age / d.life)
		var col: int = WHITE if rem > 0.72 else (C[5] if rem > 0.40 else C[2])
		var a := 1.0 if rem > 0.45 else Px.clamp(rem / 0.45)
		p.dot(d.x, d.y, col, a)
		if d.big and rem > 0.40:
			p.dot(d.x, d.y + 1.0, C[3], a * 0.85)
