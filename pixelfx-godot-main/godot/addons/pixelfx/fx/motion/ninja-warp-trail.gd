extends "../../core/effect.gd"

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE
const NINJA_PAL := ["#1a2433", "#364b66", "#5b7b9e", "#a2b8d0", "#d6ecff", "#ffffff"]

# Compact 10x19 ninja-dash afterimage silhouette (0 = empty, 1 = shadow, 2 = highlight rim)
const SILHOUETTE := [
	"...1111...",
	"..111221..",
	"..111121..",
	"...1111...",
	".1111112..",
	"111111221.",
	"11.1111.1.",
	"...1111...",
	"..11111...",
	"..11.11...",
	".11...11..",
	".1.....11.",
	"1.......1.",
]

static var meta := {
	"name": "Ninja warp trail",
	"desc": "Spectral ninja teleport trail: discrete dithered ghost afterimages left behind, sharp white-ice dash streak, and crisp destination micro-spark burst.",
	"tags": ["motion", "ninja", "warp", "dash", "afterimage", "trail", "one-shot"],
	"size": [96, 32],
	"origin": [16, 26],
	"duration": 0.30,
	"loop": false,
	"fps": 24,
	"bg": "ground",
	"options": {"palette": NINJA_PAL, "seed": 1},
}

const IMPACT_T := 0.120
const FREEZE_END := 0.180   # 0.06s freeze on final destination strike
const CLEAR_END := 0.285

var o: Dictionary
var C: Array
var R: Px.Rng
var ghosts: Array
var sparks: Array
var t := 0.0
var _burst_spawned := false


func create(o_: Dictionary) -> void:
	o = o_
	C = Px.fit(o.palette, 6)
	R = Px.Rng.new(o.seed)
	t = 0.0
	_burst_spawned = false

	# 3 discrete frozen ghost silhouettes with decreasing dither alpha
	ghosts = [
		{"x": -4.0, "y": -20.0, "a0": 0.72, "delay": 0.00, "life": 0.15},
		{"x": 14.0, "y": -19.0, "a0": 0.50, "delay": 0.02, "life": 0.15},
		{"x": 32.0, "y": -18.0, "a0": 0.30, "delay": 0.04, "life": 0.14},
	]
	sparks = []


func _spawn_arrival_burst() -> void:
	for i in 12:
		var ang := (float(i) / 12.0) * TAU + R.range(-0.22, 0.22)
		var sp := R.range(30.0, 68.0)
		sparks.append({
			"x": 66.0 + R.range(-2.0, 2.0),
			"y": -10.0 + R.range(-2.0, 2.0),
			"vx": cos(ang) * sp,
			"vy": sin(ang) * sp,
			"age": 0.0,
			"life": R.range(0.09, 0.155),
		})


func update(dt: float) -> void:
	t += dt
	if not _burst_spawned and t >= IMPACT_T:
		_burst_spawned = true
		_spawn_arrival_burst()
	for s: Dictionary in sparks:
		s.age += dt
		if s.age >= s.life:
			continue
		var drag := exp(-8.0 * dt)
		s.vx *= drag
		s.vy *= drag
		s.x = Px.clamp(s.x + s.vx * dt, -10.0, 76.0)
		s.y = Px.clamp(s.y + s.vy * dt, -23.0, 3.0)


func _draw_ghost(p: Px.Painter, gx: float, gy: float, alpha: float, col_main: int, col_rim: int) -> void:
	for row_i in SILHOUETTE.size():
		var row: String = SILHOUETTE[row_i]
		for col_i in row.length():
			var ch := row[col_i]
			if ch == ".":
				continue
			# Checkerboard + ordered dithering for crisp spectral transparency
			if alpha < 0.95 and (((row_i + col_i) & 1) == 1 and alpha < 0.60):
				continue
			p.dot(gx + float(col_i), gy + float(row_i), col_rim if ch == "2" else col_main, alpha)


func draw(p: Px.Painter) -> void:
	if t >= CLEAR_END:
		return

	# Phase 1: Horizontal vanish wind-flash at origin + 3 discrete dithered ghost silhouettes
	if t < 0.085:
		var vu := Px.clamp(t / 0.085)
		var va := 1.0 - vu
		p.line(-10.0, -11.0, 14.0, -11.0, WHITE if vu < 0.4 else C[4], va)
		p.line(-6.0, -12.0, 10.0, -12.0, C[3], va * 0.8)
		p.line(-8.0, -1.0, 12.0, -1.0, C[2], va * 0.75)
		p.glow(0.0, -11.0, 6.5, C[4], 0.40 * va)

	for g: Dictionary in ghosts:
		var age: float = t - float(g.delay)
		if age < 0.0 or age >= float(g.life):
			continue
		var gu := Px.clamp(age / float(g.life))
		var alpha: float = float(g.a0) * (1.0 - gu)
		_draw_ghost(p, float(g.x), float(g.y), alpha, C[2] if gu < 0.5 else C[1], C[3])

	# Phase 2: Razor-sharp horizontal dash beam (left -> right) with pure-white core in light
	if t >= 0.035 and t < 0.22:
		var bu := Px.clamp((t - 0.035) / 0.185)
		var brem := 1.0 - bu
		var head_x := Px.lerp(8.0, 68.0, Px.clamp(bu * 2.2))
		var tail_x := Px.lerp(-6.0, 56.0, maxf(0.0, (bu - 0.35) / 0.65))
		if head_x > tail_x + 2.0:
			var ba := 1.0 if t <= FREEZE_END else Px.clamp(brem * 1.4)
			p.line(tail_x, -12.0, head_x, -12.0, C[3], ba * 0.85)
			p.line(tail_x, -10.0, head_x, -10.0, C[3], ba * 0.85)
			p.line(tail_x + 2.0, -11.0, head_x, -11.0, WHITE if t < FREEZE_END else C[4], ba)
			p.line(tail_x + 4.0, -1.0, head_x - 2.0, -1.0, C[2], ba * 0.65)
			if t < FREEZE_END:
				for gx in [16.0, 34.0, 52.0]:
					if gx >= tail_x and gx <= head_x:
						p.glow(gx, -11.0, 5.5, WHITE, 0.45 * ba)

	# Phase 3: Reappearance & destination strike (0.06s freeze) + micro-sparks & subtle dust
	if t >= IMPACT_T and t < FREEZE_END:
		var is_first := t < IMPACT_T + 0.032
		Px.sparkle(p, 66.0, -11.0, 6.5 if is_first else 5.0, C[4], WHITE, 0.60)
		p.circle(66.0, -11.0, 2.8 if is_first else 2.0, WHITE)
		p.ellipse(66.0, -1.0, 8.0, 2.0, C[3], 0.85)
		p.glow(66.0, -11.0, 8.5, WHITE, 0.82)
		p.glow(66.0, -11.0, 10.0, C[3], 0.45)

	for s: Dictionary in sparks:
		if s.age >= s.life:
			continue
		var srem := 1.0 - Px.clamp(s.age / s.life)
		var col: int = WHITE if srem > 0.68 else (C[4] if srem > 0.38 else C[2])
		p.dot(s.x, s.y, col, 1.0 if srem > 0.45 else Px.clamp(srem / 0.45))
		if srem > 0.48:
			p.glow(s.x, s.y, 2.2, C[4], 0.25 * srem)
