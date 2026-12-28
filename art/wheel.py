"""Disegna mod/wheel.png: anello, spicchio, arco, punta e icone della ruota. Serve Pillow. Uso: python art/wheel.py"""
import math, os
from PIL import Image, ImageDraw, ImageFilter

K = 4                      # si disegna 4 volte piu' grande e si riduce
CELL, ICON = 640, 128      # celle dell'atlante
OUT, IN = 300, 138         # raggi dell'anello, in pixel dell'atlante
WHITE = (255, 255, 255, 255)

def layer(size): 
    im = Image.new("RGBA", (size * K, size * K), (255, 255, 255, 0))
    return im, ImageDraw.Draw(im)
def small(im, size): return im.resize((size, size), Image.LANCZOS)
def polar(c, r, deg): a = math.radians(deg - 90); return (c + r * math.cos(a), c + r * math.sin(a))

def sector(r_in, r_out, a0, a1, gap):
    """Uno spicchio con i lati paralleli al raggio, cosi' lo spazio tra due e' largo uguale dentro e fuori."""
    c = CELL * K / 2
    outer, inner = math.degrees(gap / 2 / r_out), math.degrees(gap / 2 / r_in)
    pts = [polar(c, r_out * K, a0 + outer + (a1 - a0 - 2 * outer) * i / 80) for i in range(81)]
    pts += [polar(c, r_in * K, a1 - inner - (a1 - a0 - 2 * inner) * i / 80) for i in range(81)]
    return pts

def ring(n):
    h = 180 / n
    im, d = layer(CELL)
    for i in range(n): d.polygon(sector(IN, OUT, i * 2 * h - h, i * 2 * h + h, 7), fill=(17, 15, 12, 214))
    c = CELL * K / 2
    d.ellipse([c - (IN - 8) * K, c - (IN - 8) * K, c + (IN - 8) * K, c + (IN - 8) * K], fill=(17, 15, 12, 190))
    for r, w, a in ((OUT + 7, 2, 150), (IN - 8, 2, 120)):
        d.ellipse([c - r * K, c - r * K, c + r * K, c + r * K], outline=(178, 158, 116, a), width=w * K)
    return small(im, CELL)

