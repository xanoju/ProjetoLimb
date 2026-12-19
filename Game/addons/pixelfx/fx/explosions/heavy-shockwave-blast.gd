extends "../../core/effect.gd"

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE

static var meta := {
	"name": "Heavy shockwave blast",
	"desc": "High-intensity finisher blast: 1-frame implosion anticipation, 2-frame blinding white core, 1px shockwave ring, stratified fire, and hollow smoke.",
	"tags": ["explosion", "heavy", "shockwave", "finisher", "fire", "one-shot"],
	"size": [64, 64],
	"origin": [32, 32],
	"duration": 0.55,
	"loop": false,
	"fps": 22,
	"bg": "dark",
	"options": {"palette": Px.PAL.fire, "seed": 1},
}

const ANTICIPATION_END := 0.045  # 1 frame @ 22 fps
const FLASH_END := 0.135         # 2 frames (~0.09s freeze) total white core
const CLEAR_END := 0.525

var o: Dictionary
var C: Array
var SMOKE_DARK: int
var SMOKE_MID: int
var R: Px.Rng
var implosion_pts: Array
var smoke_lobes: Array
var t := 0.0


func create(o_: Dictionary) -> void:
	o = o_
	C = Px.fit(o.palette, 8)
	SMOKE_DARK = Px.mix(Px.hex("#2f323d"), C[1], 0.18)
	SMOKE_MID = Px.mix(Px.hex("#535869"), C[2], 0.22)
	R = Px.Rng.new(o.seed)
	t = 0.0

	implosion_pts = []
	for i in 14:
		var ang := (float(i) / 14.0) * TAU + R.range(-0.18, 0.18)
		var r0 := R.range(13.0, 21.0)
		implosion_pts.append({"ang": ang, "r0": r0})

	smoke_lobes = []
	for i in 6:
		var ang := (float(i) / 6.0) * TAU + R.range(-0.25, 0.25)
		var dist := R.range(7.0, 14.0)
		smoke_lobes.append({
			"cx": cos(ang) * dist,
			"cy": sin(ang) * dist,
			"r0": R.range(5.0, 6.5),
			"r1": R.range(8.5, 11.5),
			"hx_off": R.range(-1.4, 1.4),
			"hy_off": R.range(-1.4, 1.4),
			"delay": 0.16 + R.range(0.0, 0.04),
			"life": R.range(0.28, 0.35),
		})


func update(dt: float) -> void:
	t += dt


