extends "../../core/effect.gd"

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE
const COSMIC_PAL := ["#120926", "#2a1252", "#59219c", "#b836cc", "#3eb8ff", "#9cecff", "#ffe082", "#ffffff"]

static var meta := {
	"name": "Meteor strike impact",
	"desc": "Diagonal descending comet with incandescent core and dithered stardust tail, erupting on ground impact with crystalline cosmic shards and shockwave.",
	"tags": ["cosmic", "meteor", "comet", "ground", "impact", "one-shot"],
	"size": [64, 64],
	"origin": [32, 56],
	"duration": 0.48,
	"loop": false,
	"fps": 24,
	"bg": "ground",
	"options": {"palette": COSMIC_PAL, "seed": 1},
}

const IMPACT_T := 0.140
const FREEZE_END := 0.220   # 0.08s ground impact freeze
const CLEAR_END := 0.455

var o: Dictionary
var C: Array
var R: Px.Rng
var shards: Array
var tail_pts: Array
var t := 0.0


func create(o_: Dictionary) -> void:
	o = o_
	C = Px.fit(o.palette, 8)
	R = Px.Rng.new(o.seed)
	t = 0.0

	tail_pts = []
	for i in 16:
		tail_pts.append({
			"off_u": R.range(0.05, 0.35),
			"perp": R.range(-2.6, 2.6),
			"gold": i % 3 == 0,
		})

	shards = []
	for i in 14:
		var ang := deg_to_rad(R.range(-148.0, -32.0))
		var dist := R.range(12.0, 26.0)
		shards.append({
			"ang": ang,
			"dist": dist,
			"life": R.range(0.18, 0.28),
			"crystal": i < 5,
			"gold": i % 4 == 0,
		})


func update(dt: float) -> void:
	t += dt


func _meteor_pos(u: float) -> Vector2:
	# Curved diagonal descending arc from upper-right (24, -46) to ground (0, -2)
	var ease := u * u
	var x := Px.lerp(24.0, 0.0, ease)
	var y := Px.lerp(-46.0, -2.0, ease) - sin(u * PI) * 4.0
	return Vector2(x, y)


func draw(p: Px.Painter) -> void:
	if t >= CLEAR_END:
		return

	# Phase 1: Descending diagonal meteor + dithered stardust tail
	if t < IMPACT_T:
		var u := Px.clamp(t / IMPACT_T)
		var head := _meteor_pos(u)
		for pt: Dictionary in tail_pts:
			var tu := maxf(0.0, u - float(pt.off_u))
			var tp := _meteor_pos(tu)
			var sx := clampf(tp.x + float(pt.perp), -28.0, 28.0)
			var sy := clampf(tp.y + float(pt.perp) * 0.5, -52.0, 3.0)
			var col: int = C[6] if pt.gold else (C[5] if tu > u * 0.5 else C[3])
			p.dot(sx, sy, col, Px.clamp(1.0 - float(pt.off_u) * 2.2))

		p.circle(head.x, head.y, 4.0, C[4])
		p.circle(head.x, head.y, 2.5, WHITE)
		p.glow(head.x, head.y, 7.5, WHITE, 0.78)
		p.glow(head.x, head.y, 9.5, C[3], 0.45)
		return

	# Phase 2: Ground impact freeze (0.08s) + crystalline shards + horizontal ground shockwave
	var in_freeze := t < FREEZE_END
	var post_u := 0.0 if in_freeze else Px.clamp((t - FREEZE_END) / (CLEAR_END - FREEZE_END))
	var rem := 1.0 - post_u

	if in_freeze:
		var is_first := t < IMPACT_T + 0.042
		p.ellipse(0.0, -1.5, 16.0 if is_first else 13.0, 3.5, C[5])
		p.ellipse(0.0, -1.5, 11.0 if is_first else 8.0, 2.2, WHITE)
		Px.sparkle(p, 0.0, -3.0, 9.0 if is_first else 7.0, C[5], WHITE, 0.65)
		p.glow(0.0, -3.0, 11.0, WHITE, 0.88)
		p.glow(0.0, -4.0, 13.0, C[3], 0.55)

	# Horizontal ground shockwave running left & right
	if rem > 0.12:
		var ease := 1.0 - pow(1.0 - post_u, 2.3)
		var wave_x := Px.lerp(6.0, 26.0, ease)
		var wa := 1.0 if in_freeze else Px.clamp(rem * 1.2)
		for side: float in [-1.0, 1.0]:
			var wx := clampf(side * wave_x, -27.0, 27.0)
			p.line(wx - side * 5.0, -1.0, wx, -1.0, C[5] if in_freeze else C[4], wa)
			p.dot(wx, -2.0, C[3], wa * 0.85)

	# Crystalline cosmic shards & stardust erupting upward/outward
	var age := t - IMPACT_T
	for s: Dictionary in shards:
		if age >= s.life:
			continue
		var su := Px.clamp(age / s.life)
		var srem := 1.0 - su
		var d: float = Px.lerp(2.0, s.dist, 1.0 - pow(1.0 - su, 2.2))
		var sx := clampf(cos(s.ang) * d, -27.0, 27.0)
		var sy := clampf(sin(s.ang) * d, -48.0, 2.0)
		var col: int = WHITE if srem > 0.72 else (C[6] if s.gold else (C[5] if srem > 0.40 else C[3]))
		var a := 1.0 if srem > 0.45 else Px.clamp(srem / 0.45)
		p.dot(sx, sy, col, a)
		if s.crystal and srem > 0.30:
			p.dot(sx, sy - 1.0, C[4], a * 0.90)
			p.dot(sx + 1.0, sy, C[3], a * 0.75)
		if srem > 0.50:
			p.glow(sx, sy, 2.5, C[4], 0.28 * srem)
