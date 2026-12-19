extends "../../core/effect.gd"

const Px := preload("../../core/px.gd")
const DASH_PAL := ["#4a4f63", "#7a8094", "#b8bcc8", "#f4f4f4", "#ffffff"]

static var meta := {
	"name": "Dash kickoff puff",
	"desc": "Ground-hugging dust burst behind the heel at dash/jump kickoff: compact angled burst, rolling rounded sub-tufts, and hollow ring dissipation.",
	"tags": ["smoke", "dust", "dash", "jump", "ground", "directional", "one-shot"],
	"size": [64, 32],
	"origin": [54, 27],
	"duration": 0.42,
	"loop": false,
	"fps": 20,
	"bg": "ground",
	"options": {"palette": DASH_PAL, "seed": 1},
}

const BURST_END := 0.095
const CLEAR_END := 0.395

var o: Dictionary
var C: Array
var R: Px.Rng
var lobes: Array
var specks: Array
var t := 0.0


func create(o_: Dictionary) -> void:
	o = o_
	C = Px.fit(o.palette, 5)
	R = Px.Rng.new(o.seed)
	t = 0.0

	# 6 ground-hugging puffs projecting backward (left) at ~25-35 deg kickoff angle, then rolling low along the floor
	lobes = [
		_make_lobe(-2.5, -2.2, -14.0, -2.5, 4.2, 6.6, 0.00, 0.31, 0.44),
		_make_lobe(-5.0, -3.0, -24.0, -2.8, 3.6, 6.8, 0.02, 0.35, 0.46),
		_make_lobe(-8.0, -2.0, -33.0, -1.8, 2.8, 5.8, 0.04, 0.37, 0.48),
		_make_lobe(-3.5, -1.5, -18.0, -1.2, 3.0, 5.0, 0.05, 0.33, 0.50),
		_make_lobe(-10.0, -1.8, -39.0, -1.5, 2.2, 4.6, 0.07, 0.38, 0.46),
		_make_lobe(-1.5, -1.2, -8.5, -1.0, 2.6, 3.8, 0.00, 0.25, 0.42),
	]

	specks = []
	for i in 14:
		var ang := deg_to_rad(R.range(145.0, 176.0)) # backward-upward ~4..35 deg from floor
		var dist := R.range(10.0, 40.0)
		specks.append({
			"x0": R.range(-5.0, 0.0),
			"y0": R.range(-3.0, 0.0),
			"dx": cos(ang) * dist,
			"dy": sin(ang) * dist * 0.55,
			"delay": R.range(0.02, 0.11),
			"life": R.range(0.18, 0.28),
			"big": R.chance(0.35),
		})


func _make_lobe(x0: float, y0: float, dx: float, dy: float, r0: float, r1: float, delay: float, life: float, hollow_at: float) -> Dictionary:
	return {
		"x": x0 + R.range(-1.2, 1.2),
		"y": y0 + R.range(-0.8, 0.6),
		"dx": dx + R.range(-2.5, 2.5),
		"dy": dy + R.range(-1.0, 1.0),
		"r0": r0,
		"r1": r1 + R.range(-0.5, 0.5),
		"delay": delay,
		"life": life,
		"hollow_at": hollow_at,
		"hx_off": R.range(-1.8, -0.5),
		"hy_off": R.range(-0.2, 0.9),
	}


func update(dt: float) -> void:
	t += dt


