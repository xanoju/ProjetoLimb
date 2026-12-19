extends "../../core/effect.gd"

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE
const COSMIC_PAL := ["#120926", "#2a1252", "#59219c", "#b836cc", "#3eb8ff", "#9cecff", "#ffe082", "#ffffff"]

static var meta := {
	"name": "Singularity implosion",
	"desc": "Mini black hole spell: accelerating 1px inward suction into a dark singularity, 0.09s pure-light ring collapse, and collapsed-star shockwave.",
	"tags": ["cosmic", "singularity", "black-hole", "implosion", "explosion", "one-shot"],
	"size": [64, 64],
	"origin": [32, 32],
	"duration": 0.50,
	"loop": false,
	"fps": 24,
	"bg": "dark",
	"options": {"palette": COSMIC_PAL, "seed": 1},
}

const SUCTION_END := 0.180
const FREEZE_END := 0.270   # 0.09s freeze at collapse point
const CLEAR_END := 0.475

var o: Dictionary
var C: Array
var R: Px.Rng
var inward: Array
var dust: Array
var t := 0.0
var _dust_spawned := false


func create(o_: Dictionary) -> void:
	o = o_
	C = Px.fit(o.palette, 8)
	R = Px.Rng.new(o.seed)
	t = 0.0
	_dust_spawned = false

	inward = []
	for i in 24:
		inward.append({
			"ang": (float(i) / 24.0) * TAU + R.range(-0.18, 0.18),
			"r0": R.range(16.0, 26.0),
			"swirl": R.range(0.6, 1.5),
			"gold": i % 5 == 0,
		})
	dust = []


func _spawn_stardust() -> void:
	for i in 24:
		var ang := (float(i) / 24.0) * TAU + R.range(-0.15, 0.15)
		var dist := R.range(14.0, 26.0)
		dust.append({
			"ang": ang,
			"dist": dist,
			"life": R.range(0.16, 0.24),
			"gold": i % 4 == 0,
		})


func update(dt: float) -> void:
	t += dt
	if not _dust_spawned and t >= SUCTION_END:
		_dust_spawned = true
		_spawn_stardust()


func draw(p: Px.Painter) -> void:
	if t >= CLEAR_END:
		return

	var frame_idx := floori(t * 24.0 + 1e-4)

	# Phase 1: Suction toward dark singularity core (0, 0)
	if t < SUCTION_END:
		var u := Px.clamp(t / SUCTION_END)
		var accel := u * u * u
		for pt: Dictionary in inward:
			var r: float = Px.lerp(pt.r0, 2.0, accel)
			var a: float = pt.ang + u * pt.swirl
			var px := clampf(cos(a) * r, -27.0, 27.0)
			var py := clampf(sin(a) * r, -27.0, 27.0)
			var col: int = C[6] if pt.gold else (C[5] if u > 0.6 else C[3])
			p.px(px, py, col)

		var core_r := Px.lerp(5.5, 2.5, u)
		p.circle(0.0, 0.0, core_r + 1.2, C[3] if u > 0.5 else C[2])
		p.circle(0.0, 0.0, core_r, C[0])
		p.glow(0.0, 0.0, 8.5, C[2], 0.55)
		return

	# Phase 2: Collapse ring flash (0.09s freeze) -> collapsed-star shockwave + dithered stardust
	var in_freeze := t < FREEZE_END
	var post_u := 0.0 if in_freeze else Px.clamp((t - FREEZE_END) / (CLEAR_END - FREEZE_END))
	var rem := 1.0 - post_u

	if in_freeze:
		var is_first := t < SUCTION_END + 0.045
		p.ring(0.0, 0.0, 12.0 if is_first else 15.0, 2.0, WHITE)
		p.circle(0.0, 0.0, 5.5 if is_first else 4.0, WHITE)
		Px.flare(p, 0.0, 0.0, 16.0 if is_first else 13.0, 0.7, [C[2], C[4], C[5], WHITE])
		p.glow(0.0, 0.0, 13.0, WHITE, 0.88)
		p.glow(0.0, 0.0, 15.0, C[3], 0.55)
	elif rem > 0.12:
		# Collapsed-star shockwave expanding and breaking by dithering
		var ease := 1.0 - pow(1.0 - post_u, 2.2)
		var star_r := Px.lerp(13.0, 25.0, ease)
		var ring_a := Px.clamp(rem * 1.25)
		var pts := 48
		for i in pts:
			var a := (float(i) / float(pts)) * TAU
			var star_mod := 0.72 + 0.34 * absf(cos(a * 2.0))
			var rr := star_r * star_mod
			var rx := clampf(cos(a) * rr, -28.0, 28.0)
			var ry := clampf(sin(a) * rr, -28.0, 28.0)
			if post_u < 0.35 or Px.rand(i, frame_idx, int(o.seed)) > post_u * 0.72:
				p.dot(rx, ry, C[5] if post_u < 0.45 else C[3], ring_a)

	# Dissipating cosmic stardust
	var age := t - SUCTION_END
	for d: Dictionary in dust:
		if age >= d.life:
			continue
		var du := Px.clamp(age / d.life)
		var drem := 1.0 - du
		var r: float = Px.lerp(4.0, d.dist, 1.0 - pow(1.0 - du, 2.3))
		var sx := clampf(cos(d.ang) * r, -28.0, 28.0)
		var sy := clampf(sin(d.ang) * r, -28.0, 28.0)
		var col: int = WHITE if drem > 0.72 else (C[6] if d.gold else (C[5] if drem > 0.40 else C[3]))
		p.dot(sx, sy, col, 1.0 if drem > 0.45 else Px.clamp(drem / 0.45))
		if drem > 0.50:
			p.glow(sx, sy, 2.2, C[4], 0.25 * drem)
