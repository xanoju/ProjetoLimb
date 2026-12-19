extends "../../core/effect.gd"

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE
const SUBTLE_GOLD := ["#3b3024", "#6e5a44", "#a89272", "#e8d6b4", "#fff4dc", "#ffffff"]

static var meta := {
	"name": "Subtle jab pop",
	"desc": "Minimalist light punch impact: 1-frame asymmetric 4-point white cross flash, thin 1px ease-out pressure ring, and 5 tiny 1px dithered sparks.",
	"tags": ["impact", "melee", "jab", "hit", "subtle", "one-shot"],
	"size": [32, 32],
	"origin": [16, 16],
	"duration": 0.22,
	"loop": false,
	"fps": 20,
	"bg": "dark",
	"options": {"palette": SUBTLE_GOLD, "seed": 1},
}

const FLASH_END := 0.050
const CLEAR_END := 0.200

var o: Dictionary
var C: Array
var R: Px.Rng
var sparks: Array
var arm_lens: Array
var t := 0.0


func create(o_: Dictionary) -> void:
	o = o_
	C = Px.fit(o.palette, 6)
	R = Px.Rng.new(o.seed)
	t = 0.0
	arm_lens = [
		R.range(5.0, 7.0),
		R.range(3.5, 5.5),
		R.range(4.5, 6.5),
		R.range(3.0, 5.0),
	]
	sparks = []
	var n_sparks := R.int_(4, 6)
	for i in n_sparks:
		var ang := (float(i) / float(n_sparks)) * TAU + R.range(-0.35, 0.35)
		var dist := R.range(7.0, 12.5)
		sparks.append({
			"ang": ang,
			"dist": dist,
			"delay": 0.045 + R.range(0.0, 0.025),
			"life": R.range(0.09, 0.145),
		})


func update(dt: float) -> void:
	t += dt


func draw(p: Px.Painter) -> void:
	if t >= CLEAR_END:
		return

	# Frame 0: compact pure-white asymmetric 4-point cross/starburst
	if t < FLASH_END:
		var dirs := [[1.0, 0.0], [-1.0, 0.0], [0.0, 1.0], [0.0, -1.0]]
		for i in 4:
			var ln: float = arm_lens[i]
			var dx: float = dirs[i][0]
			var dy: float = dirs[i][1]
			p.line(0.0, 0.0, dx * ln, dy * ln, WHITE)
			p.px(dx * (ln + 0.5), dy * (ln + 0.5), C[4])
		p.px(1.0, 1.0, C[4])
		p.px(-1.0, -1.0, C[4])
		p.px(0.0, 0.0, WHITE)
		p.glow(0.0, 0.0, 6.0, WHITE, 0.72)
		p.glow(0.0, 0.0, 7.5, C[3], 0.40)
		return

	# Frames 1..3: thin 1px ease-out pressure ring with hollow interior
	var u := Px.clamp((t - FLASH_END) / (CLEAR_END - FLASH_END))
	var ease := 1.0 - pow(1.0 - u, 2.4)
	var rad := Px.lerp(3.5, 11.5, ease)
	if u < 0.75:
		var ring_rem := 1.0 - u / 0.75
		var ring_col: int = C[4] if u < 0.25 else (C[3] if u < 0.52 else C[2])
		var ring_a := 1.0 if u < 0.30 else Px.clamp(ring_rem * 1.15)
		var steps := ceili(rad * TAU * 1.1)
		for i in steps:
			var a := (float(i) / float(steps)) * TAU
			var rx := clampf(cos(a) * rad, -13.0, 13.0)
			var ry := clampf(sin(a) * rad, -13.0, 13.0)
			if u < 0.35 or Px.rand(i, floori(t * 20.0), int(o.seed)) > u * 0.65:
				p.dot(rx, ry, ring_col, ring_a)

	# 4 to 6 tiny 1px sparks breaking out and dithering away
	for s: Dictionary in sparks:
		var age: float = t - s.delay
		if age < 0.0 or age >= s.life:
			continue
		var su := Px.clamp(age / s.life)
		var rem := 1.0 - su
		var d: float = Px.lerp(3.5, s.dist, 1.0 - pow(1.0 - su, 2.2))
		var sx: float = clampf(cos(s.ang) * d, -13.0, 13.0)
		var sy: float = clampf(sin(s.ang) * d, -13.0, 13.0)
		var col: int = WHITE if rem > 0.70 else (C[4] if rem > 0.40 else C[2])
		p.dot(sx, sy, col, 1.0 if rem > 0.45 else Px.clamp(rem / 0.45))
		if rem > 0.50:
			p.glow(sx, sy, 2.0, C[3], 0.25 * rem)