def wedge(n):
    im, d = layer(CELL)
    d.polygon(sector(IN, OUT, -180 / n, 180 / n, 7), fill=WHITE)
    out = small(im, CELL)
    # Piu' pieno verso il bordo esterno.
    px, c = out.load(), CELL / 2
    for y in range(CELL // 2):
        for x in range(CELL):
            r, g, b, a = px[x, y]
            if a: px[x, y] = (r, g, b, int(a * (0.45 + 0.55 * min(1, max(0, (math.hypot(x - c, y - c) - IN) / (OUT - IN))))))
    return out

def arc(n):
    im, d = layer(CELL)
    d.polygon(sector(OUT - 9, OUT, -180 / n, 180 / n, 7), fill=WHITE)
    return small(im, CELL)

def tip(n):
    im, d = layer(CELL)
    c = CELL * K / 2
    d.polygon([polar(c, (IN - 14) * K, 0), polar(c, (IN - 32) * K, -8), polar(c, (IN - 32) * K, 8)], fill=WHITE)
    return small(im, CELL)

def icon(draw):
    im, d = layer(ICON)
    draw(d, lambda *v: [x * K for x in v], im)
    return small(im, ICON)

def cross(d, s, im): d.rounded_rectangle(s(50, 20, 78, 108), 5 * K, WHITE); d.rounded_rectangle(s(20, 50, 108, 78), 5 * K, WHITE)

def shield(d, s, im):
    def shape(m):
        pts = [(64, 14 + m)] + [(64 + (42 - m) * t, 14 + m + 13 * t ** 1.6) for t in (0.25, 0.5, 0.75, 1)]
        pts += [(64 + (42 - m) * math.cos(a) ** 0.75, 62 + (52 - m * 1.25) * math.sin(a)) for a in [math.pi / 2 * i / 24 for i in range(25)]]
        return [(x * K, y * K) for x, y in pts + [(128 - x, y) for x, y in reversed(pts)]]
    d.polygon(shape(0), fill=WHITE); d.polygon(shape(9), fill=(255, 255, 255, 0))
    half = Image.new("L", im.size, 0); ImageDraw.Draw(half).polygon(shape(16), fill=255)
    ImageDraw.Draw(half).rectangle(s(64, 0, 128, 128), fill=0)
    im.paste(WHITE, mask=half)

def pin(d, s, im):
    d.ellipse(s(34, 14, 94, 74), fill=WHITE); d.polygon(s(37, 58, 91, 58, 64, 112), fill=WHITE)
    d.ellipse(s(51, 31, 77, 57), fill=(255, 255, 255, 0))

def eye(d, s, im):
    top = [(12 + 104 * i / 40, 64 - 34 * math.sin(math.pi * i / 40)) for i in range(41)]
    pts = top + [(x, 128 - y) for x, y in reversed(top)]
    d.line([(x * K, y * K) for x, y in pts + pts[:2]], fill=WHITE, width=9 * K, joint="curve")
    d.ellipse(s(48, 48, 80, 80), fill=WHITE)
    d.line(s(30, 110, 104, 22), fill=(255, 255, 255, 0), width=25 * K); d.line(s(26, 110, 100, 22), fill=WHITE, width=9 * K)

def flag(d, s, im):
    d.rounded_rectangle(s(28, 14, 38, 114), 4 * K, WHITE)
    up = [(38 + 66 * i / 30, 22 + 7 * math.sin(math.tau * i / 30)) for i in range(31)]
    d.polygon([(x * K, y * K) for x, y in up + [(x, y + 46) for x, y in reversed(up)]], fill=WHITE)

def bow(d, s, im):
    d.arc(s(-22, 14, 86, 114), -78, 78, fill=WHITE, width=9 * K)
    d.line(s(42, 16, 42, 112), fill=WHITE, width=4 * K)
    d.line(s(16, 64, 104, 64), fill=WHITE, width=8 * K); d.polygon(s(96, 48, 122, 64, 96, 80), fill=WHITE)
    d.polygon(s(8, 52, 20, 52, 30, 64, 20, 76, 8, 76, 18, 64), fill=WHITE)

CLEAR = (255, 255, 255, 0)
def line(d, pts, w, fill=WHITE):
    d.line([(x * K, y * K) for x, y in pts], fill=fill, width=int(w * K), joint="curve")
    for x, y in (pts[0], pts[-1]): d.ellipse([(x - w / 2) * K, (y - w / 2) * K, (x + w / 2) * K, (y + w / 2) * K], fill=fill)
def poly(d, pts, fill=WHITE): d.polygon([(x * K, y * K) for x, y in pts], fill=fill)
def box(d, s, x0, y0, x1, y1, r=5, fill=WHITE): d.rounded_rectangle(s(x0, y0, x1, y1), r * K, fill)

def hammer(d, s, im):
    line(d, [(28, 104), (78, 50)], 13)
    poly(d, [(52, 26), (68, 12), (112, 54), (97, 70)]); poly(d, [(40, 40), (56, 24), (72, 40), (56, 56)])
def horn(d, s, im):
    poly(d, [(18, 50), (44, 50), (84, 22), (84, 100), (44, 74), (18, 74)]); poly(d, [(32, 78), (48, 78), (56, 106), (42, 106)])
    d.arc(s(70, 38, 106, 84), -55, 55, fill=WHITE, width=8 * K); d.arc(s(66, 22, 122, 100), -52, 52, fill=WHITE, width=8 * K)
def bag(d, s, im):
    d.arc(s(42, 10, 86, 58), 180, 360, fill=WHITE, width=9 * K)
    box(d, s, 22, 34, 106, 112, 16); box(d, s, 22, 64, 106, 71, 0, CLEAR); box(d, s, 54, 58, 74, 82, 4, CLEAR); box(d, s, 59, 58, 69, 76, 2)
def bars(d, s, im):
    for x, y in ((18, 72), (44, 50), (70, 30), (96, 14)): box(d, s, x, y, x + 17, 112, 3)
def folded(d, s, im):
    poly(d, [(12, 30), (44, 18), (44, 98), (12, 110)]); poly(d, [(49, 18), (79, 30), (79, 110), (49, 98)]); poly(d, [(84, 30), (116, 18), (116, 98), (84, 110)])
def flask(d, s, im):
    poly(d, [(52, 20), (76, 20), (76, 52), (106, 100), (100, 112), (28, 112), (22, 100), (52, 52)]); box(d, s, 44, 12, 84, 23, 4)
    poly(d, [(60, 24), (68, 24), (68, 54), (80, 73), (48, 73), (60, 54)], CLEAR)
def people(d, s, im):
    for x, y, r in ((30, 48, 12), (98, 48, 12)):
        d.ellipse(s(x - r, y - r, x + r, y + r), fill=WHITE); d.pieslice(s(x - 22, 64, x + 22, 128), 180, 360, fill=WHITE)
    d.ellipse(s(43, 15, 85, 57), fill=CLEAR); d.pieslice(s(28, 54, 100, 154), 180, 360, fill=CLEAR)
    d.ellipse(s(48, 20, 80, 52), fill=WHITE); d.pieslice(s(34, 60, 94, 148), 180, 360, fill=WHITE)
    d.rectangle(s(0, 98, 128, 128), fill=CLEAR)
def book(d, s, im):
    poly(d, [(60, 34), (44, 24), (12, 24), (12, 98), (44, 98), (60, 108)]); poly(d, [(68, 34), (84, 24), (116, 24), (116, 98), (84, 98), (68, 108)])
    for y in (44, 60, 76): line(d, [(24, y), (46, y + 2)], 5, CLEAR); line(d, [(82, y + 2), (104, y)], 5, CLEAR)
def buoy(d, s, im):
    d.ellipse(s(14, 14, 114, 114), fill=WHITE); d.ellipse(s(44, 44, 84, 84), fill=CLEAR)
    for a in (45, 135, 225, 315):
        for o in (-13, 13): line(d, [polar1(64, 14, a + o * 1.9), polar1(64, 54, a + o)], 5, CLEAR)
def polar1(c, r, deg): a = math.radians(deg); return (c + r * math.cos(a), c + r * math.sin(a))
def kit(d, s, im):
    box(d, s, 42, 18, 86, 48, 9); box(d, s, 51, 27, 77, 48, 3, CLEAR); box(d, s, 14, 36, 114, 108, 10)
    box(d, s, 57, 50, 71, 94, 2, CLEAR); box(d, s, 42, 65, 86, 79, 2, CLEAR)
def pick(d, s, im):
    line(d, [(30, 106), (80, 44)], 12)
    pts = [(26, 28), (56, 18), (86, 28), (106, 52), (110, 86), (92, 60), (74, 42), (54, 32)]
    poly(d, pts)
def fast(d, s, im):
    for x in (20, 48, 76): line(d, [(x, 30), (x + 28, 64), (x, 98)], 12)

def person(d, s, x, y, k):
    d.ellipse(s(x - 12 * k, y, x + 12 * k, y + 24 * k), fill=WHITE); d.pieslice(s(x - 22 * k, y + 29 * k, x + 22 * k, y + 101 * k), 180, 360, fill=WHITE)
def follow(d, s, im):
    person(d, s, 88, 12, 1.15); person(d, s, 34, 54, 0.85)
    line(d, [(22, 40), (22, 24), (46, 24)], 7); poly(d, [(42, 11), (60, 24), (42, 37)])
def hourglass(d, s, im):
    box(d, s, 26, 12, 102, 24, 4); box(d, s, 26, 104, 102, 116, 4)
    poly(d, [(35, 28), (93, 28), (93, 36), (70, 64), (93, 92), (93, 100), (35, 100), (35, 92), (58, 64), (35, 36)])
    poly(d, [(45, 36), (83, 36), (76, 45), (52, 45)], CLEAR); poly(d, [(64, 71), (80, 90), (48, 90)], CLEAR)
def goto(d, s, im):
    d.ellipse(s(14, 74, 114, 116), outline=WHITE, width=8 * K)
    d.rectangle(s(42, 60, 86, 90), fill=CLEAR); box(d, s, 57, 12, 71, 66, 3); poly(d, [(38, 58), (90, 58), (64, 96)])
def swords(d, s, im):
    for m in (lambda x: x, lambda x: 128 - x):
        g = lambda pts: [(m(x), y) for x, y in pts]
        line(d, g([(98, 22), (38, 82)]), 20, CLEAR)
        poly(d, g([(108, 12), (106, 30), (44, 92), (34, 82), (92, 20)]))
        line(d, g([(24, 72), (54, 102)]), 9); line(d, g([(36, 90), (20, 106)]), 11)

def wing(d, s, im):
    for x, y in ((64, 24), (40, 58), (88, 58), (16, 92), (112, 92)): d.ellipse(s(x - 13, y - 13, x + 13, y + 13), fill=WHITE)

# Le pagine della ruota, nell'ordine di s_pages in src/QuickWheel.cs.
PAGES = ((cross, shield, pin, flag, hammer, bow, horn, eye),
         (follow, shield, hourglass, goto, swords, kit, buoy, flag, wing),
         (bag, bars, folded, flask, people, book, buoy, kit, pick, fast))
ROW = CELL * 4 // ICON      # icone per riga
sheet = Image.new("RGBA", (CELL * 4, CELL * len(PAGES) + ICON * 2), CLEAR)
at = 0
for row, icons in enumerate(PAGES):
    for i, part in enumerate((ring, wedge, arc, tip)): sheet.paste(part(len(icons)), (i * CELL, row * CELL))
    for draw in icons:
        sheet.paste(icon(draw), (at % ROW * ICON, CELL * len(PAGES) + at // ROW * ICON))
        at += 1
sheet.save(os.path.join(os.path.dirname(__file__), "..", "mod", "wheel.png"), optimize=True)