func draw(p: Px.Painter) -> void:
	if t >= CLEAR_END:
		return

	var active := []
	var min_x := 4.0
	var max_x := -50.0
	var min_y := 1.0

	for lb: Dictionary in lobes:
		var age: float = t - lb.delay
		if age < 0.0 or age >= lb.life:
			continue
		var u := Px.clamp(age / lb.life)
		# Ease-out horizontal expansion along the floor
		var move_ease := 1.0 - pow(1.0 - u, 2.3)
		var cx: float = clampf(lb.x + lb.dx * move_ease, -45.0, 2.0)
		var cy: float = clampf(lb.y + lb.dy * move_ease, -11.5, -0.5)
		var r: float = Px.lerp(lb.r0, lb.r1, 1.0 - pow(1.0 - u, 1.8))

		var hole_r := 0.0
		var hollow_at: float = lb.hollow_at
		if u > hollow_at:
			var hu := Px.clamp((u - hollow_at) / (1.0 - hollow_at))
			hole_r = r * (0.25 + 0.80 * pow(hu, 0.85))

		var alpha := 1.0
		if u > 0.58:
			alpha = Px.clamp(1.0 - (u - 0.58) / 0.42)

		min_x = minf(min_x, cx - r - 1.0)
		max_x = maxf(max_x, cx + r + 1.0)
		min_y = minf(min_y, cy - r - 1.0)
		active.append({
			"cx": cx,
			"cy": cy,
			"r": r,
			"hx": cx + lb.hx_off,
			"hy": cy + lb.hy_off,
			"hr": hole_r,
			"alpha": alpha,
		})

	if not active.is_empty():
		var x0 := clampf(floorf(min_x), -50.0, 4.0)
		var x1 := clampf(ceilf(max_x), -48.0, 5.0)
		var y0 := clampf(floorf(min_y), -18.0, 0.0)
		var in_burst := t < BURST_END
		var is_hero := t < 0.052

		p.shade(x0, y0, x1, 1.5, func(px: float, py: float, out: Px.Painter.Out):
			if py > 1.2:
				return
			var best_d := 999.0
			var best_lobe: Dictionary = active[0]
			var best_alpha := 0.0

			for lb: Dictionary in active:
				var dx: float = px - lb.cx
				var dy: float = py - lb.cy
				# Squash bottom slightly at the floor so tufts sit grounded, not spherical bubbles
				var sy_scale := 1.35 if py > lb.cy else 1.0
				var d_outer: float = sqrt(dx * dx + (dy * sy_scale) * (dy * sy_scale)) - lb.r
				var d_final := d_outer
				var hdx: float = px - lb.hx
				var hdy: float = py - lb.hy
				var d_hole: float = sqrt((hdx * 0.85) * (hdx * 0.85) + (hdy * 1.18) * (hdy * 1.18)) - lb.hr
				if lb.hr > 0.3:
					d_final = maxf(d_outer, -d_hole)
				if d_final < best_d:
					best_d = d_final
					best_lobe = lb
					best_alpha = lb.alpha

			if best_d > 0.0:
				return

			# Break up thin late-stage crescent edges organically with deterministic pixel hash
			var edge_break: float = best_alpha
			if best_lobe.hr > 0.5 and best_d > -1.3:
				edge_break *= 0.55 + 0.45 * Px.rand(px, py, int(o.seed))

			# Base-to-highlight shading: shadow on floor, bright dust on upper-right kickoff side
			var rim_bias: float = (px - best_lobe.cx) * 0.45 - (py - best_lobe.cy) * 0.85
			var col: int
			if py >= -0.8:
				col = C[0]
			elif in_burst and is_hero and best_d > -1.7 and rim_bias > 0.5:
				col = C[4]
			elif rim_bias > best_lobe.r * 0.22:
				col = C[3]
			elif rim_bias > -best_lobe.r * 0.25:
				col = C[2]
			else:
				col = C[1]

			out.c = col
			out.a = edge_break
		)

	# Very subtle light glow ONLY on the first 2 impact frames
	if t < BURST_END:
		var k := 0.28 if t < 0.052 else 0.16
		p.glow(-3.0, -3.0, 6.5, C[3], k)
		# Crisp ~30-deg kickoff speed lines in frames 1-2
		p.line(-2.0, -1.5, -11.0, -6.5, C[3], 0.85)
		p.line(-1.0, -0.5, -8.0, -3.5, C[4] if t < 0.052 else C[2], 0.90)

	# 1px-2px dust specks breaking away & dissipating with ordered dithering
	for s: Dictionary in specks:
		var age: float = t - s.delay
		if age < 0.0 or age >= s.life:
			continue
		var u := Px.clamp(age / s.life)
		var rem := 1.0 - u
		var ease := 1.0 - pow(1.0 - u, 2.2)
		var sx: float = clampf(s.x0 + s.dx * ease, -49.0, 3.0)
		var sy: float = clampf(s.y0 + s.dy * ease, -14.0, 1.0)
		var col: int = C[3] if rem > 0.65 else (C[2] if rem > 0.35 else C[1])
		var a := 1.0 if rem > 0.45 else Px.clamp(rem / 0.45)
		p.dot(sx, sy, col, a)
		if s.big and rem > 0.40:
			p.dot(sx - 1.0, sy, C[2], a * 0.85)
