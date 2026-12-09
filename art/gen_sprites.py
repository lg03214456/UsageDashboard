# 小額・方向 A（額度電池）完整角色圖格產生器
# 產出：UsageBuddy/Sprites/<狀態>_<編號>_<電量>.png（300x360）＋ UsageBuddy/Tray/<電量>.png（64x64）
import os, subprocess, math

OUT = "#463028"; SKIN = "#FFE4D2"; SKIN_OUT = "#96644F"; LEGS = "#3A3E54"; SHOE = "#F6F6FA"
HAIR = "#D9A77E"; HAIR_D = "#B9845C"; HAIR_O = "#7A4E33"
HOOD = "#F4A6B8"; HOOD_D = "#E08AA0"; IRIS = "#7B55B5"; IRIS_L = "#B99BE8"
W = 'stroke-linejoin="round" stroke-linecap="round"'

LEVELS = {  # 顏色、亮幾格
    "full":   ("#3FB27F", 3),
    "mid":    ("#F2C14E", 2),
    "low":    ("#E5534B", 1),
    "lowoff": ("#E5534B", 0),
    "none":   ("#C3CAD6", 3),
}

def battery(level, scale=1.45, cx=134, cy=46):
    col, n = LEVELS[level]
    s = [f'<g transform="translate({cx} {cy}) rotate(-14) scale({scale}) translate(-135 -49.5)">']
    s.append(f'<rect x="122" y="42" width="26" height="15" rx="3.5" fill="#2E3440" stroke="{OUT}" stroke-width="2.2"></rect>')
    s.append(f'<rect x="148" y="46" width="4" height="7" rx="1.5" fill="#2E3440" stroke="{OUT}" stroke-width="1.6"></rect>')
    for i in range(3):
        on = i < n
        fill = col if on else "#4A5160"
        op = "1"
        s.append(f'<rect x="{125+i*7.5}" y="45" width="6" height="9" rx="1.2" fill="{fill}" opacity="{op if on else 1}"></rect>')
    if n and level != "none":
        s.append(f'<rect x="125" y="45" width="{n*7.5-1.5}" height="3" rx="1.2" fill="#FFFFFF" opacity=".35"></rect>')
    s.append('</g>')
    return "".join(s)

def arm(sx, sy, cx, cy, hx, hy, fill=HOOD_D):
    d = f"M{sx} {sy} Q{cx} {cy} {hx} {hy}"
    return (f'<path d="{d}" stroke="{OUT}" stroke-width="15" fill="none" {W}></path>'
            f'<path d="{d}" stroke="{fill}" stroke-width="10" fill="none" {W}></path>'
            f'<circle cx="{hx}" cy="{hy}" r="5.5" fill="{SKIN}" stroke="{SKIN_OUT}" stroke-width="2"></circle>')

def leg(x, lift=0, stretch=0):
    h = 22 - lift + stretch
    y = 196
    return (f'<rect x="{x}" y="{y}" width="12" height="{h}" rx="4" fill="{LEGS}" stroke="{OUT}" stroke-width="2.5"></rect>'
            f'<ellipse cx="{x+5}" cy="{y+h+2}" rx="10" ry="6" fill="{SHOE}" stroke="{OUT}" stroke-width="2.5"></ellipse>')

