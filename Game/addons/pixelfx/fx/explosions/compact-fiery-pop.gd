extends "../../core/effect.gd"

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE

static var meta := {
	"name": "Compact fiery pop",
	"desc": "Classic compact explosion: 2-frame white-yellow flash, overlapping rounded fire tufts opening into a hollow fire ring, and upper dithered smoke wisps.",
	"tags": ["explosion", "fire", "pop", "compact", "impact", "one-shot"],
	"size": [48, 48],
	"origin": [24, 24],
	"duration": 0.42,
	"loop": false,
	"fps": 24,
	"bg": "dark",
	"options": {"palette": Px.PAL.fire, "seed": 1},
}

const FLASH_END := 0.084   # 2 frames @ 24 fps
const CLEAR_END := 0.395

var o: Dictionary
var C: Array
var SMOKE_DARK: int
var SMOKE_MID: int
var R: Px.Rng
var tufts: Array
var wisps: Array
var t := 0.0


func create(o_: Dictionary) -> void:
	o = o_
	C = Px.fit(o.palette, 8)
	SMOKE_DARK = Px.mix(Px.hex("#343742"), C[1], 0.20)
	SMOKE_MID = Px.mix(Px.hex("#555a6a"), C[2], 0.25)
	R = Px.Rng.new(o.seed)
	t = 0.0

	tufts = []
	var n := R.int_(4, 5)
	for i in n:
		var ang := (float(i) / float(n)) * TAU + R.range(-0.3, 0.3)
		var dist := R.range(4.5, 8.5)
		tufts.append({
			"cx": cos(ang) * dist,
			"cy": sin(ang) * dist,
			"r0": R.range(4.0, 5.5),
			"r1": R.range(7.0, 9.5),
			"hx_off": R.range(-1.2, 1.2),
			"hy_off": R.range(-1.0, 1.0),
			"delay": R.range(0.03, 0.07),
			"life": R.range(0.24, 0.32),
		})

	wisps = []
	for i in 4:
		var sx := R.range(-10.0, 10.0)
		var sy := R.range(-11.0, -3.0)
		wisps.append({
			"x0": sx,
			"y0": sy,
			"dx": sx * 0.5 + R.range(-3.0, 3.0),
			"dy": R.range(-7.0, -3.5),
			"r": R.range(2.8, 4.2),
			"delay": R.range(0.11, 0.17),
			"life": R.range(0.18, 0.24),
		})


func update(dt: float) -> void:
	t += dt


func draw(p: Px.Painter) -> void:
	if t >= CLEAR_END:
		return

	# Frames 0-1: central white-yellow flash in color & additive light
	if t < FLASH_END:
		var is_first := t < 0.042
		p.circle(0.0, 0.0, 8.5 if is_first else 10.5, C[5])
		p.circle(0.0, 0.0, 6.0 if is_first else 7.0, C[6])
		p.circle(0.0, 0.0, 4.2 if is_first else 3.5, WHITE)
		Px.sparkle(p, 0.0, 0.0, 7.0, C[6], WHITE, 0.55)
		p.glow(0.0, 0.0, 9.5, WHITE if is_first else C[6], 0.85)
		p.glow(0.0, 0.0, 11.0, C[4], 0.55)

	# Overlapping rounded fire tufts opening from inside into a hollow fire ring
	var active := []
	for tf: Dictionary in tufts:
		var age: float = t - tf.delay
		if age < 0.0 or age >= tf.life:
			continue
		var u := Px.clamp(age / tf.life)
		var ease := 1.0 - pow(1.0 - u, 2.2)
		var r: float = Px.lerp(tf.r0, tf.r1, ease)
		var hole_r := 0.0
		if u > 0.28:
			var hu := Px.clamp((u - 0.28) / 0.72)
			hole_r = r * (0.20 + 0.82 * hu)
		active.append({
			"cx": tf.cx * (0.65 + 0.55 * ease),
			"cy": tf.cy * (0.65 + 0.55 * ease),
			"r": r,
			"hx": tf.cx * (0.65 + 0.55 * ease) + tf.hx_off,
			"hy": tf.cy * (0.65 + 0.55 * ease) + tf.hy_off,
			"hr": hole_r,
			"rem": 1.0 - u,
		})

	if not active.is_empty():
		p.shade(-21.0, -21.0, 21.0, 21.0, func(px: float, py: float, out: Px.Painter.Out):
			var best_d := 999.0
			var best_tf: Dictionary = active[0]
			for tf: Dictionary in active:
				var d_out: float = sqrt((px - tf.cx) * (px - tf.cx) + (py - tf.cy) * (py - tf.cy)) - tf.r
				var d_final := d_out
				if tf.hr > 0.3:
					var d_hole: float = sqrt((px - tf.hx) * (px - tf.hx) + (py - tf.hy) * (py - tf.hy)) - tf.hr
					d_final = maxf(d_out, -d_hole)
				if d_final < best_d:
					best_d = d_final
					best_tf = tf
			if best_d > 0.0:
				return
			var rem: float = best_tf.rem
			var col: int
			if rem > 0.72:
				col = C[6] if best_d < -1.8 else C[5]
			elif rem > 0.45:
				col = C[5] if best_d < -1.4 else C[4]
			elif rem > 0.22:
				col = C[3] if best_d < -1.0 else C[2]
			else:
				col = C[1]
			out.c = col
			out.a = 1.0 if rem > 0.42 else Px.clamp(rem / 0.42)
		)

	# Upper-edge dark-grey smoke wisps dissipating via ordered dithering
	for w: Dictionary in wisps:
		var age: float = t - w.delay
		if age < 0.0 or age >= w.life:
			continue
		var u := Px.clamp(age / w.life)
		var rem := 1.0 - u
		var ease := 1.0 - pow(1.0 - u, 1.8)
		var wx := clampf(w.x0 + w.dx * ease, -19.0, 19.0)
		var wy := clampf(w.y0 + w.dy * ease, -19.0, 12.0)
		var wr: float = w.r * (0.7 + 0.5 * ease)
		p.circle(wx, wy, wr, SMOKE_MID if rem > 0.55 else SMOKE_DARK, Px.clamp(rem * 1.15))