func draw(p: Px.Painter) -> void:
	if t >= CLEAR_END:
		return

	var frame_idx := floori(t * 22.0 + 1e-4)

	# Frame 0: rapid 1px implosion anticipation converging toward center
	if t < ANTICIPATION_END:
		var u := Px.clamp(t / ANTICIPATION_END)
		for pt: Dictionary in implosion_pts:
			var r: float = Px.lerp(pt.r0, 3.0, u * u)
			var sx := clampf(cos(pt.ang) * r, -27.0, 27.0)
			var sy := clampf(sin(pt.ang) * r, -27.0, 27.0)
			p.px(sx, sy, C[6] if u > 0.5 else C[4])
		p.circle(0.0, 0.0, 3.2, C[5])
		p.px(0.0, 0.0, WHITE)
		p.glow(0.0, 0.0, 7.0, C[5], 0.55)
		return

	# Frames 1-2 (0.09s freeze): total blinding white core flash
	if t < FLASH_END:
		var is_first := t < ANTICIPATION_END + 0.045
		p.circle(0.0, 0.0, 14.5 if is_first else 16.5, C[5])
		p.circle(0.0, 0.0, 11.5 if is_first else 12.5, WHITE)
		Px.sparkle(p, 0.0, 0.0, 11.0, C[6], WHITE, 0.65)
		p.glow(0.0, 0.0, 15.0, WHITE, 0.90)
		p.glow(0.0, 0.0, 17.0, C[4], 0.60)

	# Expanding 1px circular shockwave ring reaching near canvas border
	var blast_u := Px.clamp((t - ANTICIPATION_END) / 0.30)
	if blast_u < 1.0:
		var ring_r := Px.lerp(7.0, 28.0, 1.0 - pow(1.0 - blast_u, 2.4))
		var ring_rem := 1.0 - blast_u
		var steps := ceili(ring_r * TAU * 1.15)
		for i in steps:
			var a := (float(i) / float(steps)) * TAU
			var rx := clampf(cos(a) * ring_r, -29.0, 29.0)
			var ry := clampf(sin(a) * ring_r, -29.0, 29.0)
			if blast_u < 0.35 or Px.rand(i, frame_idx, int(o.seed)) > blast_u * 0.68:
				p.dot(rx, ry, WHITE if blast_u < 0.25 else C[5], Px.clamp(ring_rem * 1.25))

	# Stratified main fire mass (white -> yellow -> orange -> dark red)
	if t >= ANTICIPATION_END + 0.02 and t < 0.36:
		var fu := Px.clamp((t - (ANTICIPATION_END + 0.02)) / 0.30)
		var frem := 1.0 - fu
		var fease := 1.0 - pow(1.0 - fu, 2.1)
		var outer_r := Px.lerp(12.0, 21.0, fease)
		var hole_r := 0.0 if fu < 0.35 else outer_r * Px.clamp((fu - 0.35) / 0.65) * 0.92
		p.shade(-24.0, -24.0, 24.0, 24.0, func(px: float, py: float, out: Px.Painter.Out):
			var ang := atan2(py, px)
			var lobe := sin(ang * 5.0 + float(o.seed) * 1.7) * 2.0 + cos(ang * 3.0 - float(o.seed)) * 1.4
			var dist := sqrt(px * px + py * py)
			var eff_outer := outer_r + lobe
			if dist > eff_outer or dist < hole_r:
				return
			var norm := dist / maxf(1.0, eff_outer)
			var col: int
			if norm < 0.28 and frem > 0.60:
				col = WHITE
			elif norm < 0.52 and frem > 0.40:
				col = C[5]
			elif norm < 0.78 and frem > 0.22:
				col = C[3]
			else:
				col = C[1]
			out.c = col
			out.a = 1.0 if frem > 0.45 else Px.clamp(frem / 0.45)
		)

	# Hollow residual smoke cloud dissipating cleanly across remaining frames
	var active := []
	for sm: Dictionary in smoke_lobes:
		var age: float = t - sm.delay
		if age < 0.0 or age >= sm.life:
			continue
		var u := Px.clamp(age / sm.life)
		var ease := 1.0 - pow(1.0 - u, 1.9)
		var r: float = Px.lerp(sm.r0, sm.r1, ease)
		var hr := 0.0 if u < 0.30 else r * Px.clamp((u - 0.30) / 0.70) * 0.95
		active.append({
			"cx": sm.cx * (0.7 + 0.5 * ease),
			"cy": sm.cy * (0.7 + 0.5 * ease),
			"r": r,
			"hx": sm.cx * (0.7 + 0.5 * ease) + sm.hx_off,
			"hy": sm.cy * (0.7 + 0.5 * ease) + sm.hy_off,
			"hr": hr,
			"rem": 1.0 - u,
		})

	if not active.is_empty():
		p.shade(-28.0, -28.0, 28.0, 28.0, func(px: float, py: float, out: Px.Painter.Out):
			var best_d := 999.0
			var best_sm: Dictionary = active[0]
			for sm: Dictionary in active:
				var d_out: float = sqrt((px - sm.cx) * (px - sm.cx) + (py - sm.cy) * (py - sm.cy)) - sm.r
				var d_final := maxf(d_out, -(sqrt((px - sm.hx) * (px - sm.hx) + (py - sm.hy) * (py - sm.hy)) - sm.hr)) if sm.hr > 0.4 else d_out
				if d_final < best_d:
					best_d = d_final
					best_sm = sm
			if best_d > 0.0:
				return
			var rem: float = best_sm.rem
			out.c = SMOKE_MID if rem > 0.55 else SMOKE_DARK
			out.a = Px.clamp(rem * 1.2)
		)
