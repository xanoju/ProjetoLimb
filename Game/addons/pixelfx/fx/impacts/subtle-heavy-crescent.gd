extends "../../core/effect.gd"

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE
const SUBTLE_HEAVY := ["#3b3024", "#6e5a44", "#b59b74", "#ebd7b0", "#fff4dc", "#ffffff"]

static var meta := {
	"name": "Subtle heavy crescent",
	"desc": "Clean heavy finisher impact: sharp diamond flash in frame 1, two thin concentric shockwave rings, and a directional air-displacement crescent.",
	"tags": ["impact", "melee", "heavy", "crescent", "shockwave", "subtle", "one-shot"],
	"size": [48, 48],
	"origin": [20, 24],
	"duration": 0.32,
	"loop": false,
	"fps": 20,
	"bg": "dark",
	"options": {"palette": SUBTLE_HEAVY, "seed": 1},
}

const FLASH_END := 0.050
const CLEAR_END := 0.300

var o: Dictionary
var C: Array
var R: Px.Rng
var t := 0.0


func create(o_: Dictionary) -> void:
	o = o_
	C = Px.fit(o.palette, 6)
	R = Px.Rng.new(o.seed)
	t = 0.0


func update(dt: float) -> void:
	t += dt


func _draw_thin_ring(p: Px.Painter, rad: float, col: int, alpha: float, break_amt: float, frame_idx: int) -> void:
	var steps := maxi(12, ceili(rad * TAU * 1.15))
	for i in steps:
		var a := (float(i) / float(steps)) * TAU
		var rx := clampf(cos(a) * rad, -17.0, 24.0)
		var ry := clampf(sin(a) * rad, -21.0, 21.0)
		if break_amt <= 0.0 or Px.rand(i, frame_idx, int(o.seed)) > break_amt:
			p.dot(rx, ry, col, alpha)


func draw(p: Px.Painter) -> void:
	if t >= CLEAR_END:
		return

	var frame_idx := floori(t * 20.0 + 1e-4)

	# Frame 0: sharp pure-white diamond flash at center
	if t < FLASH_END:
		var diamond := [
			[-7.0, 0.0],
			[0.0, -5.0],
			[8.0, 0.0],
			[0.0, 5.0],
		]
		p.poly(diamond, C[4])
		var inner := [
			[-4.5, 0.0],
			[0.0, -3.0],
			[5.5, 0.0],
			[0.0, 3.0],
		]
		p.poly(inner, WHITE)
		p.line(-10.0, 0.0, 12.0, 0.0, WHITE)
		p.line(0.0, -8.0, 0.0, 8.0, WHITE)
		p.glow(0.0, 0.0, 8.5, WHITE, 0.78)
		p.glow(0.0, 0.0, 10.0, C[3], 0.45)
		return

	# Frames 1..5: hollow interior -> two thin concentric 1px shockwaves + directional air-displacement crescent
	var u := Px.clamp((t - FLASH_END) / (CLEAR_END - FLASH_END))
	var rem := 1.0 - u
	var ease_fast := 1.0 - pow(1.0 - u, 2.6)
	var ease_slow := 1.0 - pow(1.0 - u, 1.8)

	# Inner faster ring & outer slower ring (strictly 1px hollow rings)
	var r_inner := Px.lerp(4.0, 17.5, ease_fast)
	var r_outer := Px.lerp(3.0, 13.5, ease_slow)
	var break_amt := Px.clamp((u - 0.32) / 0.68) * 0.78

	if rem > 0.12:
		_draw_thin_ring(p, r_inner, C[4] if u < 0.28 else C[3], Px.clamp(rem * 1.2), break_amt, frame_idx)
	if u > 0.08 and rem > 0.18:
		_draw_thin_ring(p, r_outer, C[2], Px.clamp(rem * 0.95), break_amt * 0.85, frame_idx + 17)

	# Directional air-displacement crescent on the forward-right side
	var cres_r := Px.lerp(7.5, 20.5, ease_fast)
	var cres_steps := 22
	for i in cres_steps + 1:
		var ang := Px.lerp(-1.05, 1.05, float(i) / float(cres_steps))
		var taper := 1.0 - absf(ang) / 1.05
		var cx := clampf(cos(ang) * cres_r + 2.0 * ease_fast, -16.0, 24.0)
		var cy := clampf(sin(ang) * cres_r, -20.0, 20.0)
		if break_amt > 0.0 and Px.rand(i + 50, frame_idx, int(o.seed)) <= break_amt * (1.0 - taper * 0.35):
			continue
		var ccol: int = WHITE if (u < 0.22 and taper > 0.65) else (C[4] if u < 0.45 else C[2])
		p.dot(cx, cy, ccol, Px.clamp(rem * 1.25))
		if taper > 0.45 and u < 0.55:
			p.dot(cx - 1.0, cy, C[3], Px.clamp(rem))

	if u < 0.35:
		p.glow(cres_r * 0.7, 0.0, 5.5, C[4], 0.38 * (1.0 - u / 0.35))