def eyes(kind):
    s = []
    for x in (80, 120):
        side = -1 if x < 100 else 1
        y = 116
        if kind in ("open", "half", "small"):
            pr = 3.2 if kind == "small" else 4
            s.append(f'<ellipse cx="{x}" cy="{y}" rx="9" ry="11.5" fill="{IRIS}" stroke="{OUT}" stroke-width="1.5"></ellipse>')
            s.append(f'<ellipse cx="{x}" cy="{y+4.5}" rx="6.8" ry="5.5" fill="{IRIS_L}"></ellipse>')
            s.append(f'<ellipse cx="{x}" cy="{y+1}" rx="{pr}" ry="{pr*1.3}" fill="#1E1A2C"></ellipse>')
            s.append(f'<circle cx="{x-3.2}" cy="{y-4.5}" r="3.4" fill="#FFFFFF"></circle><circle cx="{x+3.4}" cy="{y+5}" r="1.7" fill="#FFFFFF"></circle>')
            if kind == "half":
                s.append(f'<path d="M{x-12} {y-14} L{x+12} {y-14} L{x+12} {y-1} Q{x} {y+1} {x-12} {y-1} Z" fill="{SKIN}"></path>')
                s.append(f'<path d="M{x-10.5} {y-1} Q{x} {y+1.5} {x+10.5} {y-1}" stroke="{OUT}" stroke-width="3.2" fill="none" {W}></path>')
            else:
                s.append(f'<path d="M{x-10.5} {y-6} Q{x} {y-15} {x+10.5} {y-6}" stroke="{OUT}" stroke-width="3.4" fill="none" {W}></path>')
                s.append(f'<path d="M{x+side*10} {y-6.5} L{x+side*14} {y-8}" stroke="{OUT}" stroke-width="2.4" {W}></path>')
        elif kind == "happy":
            s.append(f'<path d="M{x-9} 117 Q{x} 105 {x+9} 117" stroke="{OUT}" stroke-width="3.5" fill="none" {W}></path>')
        elif kind == "closed":
            s.append(f'<path d="M{x-9} 115 Q{x} 123 {x+9} 115" stroke="{OUT}" stroke-width="3.2" fill="none" {W}></path>')
            s.append(f'<path d="M{x+side*8} 116 L{x+side*12} 118" stroke="{OUT}" stroke-width="2.2" {W}></path>')
        elif kind == "blink":
            s.append(f'<path d="M{x-9} 117 L{x+9} 117" stroke="{OUT}" stroke-width="3.2" {W}></path>')
        elif kind == "squeeze":
            a = x + side * 6
            b = x - side * 6
            s.append(f'<path d="M{b} 110 L{a} 116 L{b} 122" stroke="{OUT}" stroke-width="3.2" fill="none" {W}></path>')
            s.append(f'<path d="M{a+side*2} 121 Q{a+side*5} 126 {a+side*2} 128 Q{a-side*1} 126 {a+side*2} 121 Z" fill="#8CCBF5" stroke="#4E95C9" stroke-width="1"></path>')
    return "".join(s)

def mouth(kind, k=1.0):
    if kind == "cat":
        return f'<path d="M94 128 Q97 131.5 100 128 Q103 131.5 106 128" stroke="{OUT}" stroke-width="2" fill="none" {W}></path>'
    if kind == "smile":
        return (f'<path d="M93 127 Q100 138 107 127 Z" fill="#963434" stroke="{OUT}" stroke-width="2" {W}></path>'
                '<ellipse cx="100" cy="133" rx="3.5" ry="2" fill="#FF808A"></ellipse>')
    if kind == "pant":
        return (f'<ellipse cx="100" cy="131" rx="4.5" ry="{4.5*k}" fill="#963434" stroke="{OUT}" stroke-width="2"></ellipse>'
                f'<ellipse cx="100" cy="{131+2.6*k}" rx="2.8" ry="1.6" fill="#FF808A"></ellipse>')
    if kind == "yawn":
        return (f'<ellipse cx="100" cy="{131+2*k}" rx="{4+3.5*k}" ry="{3+6.5*k}" fill="#963434" stroke="{OUT}" stroke-width="2"></ellipse>'
                f'<ellipse cx="100" cy="{133+5.5*k}" rx="{2.5+2.5*k}" ry="{1.5+1.3*k}" fill="#FF808A"></ellipse>')
    if kind == "wavy":
        return f'<path d="M93 130 Q96.5 127 100 130 Q103.5 133 107 130" stroke="{OUT}" stroke-width="2.2" fill="none" {W}></path>'
    if kind == "rest":
        return f'<path d="M96 129 Q100 132 104 129" stroke="{OUT}" stroke-width="2" fill="none" {W}></path>'
    if kind == "sleep":
        return f'<ellipse cx="100" cy="130" rx="2.6" ry="2" fill="#963434" stroke="{OUT}" stroke-width="1.6"></ellipse>'
    return ""

def blush(strong=False):
    s = []
    for cx in (66, 134):
        s.append(f'<ellipse cx="{cx}" cy="126" rx="{8.5 if strong else 7.5}" ry="{4.6 if strong else 4}" fill="#FFAAB8" opacity="{1 if strong else .85}"></ellipse>')
        for dx in (-3, 0, 3):
            s.append(f'<line x1="{cx+dx-1}" y1="127.5" x2="{cx+dx+1}" y2="124" stroke="#F07890" stroke-width="1.1" {W}></line>')
    return "".join(s)

