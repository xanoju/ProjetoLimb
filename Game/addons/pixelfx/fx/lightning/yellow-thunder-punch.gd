extends "../../core/effect.gd"

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE

static var meta := {
	"name": "Yellow thunder punch",
	"desc": "Melee yellow-gold thunder punch: 2-frame origin static wind-up, advancing electric fist shockwave with 0.08s pure-white hitframe freeze, and recoiling arcs.",
	"tags": ["lightning", "electric", "punch", "melee", "impact", "directional", "one-shot", "gold"],
	"size": [64, 48],
	"origin": [12, 24],
	"duration": 0.42,
	"loop": false,
	"fps": 30,
	"bg": "dark",
	"options": {"palette": Px.PAL.gold, "seed": 1},
}

const WINDUP_END := 0.066      # 2 frames @ 30 fps concentrated static at origin
const LUNGE_END := 0.100       # rapid punch surge forward
const FREEZE_END := 0.180      # 0.08s freeze on blinding white-hot hitframe
const CLEAR_END := 0.395       # completely empty before duration = 0.42s

var o: Dictionary
var C: Array
var R: Px.Rng
var sparks: Array
var t := 0.0
var _hit_spawned := false


func create(o_: Dictionary) -> void:
	o = o_
	C = Px.fit(o.palette, 8)
	R = Px.Rng.new(o.seed)
	sparks = []
	t = 0.0
	_hit_spawned = false


func _spawn_recoil_sparks() -> void:
	# Lateral & recoiling 1px sparks flying backward/up/down from the punch cone
	for i in 22:
		var on_front := i < 12
		var sx := 36.0 + R.range(-4.0, 4.0) if on_front else R.range(10.0, 32.0)
		var sy := R.range(-8.0, 8.0) if on_front else R.range(-10.0, 10.0)
		var dir_y := -1.0 if sy < 0.0 else 1.0
		var ang := (PI + R.range(-0.95, 0.95)) if not on_front else (dir_y * R.range(1.1, 2.3))
		var sp := R.range(28.0, 72.0)
		sparks.append({
			"x": sx,
			"y": sy,
			"vx": cos(ang) * sp,
			"vy": sin(ang) * sp,
			"age": 0.0,
			"life": R.range(0.12, 0.21),
		})


func update(dt: float) -> void:
	t += dt
	if not _hit_spawned and t >= LUNGE_END:
		_hit_spawned = true
		_spawn_recoil_sparks()

	for s: Dictionary in sparks:
		s.age += dt
		if s.age >= s.life:
			continue
		var drag := exp(-8.0 * dt)
		s.vx *= drag
		s.vy *= drag
		s.x = Px.clamp(s.x + s.vx * dt, -9.0, 49.0)
		s.y = Px.clamp(s.y + s.vy * dt, -20.0, 20.0)


