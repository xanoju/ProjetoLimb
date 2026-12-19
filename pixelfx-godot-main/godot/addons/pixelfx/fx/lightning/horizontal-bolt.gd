extends "../../core/effect.gd"

const Px := preload("../../core/px.gd")
const Lib := preload("_lib.gd")
const WHITE := Px.WHITE

static var meta := {
	"name": "Horizontal bolt",
	"desc": "Fast horizontal yellow-gold lightning bolt: 2-frame origin charge, 0.08s white-hot zigzag strike peak with golden light halo and 1px dithered sparks.",
	"tags": ["lightning", "electric", "bolt", "horizontal", "impact", "combat", "directional", "one-shot"],
	"size": [64, 32],
	"origin": [10, 16],
	"duration": 0.35,
	"loop": false,
	"fps": 30,
	"bg": "dark",
	"options": {"palette": Px.PAL.volt, "seed": 1},
}

const CHARGE_END := 0.066      # 2 frames @ 30 fps (0.000..0.066s)
const PEAK_END := 0.146        # +0.08s freeze / hitstop hold at full white-hot peak
const BOLT_FADE_END := 0.270   # bolt cools & dissolves with ordered dithering
const CLEAR_END := 0.335       # completely empty at t = duration (0.35s)
const START_X := 0.0
const TARGET_X := 45.0

var o: Dictionary
var C: Array
var R: Px.Rng
var main_pts: Array
var fork_pts: Array
var sparks: Array
var t := 0.0
var _burst_spawned := false


func create(o_: Dictionary) -> void:
	o = o_
	C = Px.fit(o.palette, 8)
	R = Px.Rng.new(o.seed)
	main_pts = _build_jagged_bolt(R, START_X, 0.0, TARGET_X, 0.0)
	fork_pts = _build_forks(R, main_pts)
	sparks = []
	t = 0.0
	_burst_spawned = false


static func _clamp_pt(x: float, y: float) -> Array:
	return [Px.clamp(x, -7.0, 49.0), Px.clamp(y, -10.5, 10.5)]


static func _build_jagged_bolt(rng: Px.Rng, x0: float, y0: float, x1: float, y1: float) -> Array:
	# Seeded midpoint displacement + asymmetric micro-kinks -> sharp natural lightning silhouette
	var pts := Px.bolt(rng, x0, y0, x1, y1, {"jag": 0.24, "depth": 3})
	var clean := [[x0, y0]]
	for i in range(1, pts.size() - 1):
		var u := float(i) / float(pts.size() - 1)
		var env := sin(u * PI)
		var px: float = Px.clamp(pts[i][0], x0 + 2.0, x1 - 2.0)
		var py: float = Px.clamp(pts[i][1] * (0.45 + 0.55 * env), -9.0, 9.0)
		clean.append([px, py])
	clean.append([x1, y1])
	return clean


static func _build_forks(rng: Px.Rng, trunk: Array) -> Array:
	var forks_out := []
	if trunk.size() < 6:
		return forks_out
	for idx in [2, 5]:
		if idx >= trunk.size() - 1:
			continue
		var ax: float = trunk[idx][0]
		var ay: float = trunk[idx][1]
		var dir_y := -1.0 if ay < 0.0 or (ay == 0.0 and rng.chance(0.5)) else 1.0
		var mx := ax + rng.range(3.5, 6.0)
		var my := ay + dir_y * rng.range(2.2, 4.2)
		var ex := mx + rng.range(3.0, 5.5)
		var ey := my + dir_y * rng.range(1.2, 3.2)
		forks_out.append([
			[ax, ay],
			_clamp_pt(mx, my),
			_clamp_pt(ex, ey),
		])
	return forks_out


func _spawn_burst() -> void:
	for i in 20:
		var sx: float
		var sy: float
		var ang: float
		var sp: float
		if i < 12:
			sx = TARGET_X + R.range(-2.0, 1.5)
			sy = R.range(-2.5, 2.5)
			ang = R.range(-2.0, 2.0)
			sp = R.range(24.0, 68.0)
		else:
			var pt: Array = main_pts[R.int_(1, main_pts.size() - 2)]
			sx = pt[0]
			sy = pt[1]
			ang = R.range(-PI, PI)
			sp = R.range(14.0, 46.0)
		sparks.append({
			"x": sx,
			"y": sy,
			"vx": cos(ang) * sp,
			"vy": sin(ang) * sp,
			"age": 0.0,
			"life": R.range(0.16, 0.255),
		})


func update(dt: float) -> void:
	t += dt
	if not _burst_spawned and t >= CHARGE_END:
		_burst_spawned = true
		_spawn_burst()
	for s: Dictionary in sparks:
		s.age += dt
		if s.age >= s.life:
			continue
		var drag := exp(-8.0 * dt)
		s.vx *= drag
		s.vy = s.vy * drag + 16.0 * dt
		s.x = Px.clamp(s.x + s.vx * dt, -8.0, 50.0)
		s.y = Px.clamp(s.y + s.vy * dt, -13.0, 13.0)


func draw(p: Px.Painter) -> void:
	if t >= CLEAR_END:
		return

	var frame_idx := floori(t * 30.0 + 1e-4)
	if t < CHARGE_END:
		_draw_charge(p, frame_idx)
		return

	if t < BOLT_FADE_END:
		_draw_bolt_phase(p, frame_idx)

	_draw_sparks(p)


