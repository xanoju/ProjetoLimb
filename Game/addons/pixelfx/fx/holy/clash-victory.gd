extends RefCounted

const Px := preload("../../core/px.gd")
const Lib := preload("_lib.gd")

static var meta := {
	"name": "Aura de vitória",
	"desc": "Dois arcos de ouro sobem do chão e se desfazem em faíscas ao vencer o Clash.",
	"tags": ["holy", "clash", "victory", "aura", "one-shot"],
	"size": [120, 116], "origin": [60, 98], "duration": 0.30,
	"loop": false, "fps": 30, "bg": "ground", "actor": 2,
	"options": {"palette": Lib.GOLD, "seed": 17}
}
static var act := {"onBody": true, "poses": [[0, Px.READY], [0.3, Px.READY]]}

static func draw(p: Px.Painter, t: float, o: Dictionary) -> void:
	var u := clampf(t / 0.3, 0.0, 1.0)
	var rise := 1.0 - pow(1.0 - u, 4.0)
	var fade := 1.0 - smoothstep(0.38, 1.0, u)
	var c := Px.fit(o.palette, 8)
	var r := 18.0 + 22.0 * rise
	for i in range(96):
		var a := TAU * i / 96.0
		p.line(r * cos(a), 6.0 * sin(a), r * cos(a + TAU/96.0), 6.0 * sin(a + TAU/96.0), c[6], fade)
	p.glowLine(-r*0.72, 0, r*0.72, 0, 10, c[4], 0.7 * fade)
	for side in [-1.0, 1.0]:
		var s: float = side
		var h := 32.0 + rise * 52.0
		var w := 23.0 + rise * 12.0
		var tip := s * (8.0 + 12.0 * u)
		var tail := -38.0 * u * u
		p.poly([[s*10,tail],[s*w,-25],[s*(w+6),-53*rise],[s*(w-4),-45*rise],[tip,-h],[s*(w-13),-34*rise]], c[4], fade * 0.68)
		p.poly([[s*16,tail],[s*w,-37*rise],[tip,-h],[s*(w-5),-37*rise]], c[7], fade)
		p.glowLine(s*16, tail, s*w, -37*rise, 13, c[5], fade * 0.68)
		p.glowLine(s*w, -37*rise, tip, -h, 10, c[4], fade * 0.55)
		for i in 9:
			var rng := Px.rng(o.seed, i, int(s))
			var x := s * rng.range(17.0, 48.0)
			var y := -rng.range(4.0, 52.0) - u * rng.range(14.0, 35.0)
			if i % 3 == 0:
				Px.sparkle(p, x, y, 4.0 * fade, c[7], c[5], fade * 0.45)
			else:
				p.line(x, y, x + s, y - 7.0 * fade, c[6], fade)