func draw(p: Px.Painter) -> void:
	if t >= CLEAR_END:
		return

	var frame_idx := floori(t * 30.0 + 1e-4)
	var r := Px.rng(o.seed, 41, frame_idx)

	# Phase 1: 2 frames of concentrated static wind-up at origin (0, 0)
	if t < WINDUP_END:
		var u := Px.clamp(t / WINDUP_END)
		for i in 5:
			var a := (float(i) / 5.0) * TAU + r.range(-0.4, 0.4)
			var rad := 7.0 - 2.5 * u
			var x0 := clampf(cos(a) * rad, -9.0, 9.0)
			var y0 := clampf(sin(a) * rad, -10.0, 10.0)
			p.line(x0, y0, x0 * 0.4 + r.range(-1.5, 1.5), y0 * 0.4 + r.range(-1.5, 1.5), C[4])
			p.line(x0 * 0.4, y0 * 0.4, 0.0, 0.0, C[6] if u > 0.4 else C[5])
		p.circle(0.0, 0.0, 2.2 if u > 0.4 else 1.5, C[5])
		p.px(0.0, 0.0, WHITE)
		p.glow(0.0, 0.0, 7.0, C[4], 0.60 + 0.25 * u)
		return

	# Phase 2: Surge + 0.08s Freeze at peak fist/cone shockwave
	if t < FREEZE_END:
		var surge := Px.clamp((t - WINDUP_END) / (LUNGE_END - WINDUP_END))
		var in_freeze := t >= LUNGE_END
		var tip_x := Px.lerp(12.0, 41.0, 1.0 - (1.0 - surge) * (1.0 - surge))
		var back_x := Px.lerp(2.0, 14.0, surge)
		var half_h := Px.lerp(6.5, 12.5, surge)

		# Directional fist-cone shockwave silhouette (blunt electric knuckle front + swept cone)
		var knuckle_x := tip_x - 4.0
		var cone := [
			[back_x + 2.0, -half_h * 0.36],
			[knuckle_x - 2.0, -half_h * 0.92],
			[tip_x - 1.0, -half_h * 0.56],
			[tip_x + 3.0, -half_h * 0.18],
			[tip_x + 3.0, half_h * 0.18],
			[tip_x - 1.0, half_h * 0.56],
			[knuckle_x - 2.0, half_h * 0.92],
			[back_x + 2.0, half_h * 0.36],
		]
		# Dark amber/gold outer rim + bright yellow body + blinding pure-white knuckle core
		p.poly(cone, C[3])
		var inner_cone := [
			[back_x + 5.0, -half_h * 0.24],
			[knuckle_x - 1.0, -half_h * 0.66],
			[tip_x - 1.5, -half_h * 0.36],
			[tip_x + 1.5, 0.0],
			[tip_x - 1.5, half_h * 0.36],
			[knuckle_x - 1.0, half_h * 0.66],
			[back_x + 5.0, half_h * 0.24],
		]
		p.poly(inner_cone, C[5] if not in_freeze else C[6])

		# Blinding pure-white core concentrated at the knuckle front
		var core_poly := [
			[knuckle_x - 5.0, -half_h * 0.22],
			[knuckle_x, -half_h * 0.48],
			[tip_x - 1.0, -half_h * 0.24],
			[tip_x + 0.5, 0.0],
			[tip_x - 1.0, half_h * 0.24],
			[knuckle_x, half_h * 0.48],
			[knuckle_x - 5.0, half_h * 0.22],
		]
		p.poly(core_poly, WHITE)

		# Ribbed electric shockwave crescent behind the fist for crisp pixel-art punch depth
		p.arc(knuckle_x - 3.0, 0.0, half_h * 0.78, 1.5, -1.15, 1.15, WHITE if in_freeze else C[6], 0.92)

		# Crisp lateral lightning wings snapping off the top & bottom edges
		for side: float in [-1.0, 1.0]:
			var wx0 := knuckle_x - 3.0
			var wy0 := side * (half_h - 1.0)
			var wx1 := wx0 - r.range(4.0, 8.0)
			var wy1 := wy0 + side * r.range(3.0, 5.5)
			p.line(wx0, wy0, wx1, wy1, C[6] if in_freeze else C[5])
			p.line(wx1, wy1, wx1 - 3.5, wy1 + side * 1.5, C[4])

		# Speed streaks behind fist + impact starburst
		p.line(0.0, -3.0, back_x + 2.0, -2.0, C[5])
		p.line(0.0, 3.0, back_x + 2.0, 2.0, C[5])
		if in_freeze:
			Px.sparkle(p, tip_x + 1.0, 0.0, 6.0, C[5], WHITE, 0.55)
			p.glow(tip_x, 0.0, 8.5, WHITE, 0.85)
		p.glow((back_x + tip_x) * 0.5, 0.0, 9.0, C[4], 0.70)

	# Phase 3: Dissipation with recoiling lateral arcs + ordered dithering
	else:
		var u := Px.clamp((t - FREEZE_END) / (CLEAR_END - FREEZE_END))
		var rem := 1.0 - u
		if rem > 0.15:
			var recoil_x := Px.lerp(36.0, 16.0, u)
			var spread_y := Px.lerp(11.0, 18.0, u)
			var a := Px.clamp(rem * 1.15)
			for side: float in [-1.0, 1.0]:
				var x0 := clampf(recoil_x + 4.0, -9.0, 48.0)
				var y0 := clampf(side * (spread_y * 0.45), -19.0, 19.0)
				var xm := clampf(recoil_x - 4.0 + r.range(-1.5, 1.5), -9.0, 48.0)
				var ym := clampf(side * (spread_y * 0.82), -19.0, 19.0)
				var x1 := clampf(recoil_x - 12.0, -9.0, 48.0)
				var y1 := clampf(side * spread_y, -19.0, 19.0)
				var col: int = C[5] if rem > 0.55 else (C[4] if rem > 0.30 else C[2])
				p.line(x0, y0, xm, ym, col, a)
				p.line(xm, ym, x1, y1, C[3] if rem < 0.5 else col, a * 0.85)
				p.glow(xm, ym, 4.5, C[4], 0.35 * rem)

	# 1px recoiling sparks with ordered dithering
	for s: Dictionary in sparks:
		if s.age >= s.life:
			continue
		var rem := 1.0 - Px.clamp(s.age / s.life)
		var col: int = WHITE if rem > 0.70 else (C[6] if rem > 0.45 else (C[5] if rem > 0.22 else C[3]))
		var a := 1.0 if rem > 0.45 else Px.clamp(rem / 0.45)
		p.dot(s.x, s.y, col, a)
		if rem > 0.45:
			p.glow(s.x, s.y, 2.2, C[4], 0.28 * rem)