def head(level, eye, mth, mk=1.0, ahoge=0, strong_blush=False):
    s = []
    s.append(f'<circle cx="100" cy="92" r="62" fill="{HAIR}" stroke="{HAIR_O}" stroke-width="3"></circle>')
    s.append(f'<ellipse cx="100" cy="112" rx="50" ry="40" fill="{SKIN}" stroke="{SKIN_OUT}" stroke-width="2.5"></ellipse>')
    s.append(f'<path d="M38.5 100 A62 62 0 0 1 161.5 100 L152 92 L142 104 L130 90 L118 104 L106 90 L94 104 L82 90 L70 104 L58 92 L48 104 Z" fill="{HAIR}" stroke="{HAIR_O}" stroke-width="3" {W}></path>')
    s.append(f'<path d="M64 52 Q100 34 136 52" stroke="#FFFFFF" stroke-width="4.5" fill="none" opacity=".75" {W}></path>')
    s.append(f'<path d="M80 60 Q78 76 82 88 M120 60 Q122 76 118 88" stroke="{HAIR_D}" stroke-width="2" fill="none" opacity=".7" {W}></path>')
    a = f"M100 31 C{97+ahoge} 18 {108+ahoge*1.5} 10 {115+ahoge*2} {16+abs(ahoge)*.5}"
    s.append(f'<path d="{a}" stroke="{HAIR_O}" stroke-width="6" fill="none" {W}></path>')
    s.append(f'<path d="{a}" stroke="{HAIR}" stroke-width="3" fill="none" {W}></path>')
    for x in (30, 154):
        s.append(f'<rect x="{x}" y="88" width="16" height="54" rx="8" fill="{HAIR}" stroke="{HAIR_O}" stroke-width="3"></rect>')
        s.append(f'<path d="M{x+5} 98 L{x+5} 130" stroke="{HAIR_D}" stroke-width="2" opacity=".7" {W}></path>')
    s.append(battery(level))
    s.append(eyes(eye))
    s.append(blush(strong_blush))
    s.append(mouth(mth, mk))
    return "".join(s)

def body():
    return (f'<path d="M74 200 C72 172 82 150 100 150 C118 150 128 172 126 200 Z" fill="{HOOD}" stroke="{OUT}" stroke-width="2.5" {W}></path>'
            f'<path d="M88 152 Q100 164 112 152" stroke="{HOOD_D}" stroke-width="3" fill="none" {W}></path>'
            f'<path d="M95 158 L94 168 M105 158 L106 168" stroke="#FFFFFF" stroke-width="2" {W}></path>'
            + "".join(f'<rect x="{92+i*6}" y="{190-h}" width="4" height="{h}" rx="1" fill="#FFFFFF" opacity=".85"></rect>' for i, h in enumerate((6, 10, 14))))

# ---------- 小道具 ----------
def sweat(x, y, s=1.0):
    return f'<path d="M{x} {y} Q{x+5*s} {y+8*s} {x} {y+11*s} Q{x-5*s} {y+8*s} {x} {y} Z" fill="#9AD4FA" stroke="#4E95C9" stroke-width="1.4"></path>'

def sparkle(x, y, r, c="#FFE178"):
    return f'<path d="M{x} {y-r} Q{x} {y} {x+r} {y} Q{x} {y} {x} {y+r} Q{x} {y} {x-r} {y} Q{x} {y} {x} {y-r} Z" fill="{c}"></path>'

def heart(x, y, c="#FF7896"):
    return f'<path d="M{x} {y+2} C{x} {y-3} {x+6} {y-3} {x+6} {y+2} C{x+6} {y-3} {x+12} {y-3} {x+12} {y+2} C{x+12} {y+7} {x+6} {y+10} {x+6} {y+12} C{x+6} {y+10} {x} {y+7} {x} {y+2} Z" fill="{c}"></path>'

def zz(x, y, size, op=1):
    return f'<text x="{x}" y="{y}" font-family="Arial Rounded MT Bold, Arial, sans-serif" font-weight="900" font-size="{size}" fill="#B7C3FF" stroke="{OUT}" stroke-width="1.6" paint-order="stroke" opacity="{op}">Z</text>'

def qmark(x, y, size=30):
    return (f'<circle cx="{x}" cy="{y-size*.33}" r="{size*.55}" fill="#FFFFFF" stroke="{OUT}" stroke-width="2.2"></circle>'
            f'<text x="{x}" y="{y}" text-anchor="middle" font-family="Arial, sans-serif" font-weight="900" font-size="{size}" fill="#E5534B">?</text>')

def puff(x, y, r, op=.9):
    return f'<circle cx="{x}" cy="{y}" r="{r}" fill="#FFFFFF" stroke="#B8C2CF" stroke-width="1.5" opacity="{op}"></circle>'

