extends "../../core/effect.gd"

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE

static var meta := {
	"name": "Energy projectile burst",
	"desc": "Impact burst for energy spheres: compressed white core, ease-out oval plasma dome with thin outer shockwave ring, and 8 dithered sparks.",
	"tags": ["explosion", "energy", "projectile", "burst", "impact", "one-shot"],
	"size": [48, 48],
	"origin": [24, 24],
	"duration": 0.32,
	"loop": false,
	"fps": 20,
	"bg": "dark",
	"options": {"palette": Px.PAL.fire, "seed": 1},
}

const FLASH_END := 0.050
const FREEZE_END := 0.110   # 0.06s peak hold
const CLEAR_END := 0.300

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
	var count := R.int_(7, 10)
	for i in count:
		# Mostly bouncing backward/up/down from impact point
		var ang := PI + R.range(-1.35, 1.35) if i < count - 2 else R.range(-0.9, 0.9)
		var dist := R.range(11.0, 20.0)
		sparks.append({
			"ang": ang,
			"dist": dist,
			"delay": 0.045 + R.range(0.0, 0.03),
			"life": R.range(0.14, 0.22),
		})


func update(dt: float) -> void:
	t += dt


func draw(p: Px.Painter) -> void:
	if t >= CLEAR_END:
		return

	var frame_idx := floori(t * 20.0 + 1e-4)

	# Frame 0: compressed blinding white core at contact point
	if t < FLASH_END:
		p.ellipse(0.0, 0.0, 5.0, 4.0, C[5])
		p.ellipse(0.0, 0.0, 3.4, 2.8, WHITE)
		Px.sparkle(p, 0.0, 0.0, 5.5, C[5], WHITE, 0.55)
		p.glow(0.0, 0.0, 8.5, WHITE, 0.85)
		p.glow(0.0, 0.0, 10.5, C[4], 0.50)
		return

	# Ease-out oval plasma dome + thin outer 1px shockwave ring
	var u := Px.clamp((t - FLASH_END) / (CLEAR_END - FLASH_END))
	var rem := 1.0 - u
	var ease := 1.0 - pow(1.0 - u, 2.5)
	var in_freeze := t < FREEZE_END

	var dome_rx := Px.lerp(6.5, 15.0, ease)
	var dome_ry := Px.lerp(4.5, 11.0, ease)
	var hole_r := 0.0 if in_freeze else Px.lerp(0.0, 12.5, Px.clamp((u - 0.18) / 0.82))

	if rem > 0.15:
		p.shade(-18.0, -14.0, 18.0, 14.0, func(px: float, py: float, out: Px.Painter.Out):
			var d_outer := sqrt((px / dome_rx) * (px / dome_rx) + (py / dome_ry) * (py / dome_ry)) - 1.0
			if d_outer > 0.0:
				return
			if hole_r > 0.5:
				var d_hole := sqrt((px / (hole_r * 1.15)) * (px / (hole_r * 1.15)) + (py / (hole_r * 0.88)) * (py / (hole_r * 0.88))) - 1.0
				if d_hole < 0.0:
					return
			if in_freeze:
				out.c = WHITE if d_outer < -0.35 else C[6]
				out.a = 1.0
			else:
				out.c = C[5] if d_outer < -0.22 else (C[4] if rem > 0.45 else C[3])
				out.a = Px.clamp(rem * 1.35)
		)
		if in_freeze:
			p.glow(0.0, 0.0, 9.0, C[5], 0.72)

	# Thin 1px outer shockwave ring
	var ring_r := Px.lerp(6.5, 20.5, ease)
	if rem > 0.18:
		var steps := ceili(ring_r * TAU * 1.15)
		var ring_a := 1.0 if in_freeze else Px.clamp(rem * 1.15)
		for i in steps:
			var a := (float(i) / float(steps)) * TAU
			var rx := clampf(cos(a) * ring_r, -21.0, 21.0)
			var ry := clampf(sin(a) * ring_r * 0.82, -20.0, 20.0)
			if u < 0.35 or Px.rand(i, frame_idx, int(o.seed)) > u * 0.65:
				p.dot(rx, ry, C[6] if in_freeze else C[4], ring_a)

	# 7-10 energy sparks bouncing backward and dithering out
	for s: Dictionary in sparks:
		var age: float = t - s.delay
		if age < 0.0 or age >= s.life:
			continue
		var su := Px.clamp(age / s.life)
		var srem := 1.0 - su
		var d: float = Px.lerp(4.0, s.dist, 1.0 - pow(1.0 - su, 2.2))
		var sx: float = clampf(cos(s.ang) * d, -21.0, 21.0)
		var sy: float = clampf(sin(s.ang) * d, -21.0, 21.0)
		var col: int = WHITE if srem > 0.68 else (C[6] if srem > 0.40 else C[4])
		p.dot(sx, sy, col, 1.0 if srem > 0.45 else Px.clamp(srem / 0.45))
		if srem > 0.45:
			p.glow(sx, sy, 2.4, C[5], 0.30 * srem)