func _draw_charge(p: Px.Painter, frame_idx: int) -> void:
	var r := Px.rng(o.seed, 10, frame_idx)
	var u := Px.clamp(t / CHARGE_END)
	var arc_count := 4
	var max_r := 6.5 - 2.0 * u
	for i in arc_count:
		var a0 := (float(i) / arc_count) * TAU + r.range(-0.35, 0.35)
		var r0 := r.range(3.5, max_r)
		var x0 := clampf(cos(a0) * r0, -7.0, 8.0)
		var y0 := clampf(sin(a0) * r0, -8.0, 8.0)
		var mx := x0 * 0.5 + r.range(-1.4, 1.4)
		var my := y0 * 0.5 + r.range(-1.4, 1.4)
		p.line(x0, y0, mx, my, C[3] if u < 0.5 else C[4])
		p.line(mx, my, 0.0, 0.0, C[5] if u < 0.5 else C[6])

	p.circle(0.0, 0.0, 1.2 if u < 0.5 else 1.8, C[5] if u < 0.5 else C[6])
	p.px(0.0, 0.0, WHITE)
	if u >= 0.45:
		Px.sparkle(p, 0.0, 0.0, 3.0, C[5], C[6], 0.45)
		p.line(2.0, 0.0, 11.0, r.range(-1.2, 1.2), C[5])
		p.line(1.0, 0.0, 7.0, 0.0, WHITE)

	p.glow(0.0, 0.0, 6.5, C[4], 0.55 + 0.25 * u)


func _draw_bolt_phase(p: Px.Painter, frame_idx: int) -> void:
	var in_peak := t < PEAK_END
	var alpha := 1.0
	if not in_peak:
		var fade_u := Px.clamp((t - PEAK_END) / (BOLT_FADE_END - PEAK_END))
		alpha = pow(1.0 - fade_u, 1.25)
		if alpha <= 0.04:
			return

	var is_hero := t < CHARGE_END + 0.030
	var jitter := Px.rng(o.seed, 21, frame_idx)
	var pts := main_pts

	# 1) Thin golden forks first so main trunk halo/core always wins on top
	for f_path: Array in fork_pts:
		if not in_peak and alpha < 0.40:
			continue
		for i in f_path.size() - 1:
			var ax: float = f_path[i][0]
			var ay: float = f_path[i][1]
			var bx: float = f_path[i + 1][0]
			var by: float = f_path[i + 1][1]
			var fcol: int = C[6] if (in_peak and i == 0) else (C[5] if in_peak else C[3])
			p.line(ax, ay, bx, by, fcol, alpha * (0.92 if in_peak else 0.72))

	# 2) Outer electric gold/amber rim on both X and Y axes around the trunk
	if in_peak or alpha > 0.45:
		var rim_col: int = C[4] if is_hero else C[3]
		var rim_a := alpha * (0.95 if in_peak else 0.75)
		for i in pts.size() - 1:
			var ax: float = pts[i][0]
			var ay: float = pts[i][1]
			var bx: float = pts[i + 1][0]
			var by: float = pts[i + 1][1]
			for off in [[0.0, -1.0], [0.0, 1.0], [1.0, 0.0]]:
				p.line(ax + off[0], ay + off[1], bx + off[0], by + off[1], rim_col, rim_a)

	# 3) Bright yellow body & pure white core (#ffffff) during the 0.08s impact hold + light bloom
	for i in pts.size() - 1:
		var ax: float = pts[i][0]
		var ay: float = pts[i][1]
		var bx: float = pts[i + 1][0]
		var by: float = pts[i + 1][1]
		if not in_peak and jitter.chance(0.30):
			ay = clampf(ay + jitter.sign() * 0.55, -10.5, 10.5)

		if in_peak:
			p.line(ax, ay, bx, by, WHITE, 1.0)
		else:
			p.line(ax, ay, bx, by, C[5] if alpha > 0.65 else C[4], alpha)

		if (i % 2) == 0:
			var gx := (ax + bx) * 0.5
			var gy := clampf((ay + by) * 0.5, -5.5, 5.5)
			p.glow(gx, gy, 7.0 if in_peak else 5.0, C[4], (0.64 if in_peak else 0.40) * alpha)

	# 4) Impact starburst & pure white flash core at tip during 0.08s hitstop
	if in_peak:
		var arm := 6.5 if is_hero else 4.5
		Px.sparkle(p, TARGET_X, 0.0, arm, C[5], C[6], 0.60)
		p.circle(TARGET_X, 0.0, 2.0 if is_hero else 1.4, WHITE)
		p.circle(START_X, 0.0, 1.4 if is_hero else 1.0, WHITE)
		p.glow(TARGET_X, 0.0, 7.5, C[5], 0.72)
		p.glow(START_X, 0.0, 5.5, C[4], 0.55)


func _draw_sparks(p: Px.Painter) -> void:
	for s: Dictionary in sparks:
		if s.age < 0.0 or s.age >= s.life:
			continue
		var rem := 1.0 - Px.clamp(s.age / s.life)
		var sx: float = s.x
		var sy: float = s.y
		var col: int
		if rem > 0.68:
			col = WHITE
		elif rem > 0.42:
			col = C[6]
		elif rem > 0.18:
			col = C[5]
		else:
			col = C[4]

		# Crisp 1px spark with ordered dithering dissipation across the tail of its life
		var a := 1.0 if rem > 0.45 else Px.clamp(0.18 + (rem / 0.45) * 0.82)
		p.dot(sx, sy, col, a)
		if rem > 0.42:
			p.glow(sx, sy, 2.5, C[4], 0.30 * rem)