# ---------- 組合 ----------
def frame(level, pose):
    p = dict(dy=0, hdy=0, tilt=0, lean=0, eye="open", mouth="cat", mk=1.0, ahoge=0,
             arms="down", armk=0, legs="stand", legk=0, fx="", fx_front="", blush=False, shadow=1.0)
    p.update(pose)
    s = []
    sh = 34 * p["shadow"]
    s.append(f'<ellipse cx="100" cy="226" rx="{sh}" ry="5" fill="rgba(0,0,0,.28)"></ellipse>')
    s.append(p["fx"])
    s.append(f'<g transform="rotate({p["lean"]} 100 226)">')
    # 腳
    L = p["legs"]
    if L == "stand":
        s.append(leg(84) + leg(104))
    elif L == "walk":
        k = p["legk"]  # 0..3
        lifts = [(5, 0), (0, 0), (0, 5), (0, 0)][k]
        s.append(leg(84, lifts[0]) + leg(104, lifts[1]))
    elif L == "run":
        k = p["legk"]
        lifts = [(10, 0), (4, 2), (0, 10), (2, 4)][k]
        s.append(leg(84, lifts[0]) + leg(104, lifts[1]))
    elif L == "bent":
        s.append(leg(82, 3) + leg(106, 3))
    s.append(f'<g transform="translate(0 {p["dy"]})">')
    # 手（身體後面那層）
    A = p["arms"]; k = p["armk"]
    back_arms = ""
    front_arms = ""
    if A == "down":
        back_arms = arm(72, 160, 70, 174, 70, 188) + arm(128, 160, 130, 174, 130, 188)
    elif A == "walk":
        sw = [4, 0, -4, 0][k]
        back_arms = arm(72, 160, 69, 174, 68 + sw * .5, 187 - abs(sw) * .5) + arm(128, 160, 131, 174, 132 + sw * .5, 187 - abs(sw) * .5)
    elif A == "run":
        a, b = [(0, 1), (.5, .5), (1, 0), (.5, .5)][k]
        back_arms = arm(72, 160, 58, 170 + 8 * a, 66 + 6 * a, 178 - 14 * a) + arm(128, 160, 142, 170 + 8 * b, 134 - 6 * b, 178 - 14 * b)
    elif A == "cheer":
        back_arms = arm(74, 160, 50, 166, 30, 150 - 4 * k, HOOD) + arm(126, 160, 150, 166, 170, 150 - 4 * k, HOOD)
    elif A == "knees":
        front_arms = arm(74, 162, 76, 184, 88, 200) + arm(126, 162, 124, 184, 112, 200)
    elif A == "hold":
        front_arms = arm(74, 162, 78, 182, 95, 180) + arm(126, 162, 122, 182, 105, 180)
    elif A == "wave":
        back_arms = arm(72, 160, 70, 174, 70, 188)
        hx = 172 + (6 if k else -2)
        front_arms = arm(126, 160, 154, 160, hx, 124)
    elif A == "yawn":
        back_arms = arm(128, 160, 130, 174, 130, 188)
        front_arms = arm(74, 160, 66, 150, 86 + 2 * k, 141)
    s.append(back_arms)
    s.append(body())
    s.append(f'<g transform="translate(0 {p["hdy"]}) rotate({p["tilt"]} 100 150)">')
    s.append(head(level, p["eye"], p["mouth"], p["mk"], p["ahoge"], p["blush"]))
    s.append('</g>')
    s.append(front_arms)
    s.append('</g></g>')
    s.append(p["fx_front"])
    return '<svg xmlns="http://www.w3.org/2000/svg" width="300" height="360" viewBox="0 0 200 240">' + "".join(s) + "</svg>"

def speedlines(k):
    o = [0, 6, 12, 6][k]
    return "".join(f'<path d="M{8+o} {y} L{30+o} {y}" stroke="#FFFFFF" stroke-width="3" opacity=".8" {W}></path>'
                   for y in (150, 172, 196))

