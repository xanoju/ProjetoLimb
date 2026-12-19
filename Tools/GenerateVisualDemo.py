"""Original vector demo art; no images or game content are read by this tool."""
from pathlib import Path
import json, math

root=Path(__file__).resolve().parents[1]
art=root/'Game'/'Art'/'VisualLab';art.mkdir(parents=True,exist_ok=True)
states=['Idle','Prepare','Attack','Hit','Stagger','Defeat','Return','Clash']
units={'mara':'#ff9776','iria':'#69d8dc','nox':'#d6bb82','lio':'#b9a3ff','rust':'#d47b69','wisp':'#789dcc','anchor':'#a3a6ac','prism':'#db91d1'}
for unit,color in units.items():
    (art/unit).mkdir(exist_ok=True)
    enemy=unit in ['rust','wisp','anchor','prism']
    for state in states:
        for frame in range(2):
            tilt={'Prepare':-10,'Attack':26,'Hit':-22,'Stagger':-34,'Defeat':-79,'Clash':12}.get(state,0)+frame*2
            lift=frame*2 if state=='Idle' else 0
            body=f'''<ellipse cx="100" cy="190" rx="53" ry="8" fill="#000" opacity=".28"/>
<g transform="translate(0 {lift}) rotate({tilt} 100 184)">'''
            if enemy:
                body+=f'''<path d="M70 170 L54 118 68 57 99 29 135 65 150 120 128 174Z" fill="#19212b" stroke="{color}" stroke-width="3"/>
<path d="M60 112 91 73 110 125 140 89 127 165 99 146 73 172Z" fill="{color}" opacity=".42"/>
<path d="M70 82 87 87 M112 85 130 78" stroke="#f5f6ec" stroke-width="5"/>
<path d="M88 111 113 108 105 119Z" fill="{color}"/>
<path d="M57 115 28 148 53 139 M146 119 174 143 150 140" fill="none" stroke="{color}" stroke-width="6"/>
<path d="M78 172 66 185 90 183 M120 171 137 187 111 181" fill="{color}"/>'''
            else:
                body+=f'''<path d="M84 141 77 180 64 189 88 189 101 148 112 187 137 188 123 178 117 139Z" fill="#111923" stroke="{color}" stroke-width="2"/>
<path d="M79 73 111 71 131 145 106 164 91 142 69 163 61 137Z" fill="#182430" stroke="{color}" stroke-width="3"/>
<path d="M82 76 100 112 107 74 116 135 103 151 86 132Z" fill="{color}" opacity=".7"/>
<path d="M89 110 97 109 100 140 92 143Z" fill="#f1dbac"/>
<path d="M74 80 54 113 66 132" fill="none" stroke="{color}" stroke-width="12"/>
<path d="M111 81 136 108 154 91" fill="none" stroke="{color}" stroke-width="11"/>
<path d="M151 103 183 45 190 30 184 53 163 107Z" fill="#dedcc9" stroke="#79979a" stroke-width="2"/>
<path d="M143 98 168 111" stroke="#f2c780" stroke-width="5"/>
<path d="M78 44 84 24 105 20 119 36 112 63 96 75 80 61Z" fill="#c0a79b"/>
<path d="M77 43 74 26 89 14 111 18 121 31 109 43 103 31 85 45Z" fill="#15202d" stroke="{color}" stroke-width="2"/>
<path d="M99 52 111 48" stroke="#fff3dd" stroke-width="3"/>
<path d="M77 69 92 79 118 66 111 84 97 88Z" fill="{color}"/>'''
            body+='</g>'
            if state=='Stagger':body+='<path d="M72 15 84 4 96 15 108 4 120 15" fill="none" stroke="#f4d58b" stroke-width="3"/>'
            if state=='Attack':body+='<path d="M140 50 Q205 86 163 137" fill="none" stroke="#f8e9c1" stroke-width="6" opacity=".65"/>'
            (art/unit/f'{state}-{frame}.svg').write_text(f'<svg xmlns="http://www.w3.org/2000/svg" width="200" height="200" viewBox="0 0 200 200">{body}</svg>',encoding='utf-8')

background='''<svg xmlns="http://www.w3.org/2000/svg" width="1800" height="600" viewBox="0 0 1800 600"><defs>
<linearGradient id="sky" x2="0" y2="1"><stop stop-color="#0b1524"/><stop offset=".6" stop-color="#34464a"/><stop offset="1" stop-color="#94765d"/></linearGradient>
<linearGradient id="floor" x2="0" y2="1"><stop stop-color="#273234"/><stop offset="1" stop-color="#101722"/></linearGradient></defs>
<path fill="url(#sky)" d="M0 0H1800V600H0Z"/><circle cx="1220" cy="115" r="45" fill="#d3c6a1" opacity=".42"/>
<path d="M0 300 120 266 120 180 170 180 170 273 280 220 350 280 440 240 520 280 520 164 580 164 580 250 720 290 810 240 900 250 980 194 1090 264 1170 238 1310 270 1410 180 1470 180 1470 246 1600 279 1690 230 1800 260V410H0Z" fill="#1c303a" opacity=".65"/>
<path d="M0 365Q380 310 900 357T1800 332V448H0Z" fill="#8da39c" opacity=".1"/>
<path d="M0 435H1800V600H0Z" fill="url(#floor)"/>
<path d="M0 446H1800M0 508H1800M0 540H1800" stroke="#60716a" stroke-width="2" opacity=".5"/>
<path d="M0 600 590 435M420 600 730 435M900 600 900 435M1380 600 1070 435M1800 600 1210 435" stroke="#6b827e" opacity=".17"/>
<path d="M90 0V374L112 428H162L184 373V0M1620 0V367L1642 428H1692L1714 367V0" fill="#101c26" stroke="#3a4a4e" stroke-width="3"/>
<path d="M0 394H1800M0 410H1800" stroke="#b79f70" stroke-width="2" opacity=".5"/>
<path d="M340 319V430M570 332V430M800 340V430M1030 338V430M1260 321V430M1490 313V430" stroke="#101c25" stroke-width="8"/>
<text x="35" y="565" fill="#91a79e" opacity=".45" font-size="16" font-family="sans-serif">THREADBOUND / ORIGINAL DEMO SCENERY</text></svg>'''
(art/'background.svg').write_text(background,encoding='utf-8')
(art/'provenance.json').write_text(json.dumps({'author':'Threadbound project','license':'MIT','source':'Tools/GenerateVisualDemo.py','official_game_assets':False,'unitIds':list(units),'states':states,'framesPerState':2,'timing':'Original demo timing, not recovered from Limbus','pivot':'bottom-center of 200x200 canvas'},indent=2),encoding='utf-8')
print(json.dumps({'vectorFrames':len(units)*len(states)*2,'backgrounds':1,'officialAssets':0}))
