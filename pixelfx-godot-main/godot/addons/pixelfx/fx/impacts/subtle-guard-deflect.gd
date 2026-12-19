extends "../../core/effect.gd"

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE

static var meta := {
	"name": "Subtle guard deflect",
	"desc": "Subtle guard/block deflection: thin 1-2px concave ice-cyan energy arc glowing in the first 2 frames with 6-8 metallic ricochet sparks.",
	"tags": ["impact", "guard", "block", "deflect", "ice", "subtle", "one-shot"],
	"size": [32, 40],
	"origin": [14, 20],
	"duration": 0.28,
	"loop": false,
	"fps": 24,
	"bg": "dark",
	"options": {"palette": Px.PAL.ice, "seed": 1},
}

const ARC_GLOW_END := 0.084   # 2 frames @ 24 fps
const CLEAR_END := 0.265

var o: Dictionary
var C: Array
var R: Px.Rng
var sparks: Array
var t := 0.0


func create(o_: Dictionary) -> void:
	o = o_
	C = Px.fit(o.palette, 8)
	R = Px.Rng.new(o.seed)
	t = 0.0
	sparks = []
	var count := R.int_(6, 8)
	for i in count:
		var go_up := (i % 2 == 0)
		var ang := (R.range(-2.35, -1.65) if go_up else R.range(1.65, 2.35)) + R.range(-0.15, 0.15)
		var sp := R.range(42.0, 78.0)
		sparks.append({
			"x": R.range(1.0, 4.0),
			"y": R.range(-4.0, 4.0),
			"vx": cos(ang) * sp,
			"vy": sin(ang) * sp,
			"age": 0.0,
			"life": R.range(0.16, 0.25),
		})


func update(dt: float) -> void:
	t += dt
	for s: Dictionary in sparks:
		s.age += dt
		if s.age >= s.life:
			continue
		var drag := exp(-5.0 * dt)
		s.vx *= drag
		s.vy = s.vy * drag + 115.0 * dt
		s.x = Px.clamp(s.x + s.vx * dt, -11.0, 15.0)
		s.y = Px.clamp(s.y + s.vy * dt, -17.0, 17.0)


func draw(p: Px.Painter) -> void:
	if t >= CLEAR_END:
		return

	# Subtle concave guard arc (1-2px thick), bright ice-cyan/white in first 2 frames then dithering out
	if t < 0.19:
		var rem := 1.0 - Px.clamp(t / 0.19)
		var in_glow := t < ARC_GLOW_END
		var arc_a := 1.0 if in_glow else Px.clamp(rem * 1.35)
		var steps := 18
		for i in steps + 1:
			var u := (float(i) / float(steps)) * 2.0 - 1.0
			var ay := u * 10.5
			var ax := 4.5 - (u * u) * 5.2
			var col: int = WHITE if (in_glow and absf(u) < 0.45) else (C[6] if in_glow else C[4])
			p.dot(ax, ay, col, arc_a)
			if absf(u) < 0.72 and in_glow:
				p.dot(ax - 1.0, ay, C[5], arc_a * 0.85)
		if in_glow:
			p.px(4.5, 0.0, WHITE)
			p.glow(3.0, 0.0, 6.0, WHITE if t < 0.042 else C[5], 0.65 if t < 0.042 else 0.45)
			p.glow(2.0, -4.0, 4.5, C[4], 0.38)
			p.glow(2.0, 4.0, 4.5, C[4], 0.38)

	# 6-8 metallic ricochet sparks up and down with light gravity
	for s: Dictionary in sparks:
		if s.age >= s.life:
			continue
		var rem := 1.0 - Px.clamp(s.age / s.life)
		var col: int = WHITE if rem > 0.68 else (C[6] if rem > 0.42 else C[4])
		var a := 1.0 if rem > 0.45 else Px.clamp(rem / 0.45)
		p.dot(s.x, s.y, col, a)
		if rem > 0.48:
			p.glow(s.x, s.y, 2.2, C[5], 0.25 * rem)