STATES = {
    "idle": [dict(), dict(dy=1, hdy=1.5, ahoge=-2)],
    "blink": [dict(eye="blink")],
    "happy": [dict(arms="cheer", eye="happy", mouth="smile", dy=-6, legs="walk", legk=0, shadow=.8, ahoge=3,
                   fx=sparkle(28, 70, 7) + heart(160, 20) + sparkle(176, 74, 6)),
              dict(arms="cheer", armk=1, eye="happy", mouth="smile", ahoge=-2,
                   fx=sparkle(24, 64, 5) + heart(164, 14) + sparkle(178, 80, 7, "#FFB3C6"))],
    "walk": [dict(arms="walk", armk=i, legs="walk", legk=i, dy=(-1.5 if i % 2 == 0 else 0), hdy=(-.5 if i % 2 == 0 else .5),
                  tilt=[-2, 0, 2, 0][i], ahoge=[-3, 0, 3, 0][i]) for i in range(4)],
    "run": [dict(arms="run", armk=i, legs="run", legk=i, lean=8, dy=(-4 if i % 2 == 0 else -1), hdy=(-1 if i % 2 == 0 else 1),
                 ahoge=-6, eye="open", mouth="pant", mk=.8, fx=speedlines(i),
                 fx_front=sweat(36 - i * 3, 72 + i * 2, .9)) for i in range(4)],
    "pant": [dict(arms="knees", legs="bent", dy=4, hdy=4 + k * 1.5, eye="half", mouth="pant", mk=.7 + .5 * k, ahoge=-5,
                  fx_front=sweat(160, 70 + k * 3) + sweat(34, 92, .8) + puff(124 + k * 4, 140 + k, 4 + k * 2, .85 - .3 * k)) for k in (0, 1)],
    "yawn": [dict(eye="half", mouth="pant", mk=.6, arms="down"),
             dict(eye="squeeze", mouth="yawn", mk=.5, arms="yawn", armk=0, hdy=-1, tilt=-3),
             dict(eye="squeeze", mouth="yawn", mk=1.0, arms="yawn", armk=1, hdy=-2, tilt=-5, fx_front=zz(30, 60, 13, .7)),
             dict(eye="closed", mouth="rest", arms="down", hdy=1, tilt=-2)],
    "sleep": [dict(eye="closed", mouth="sleep", tilt=8, hdy=3, dy=2, ahoge=-8,
                   fx_front=zz(26, 64, 16) + zz(14, 42, 11, .7) + puff(120, 132, 4, .7)),
              dict(eye="closed", mouth="sleep", tilt=9, hdy=4, dy=2.5, ahoge=-9,
                   fx_front=zz(24, 60, 18) + zz(10, 36, 12, .7) + puff(122, 132, 8, .75))],
    "worried": [dict(eye="small", mouth="wavy", arms="hold", ahoge=-k * 4, hdy=k,
                     fx_front=qmark(168, 46 - k * 4) + sweat(152, 80 + k * 3)) for k in (0, 1)],
    "wave": [dict(eye="happy", mouth="smile", arms="wave", armk=k, tilt=-3 + k * 2, blush=True, ahoge=2 - k * 4,
                  fx_front=f'<path d="M{180+k*6} 110 Q{186+k*6} 116 {182+k*6} 122 M{186+k*6} 104 Q{194+k*6} 114 {188+k*6} 126" stroke="#FFFFFF" stroke-width="2.4" fill="none" {W}></path>') for k in (0, 1)],
    "rest": [dict(eye="closed", mouth="rest", dy=3, hdy=3, legs="bent", shadow=1.1)],
}

def tray(level):
    hd = head(level, "open", "cat").replace(battery(level), battery(level, scale=2.3, cx=140, cy=40))
    return f'<svg xmlns="http://www.w3.org/2000/svg" width="64" height="64" viewBox="20 -6 170 170">{hd}</svg>'

def render(svg, path):
    sp = path[:-4] + ".svg"
    open(sp, "w").write(svg)
    subprocess.run(["rsvg-convert", sp, "-o", path], check=True)
    os.remove(sp)
    slim(path)


def slim(path):
    """瘦身：轉成 256 色調色盤 PNG（畫面看不出差別，檔案約小 75%）。有裝 pyoxipng 的話再無損壓縮一次。"""
    from PIL import Image
    im = Image.open(path).convert("RGBA")
    im.quantize(colors=256, method=Image.Quantize.FASTOCTREE, dither=Image.Dither.NONE).save(path, optimize=True)
    try:
        import oxipng
        oxipng.optimize(path, level=4, strip=oxipng.StripChunks.safe())
    except ImportError:
        pass

if __name__ == "__main__":
    # 用法：python art/gen_sprites.py（需要 rsvg-convert 和 Pillow；pyoxipng 可選）→ 覆寫 UsageBuddy/Sprites 與 UsageBuddy/Tray
    here = os.path.dirname(os.path.abspath(__file__))
    out = os.path.join(here, "..", "UsageBuddy", "Sprites")
    tdir = os.path.join(here, "..", "UsageBuddy", "Tray")
    os.makedirs(out, exist_ok=True); os.makedirs(tdir, exist_ok=True)
    n = 0
    for lv in LEVELS:
        for st, poses in STATES.items():
            for i, p in enumerate(poses):
                render(frame(lv, p), os.path.join(out, f"{st}_{i}_{lv}.png")); n += 1
        render(tray(lv), os.path.join(tdir, f"{lv}.png"))
    print(n, "frames")
