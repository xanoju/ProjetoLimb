extends "../../core/effect.gd"

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE
const COSMIC_PAL := ["#120926", "#2a1252", "#59219c", "#b836cc", "#3eb8ff", "#9cecff", "#ffe082", "#ffffff"]

static var meta := {
	"name": "Galaxy beam charge",
	"desc": "Cosmic laser attack: spiraling stellar wind-up into a white focal core, firing a thick horizontal beam with pure-white core and purple-magenta-cyan edges.",
	"tags": ["cosmic", "beam", "laser", "galaxy", "charge", "directional", "one-shot"],
	"size": [96, 48],
	"origin": [16, 24],
	"duration": 0.45,
	"loop": false,
	"fps": 24,
	"bg": "dark",
	"options": {"palette": COSMIC_PAL, "seed": 1},
}

const WINDUP_END := 0.140
const FREEZE_END := 0.220   # 0.08s peak freeze on discharge
const CLEAR_END := 0.425

var o: Dictionary
var C: Array
var R: Px.Rng
var charge_pts: Array
var beam_sparks: Array
var t := 0.0
var _beam_spawned := false


func create(o_: Dictionary) -> void:
	o = o_
	C = Px.fit(o.palette, 8)
	R = Px.Rng.new(o.seed)
	t = 0.0
	_beam_spawned = false

	charge_pts = []
	for i in 18:
		charge_pts.append({
			"ang0": (float(i) / 18.0) * TAU + R.range(-0.2, 0.2),
			"r0": R.range(10.0, 16.0),
			"spin": R.range(2.2, 3.8),
			"gold": i % 4 == 0,
		})

	beam_sparks = []


func _spawn_beam_sparks() -> void:
	for i in 22:
		var bx := R.range(4.0, 72.0)
		var by := R.range(-5.0, 5.0)
		var dir_y := -1.0 if by <= 0.0 else 1.0
		beam_sparks.append({
			"x": bx,
			"y": by,
			"vx": R.range(-12.0, 28.0),
			"vy": dir_y * R.range(18.0, 54.0),
			"age": 0.0,
			"life": R.range(0.14, 0.24),
			"gold": i % 3 == 0,
		})


func update(dt: float) -> void:
	t += dt
	if not _beam_spawned and t >= WINDUP_END:
		_beam_spawned = true
		_spawn_beam_sparks()
	for s: Dictionary in beam_sparks:
		s.age += dt
		if s.age >= s.life:
			continue
		var drag := exp(-6.5 * dt)
		s.vx *= drag
		s.vy *= drag
		s.x = Px.clamp(s.x + s.vx * dt, -10.0, 74.0)
		s.y = Px.clamp(s.y + s.vy * dt, -18.0, 18.0)


func draw(p: Px.Painter) -> void:
	if t >= CLEAR_END:
		return

	var frame_idx := floori(t * 24.0 + 1e-4)

	# Phase 1: Spiral wind-up into focal white core at (0, 0)
	if t < WINDUP_END:
		var u := Px.clamp(t / WINDUP_END)
		var ease_in := u * u
		for pt: Dictionary in charge_pts:
			var r: float = Px.lerp(pt.r0, 1.5, ease_in)
			var a: float = pt.ang0 + u * pt.spin
			var px := clampf(cos(a) * r, -13.0, 20.0)
			var py := clampf(sin(a) * r, -18.0, 18.0)
			var col: int = WHITE if u > 0.72 else (C[6] if pt.gold else C[4])
			p.px(px, py, col)
			if u > 0.45:
				p.glow(px, py, 2.2, C[3], 0.25 * u)

		p.circle(0.0, 0.0, 1.8 + 2.6 * ease_in, C[4])
		p.circle(0.0, 0.0, 1.0 + 1.8 * ease_in, WHITE)
		if u > 0.60:
			Px.sparkle(p, 0.0, 0.0, 5.0 * u, C[5], WHITE, 0.55)
		p.glow(0.0, 0.0, 7.5, WHITE if u > 0.7 else C[3], 0.55 + 0.30 * u)
		return

	# Phase 2: Horizontal cosmic energy beam (x = 0 -> 74)
	var in_freeze := t < FREEZE_END
	var fade_u := 0.0 if in_freeze else Px.clamp((t - FREEZE_END) / (CLEAR_END - FREEZE_END))
	var rem := 1.0 - fade_u
	var half_h := 6.0 if in_freeze else Px.lerp(6.0, 1.2, fade_u)

	if rem > 0.08:
		var beam_a := 1.0 if in_freeze else Px.clamp(rem * 1.25)
		var r := Px.rng(o.seed, 51, frame_idx)
		p.shade(-4.0, -9.0, 75.0, 9.0, func(px: float, py: float, out: Px.Painter.Out):
			if px < 0.0 or px > 74.0:
				return
			var taper := 1.0 if px < 64.0 else Px.clamp(1.0 - (px - 64.0) / 10.0)
			var wave := sin(px * 0.22 - float(frame_idx) * 1.4) * 0.65
			var dist := absf(py + wave * (0.35 if in_freeze else 0.7))
			var lim := half_h * taper
			if dist > lim:
				return
			var u_edge := dist / maxf(0.8, lim)
			var col: int
			if u_edge < 0.34 and (in_freeze or rem > 0.55):
				col = WHITE
			elif u_edge < 0.58:
				col = C[5] if in_freeze else C[4]
			elif u_edge < 0.80:
				col = C[3]
			else:
				col = C[2]
			out.c = col
			out.a = beam_a
		)

		# Muzzle starburst & additive glow along beam spine
		if in_freeze:
			Px.sparkle(p, 2.0, 0.0, 7.5, C[5], WHITE, 0.65)
			p.circle(2.0, 0.0, 4.0, WHITE)
			p.glow(2.0, 0.0, 9.0, WHITE, 0.85)
		for gx in [14.0, 32.0, 50.0, 66.0]:
			p.glow(gx, r.range(-1.0, 1.0), 7.5 if in_freeze else 5.0, C[3] if gx > 40.0 else C[4], (0.60 if in_freeze else 0.32) * rem)

	# Galactic micro-sparks crackling along the beam
	for s: Dictionary in beam_sparks:
		if s.age >= s.life:
			continue
		var srem := 1.0 - Px.clamp(s.age / s.life)
		var col: int = WHITE if srem > 0.70 else (C[6] if s.gold else (C[5] if srem > 0.38 else C[3]))
		p.dot(s.x, s.y, col, 1.0 if srem > 0.45 else Px.clamp(srem / 0.45))
		if srem > 0.48:
			p.glow(s.x, s.y, 2.4, C[4], 0.28 * srem)
