extends "../../core/effect.gd"

const Px := preload("../../core/px.gd")
const WHITE := Px.WHITE
const SUBTLE_WARM := ["#3b3024", "#6e5a44", "#b59b74", "#ebd7b0", "#fff4dc", "#ffffff"]

static var meta := {
	"name": "Subtle directional burst",
	"desc": "Crisp left-to-right directional hit: 1-frame pale yellow-white contact flash fanning 4-5 sharp 1px splinters that decelerate and dither out.",
	"tags": ["impact", "melee", "punch", "kick", "directional", "subtle", "one-shot"],
	"size": [48, 32],
	"origin": [8, 16],
	"duration": 0.25,
	"loop": false,
	"fps": 24,
	"bg": "dark",
	"options": {"palette": SUBTLE_WARM, "seed": 1},
}

const FLASH_END := 0.042
const CLEAR_END := 0.230

var o: Dictionary
var C: Array
var R: Px.Rng
var streaks: Array
var t := 0.0


func create(o_: Dictionary) -> void:
	o = o_
	C = Px.fit(o.palette, 6)
	R = Px.Rng.new(o.seed)
	t = 0.0
	streaks = []
	var count := R.int_(4, 5)
	for i in count:
		var spread := (float(i) / float(count - 1) - 0.5) * 1.15 + R.range(-0.10, 0.10)
		streaks.append({
			"ang": spread,
			"dist": R.range(20.0, 32.0),
			"len": R.range(5.0, 9.0),
			"life": R.range(0.14, 0.185),
		})


func update(dt: float) -> void:
	t += dt


func draw(p: Px.Painter) -> void:
	if t >= CLEAR_END:
		return

	# Frame 0: concentrated contact flash on the left origin
	if t < FLASH_END:
		Px.sparkle(p, 0.0, 0.0, 4.5, C[4], WHITE, 0.55)
		p.circle(0.0, 0.0, 1.8, WHITE)
		p.line(1.0, 0.0, 8.0, 0.0, WHITE)
		p.line(1.0, -2.0, 6.0, -4.0, C[4])
		p.line(1.0, 2.0, 6.0, 4.0, C[4])
		p.glow(1.0, 0.0, 6.5, WHITE, 0.72)
		p.glow(2.0, 0.0, 7.5, C[3], 0.45)
		return

	# Frames 1..5: 4-5 sharp 1px impact splinters fanning right with ease-out and tip dithering
	var age := t - FLASH_END
	for s: Dictionary in streaks:
		if age >= s.life:
			continue
		var u := Px.clamp(age / s.life)
		var rem := 1.0 - u
		var ease := 1.0 - pow(1.0 - u, 2.5)
		var head_d: float = Px.lerp(4.0, s.dist, ease)
		var cur_len: float = s.len * (1.0 - 0.55 * u)
		var tail_d := maxf(1.0, head_d - cur_len)

		var ca := cos(s.ang)
		var sa := sin(s.ang)
		var x0 := clampf(ca * tail_d, -4.0, 37.0)
		var y0 := clampf(sa * tail_d, -13.0, 13.0)
		var x1 := clampf(ca * head_d, -4.0, 37.0)
		var y1 := clampf(sa * head_d, -13.0, 13.0)

		var tip_a := 1.0 if rem > 0.52 else Px.clamp(rem / 0.52)
		var col_head: int = WHITE if rem > 0.72 else (C[4] if rem > 0.40 else C[3])
		var col_tail: int = C[3] if rem > 0.50 else C[1]

		p.line(x0, y0, (x0 + x1) * 0.5, (y0 + y1) * 0.5, col_tail, tip_a * 0.75)
		p.line((x0 + x1) * 0.5, (y0 + y1) * 0.5, x1, y1, col_head, tip_a)
		if rem > 0.45:
			p.glow(x1, y1, 2.5, C[4], 0.30 * rem)
