extends "../../core/effect.gd"

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE

static var meta := {
	"name": "Yellow orb projectile",
	"desc": "Compact yellow-gold electric orb accelerating left-to-right with zigzag arc trail, ending in a 0.06s pure-white impact flash.",
	"tags": ["lightning", "electric", "orb", "projectile", "impact", "directional", "one-shot", "gold"],
	"size": [64, 32],
	"origin": [10, 16],
	"duration": 0.40,
	"loop": false,
	"fps": 30,
	"bg": "dark",
	"options": {"palette": Px.PAL.gold, "seed": 1},
}

const TRAVEL_END := 0.160      # ease-in rush from x=0 to x=45
const FREEZE_END := 0.220      # 0.06s freeze / hitstop on pure-white impact flash
const CLEAR_END := 0.375       # clean fade before duration = 0.40s
const START_X := 0.0
const TARGET_X := 45.0

var o: Dictionary
var C: Array
var R: Px.Rng
var sparks: Array
var t := 0.0
var _impact_spawned := false


func create(o_: Dictionary) -> void:
	o = o_
	C = Px.fit(o.palette, 8)
	R = Px.Rng.new(o.seed)
	sparks = []
	t = 0.0
	_impact_spawned = false


func _spawn_trail_spark(x: float, y: float) -> void:
	sparks.append({
		"x": clampf(x, -8.0, 50.0),
		"y": clampf(y, -12.0, 12.0),
		"vx": R.range(-42.0, -10.0),
		"vy": R.range(-26.0, 26.0),
		"age": 0.0,
		"life": R.range(0.11, 0.18),
	})


func _spawn_impact_burst() -> void:
	for i in 16:
		var ang := R.range(-2.3, 2.3)
		var sp := R.range(24.0, 62.0)
		sparks.append({
			"x": TARGET_X + R.range(-1.5, 1.5),
			"y": R.range(-2.0, 2.0),
			"vx": cos(ang) * sp,
			"vy": sin(ang) * sp,
			"age": 0.0,
			"life": R.range(0.10, 0.16),
		})


func update(dt: float) -> void:
	t += dt
	if t < TRAVEL_END and R.chance(75.0 * dt):
		var u := Px.clamp(t / TRAVEL_END)
		var orb_x := Px.lerp(START_X, TARGET_X, u * u)
		_spawn_trail_spark(orb_x - 2.0, R.range(-2.5, 2.5))

	if not _impact_spawned and t >= TRAVEL_END:
		_impact_spawned = true
		_spawn_impact_burst()

	for s: Dictionary in sparks:
		s.age += dt
		if s.age >= s.life:
			continue
		var drag := exp(-8.5 * dt)
		s.vx *= drag
		s.vy *= drag
		s.x = Px.clamp(s.x + s.vx * dt, -8.0, 51.0)
		s.y = Px.clamp(s.y + s.vy * dt, -13.0, 13.0)


func draw(p: Px.Painter) -> void:
	if t >= CLEAR_END:
		return

	var frame_idx := floori(t * 30.0 + 1e-4)
	var r := Px.rng(o.seed, 23, frame_idx)

	# Phase 1: Ease-in advancing orb + trailing horizontal zigzag arcs
	if t < TRAVEL_END:
		var u := Px.clamp(t / TRAVEL_END)
		var ease_in := u * u
		var orb_x := Px.lerp(START_X, TARGET_X, ease_in)
		var orb_y := sin(u * PI * 3.0) * 1.2

		# Trailing horizontal zigzag arcs behind the orb
		if orb_x > 4.0:
			var tail_x := maxf(-5.0, orb_x - (10.0 + 18.0 * u))
			var segs := 6
			var prev_x := tail_x
			var prev_y := 0.0
			for i in range(1, segs + 1):
				var fu := float(i) / float(segs)
				var nx := Px.lerp(tail_x, orb_x - 2.0, fu)
				var ny := 0.0 if i == segs else clampf(r.range(-4.2, 4.2) * fu, -9.0, 9.0)
				p.line(prev_x, prev_y, nx, ny, C[3] if fu < 0.45 else C[5], 0.45 + 0.55 * fu)
				if fu > 0.55:
					p.line(prev_x, prev_y, nx, ny, C[6], 0.8)
				prev_x = nx
				prev_y = ny

		# Compact electric orb body + white-hot core
		p.circle(orb_x, orb_y, 4.2, C[3])
		p.circle(orb_x, orb_y, 3.0, C[5])
		p.circle(orb_x, orb_y, 1.7, WHITE)
		p.glow(orb_x, orb_y, 7.0, C[4], 0.65)
		p.glow(orb_x, orb_y, 3.5, WHITE, 0.55)

	# Phase 2: 0.06s pure-white impact flash freeze on the right edge
	elif t < FREEZE_END:
		var is_first := t < TRAVEL_END + 0.032
		# Jagged after-trail echo along last 20px
		var tx := TARGET_X - 22.0
		var ty := 0.0
		for i in range(1, 5):
			var nx := Px.lerp(TARGET_X - 22.0, TARGET_X - 3.0, float(i) / 4.0)
			var ny := 0.0 if i == 4 else r.range(-3.0, 3.0)
			p.line(tx, ty, nx, ny, C[4], 0.85)
			p.line(tx, ty, nx, ny, C[6], 0.65)
			tx = nx
			ty = ny
		# Blinding pure-white starburst & core
		Px.sparkle(p, TARGET_X, 0.0, 7.0 if is_first else 5.2, C[5], WHITE, 0.65)
		p.circle(TARGET_X, 0.0, 4.6 if is_first else 3.4, C[5])
		p.circle(TARGET_X, 0.0, 3.0 if is_first else 2.2, WHITE)
		p.glow(TARGET_X, 0.0, 8.0, WHITE if is_first else C[5], 0.80)
		p.glow(TARGET_X, 0.0, 6.5, C[4], 0.60)

	# Phase 3: Impact cooling with ordered dithering
	else:
		var fade_u := Px.clamp((t - FREEZE_END) / (CLEAR_END - FREEZE_END))
		var rem := 1.0 - fade_u
		if rem > 0.25:
			var a := Px.clamp((rem - 0.25) / 0.75)
			p.circle(TARGET_X, 0.0, 3.2 * rem, C[4] if rem > 0.6 else C[2], a)
			p.glow(TARGET_X, 0.0, 5.5, C[4], 0.35 * rem)

	# 1px trailing & impact sparks
	for s: Dictionary in sparks:
		if s.age >= s.life:
			continue
		var rem := 1.0 - Px.clamp(s.age / s.life)
		var col: int = WHITE if rem > 0.70 else (C[6] if rem > 0.45 else (C[5] if rem > 0.22 else C[3]))
		var a := 1.0 if rem > 0.45 else Px.clamp(rem / 0.45)
		p.dot(s.x, s.y, col, a)
		if rem > 0.45:
			p.glow(s.x, s.y, 2.2, C[4], 0.28 * rem)
