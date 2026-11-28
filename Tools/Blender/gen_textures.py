# Рисованные текстуры для бункера: плакаты, флаг, карта, табло, радио, фото-карточки.
# Символика вымышленная (эмблема: штурвал гермодвери в шестерне).
import os, random, math
from PIL import Image, ImageDraw, ImageFont, ImageFilter

random.seed(3)
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "textures")
os.makedirs(OUT, exist_ok=True)
FB = "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"
FC = "/usr/share/fonts/truetype/dejavu/DejaVuSansCondensed-Bold.ttf"
if not os.path.exists(FC): FC = FB
RED, CREAM, INK = (178, 44, 32), (226, 210, 172), (40, 34, 30)

def font(sz, f=FC): return ImageFont.truetype(f, sz)

def aged(img, strength=1.0):
    """Пожелтение, пятна, тёмные края — 'старая бумага'."""
    w, h = img.size
    over = Image.new("L", (w, h), 0); d = ImageDraw.Draw(over)
    for _ in range(int(40*strength)):
        x, y, r = random.randint(0, w), random.randint(0, h), random.randint(10, w//5)
        d.ellipse((x-r, y-r, x+r, y+r), fill=random.randint(8, 30))
    for i in range(30):  # виньетка по краям
        d.rectangle((i, i, w-i, h-i), outline=int(70*(1-i/30)*strength))
    over = over.filter(ImageFilter.GaussianBlur(w/60))
    brown = Image.new("RGB", (w, h), (120, 85, 40))
    img = Image.composite(brown, img, over)
    noise = Image.effect_noise((w, h), 18).convert("RGB")
    return Image.blend(img, noise, 0.06)

def emblem(d, cx, cy, R, col, bg):
    """Вымышленный герб: шестерня + штурвал гермодвери."""
    teeth = 12
    pts = []
    for i in range(teeth*4):
        a = 2*math.pi*i/(teeth*4)
        r = R if (i % 4) in (1, 2) else R*0.84
        pts.append((cx+r*math.cos(a), cy+r*math.sin(a)))
    d.polygon(pts, fill=col)
    d.ellipse((cx-R*0.7, cy-R*0.7, cx+R*0.7, cy+R*0.7), fill=bg)
    d.ellipse((cx-R*0.58, cy-R*0.58, cx+R*0.58, cy+R*0.58), outline=col, width=max(3, int(R*0.09)))
    for i in range(3):
        a = math.pi*i/3
        dx, dy = R*0.58*math.cos(a), R*0.58*math.sin(a)
        d.line((cx-dx, cy-dy, cx+dx, cy+dy), fill=col, width=max(3, int(R*0.08)))
    d.ellipse((cx-R*0.14, cy-R*0.14, cx+R*0.14, cy+R*0.14), fill=col)

def center_text(d, y, text, f, fill, w, margin=40):
    while d.textlength(text, font=f) > w - 2*margin and f.size > 10:
        f = ImageFont.truetype(f.path, f.size - 2)
    tw = d.textlength(text, font=f); d.text(((w-tw)/2, y), text, font=f, fill=fill)

# --- Плакат 1: "БУДЬ ГОТОВ!" с противогазом ---
def poster_ready():
    w, h = 600, 840
    im = Image.new("RGB", (w, h), CREAM); d = ImageDraw.Draw(im)
    d.polygon([(0, 0), (w, 0), (w, 120), (0, 260)], fill=RED)
    emblem(d, 90, 90, 55, CREAM, RED)
    # силуэт в противогазе (стилизованно)
    cx, cy = 320, 300
    d.ellipse((cx-150, cy-170, cx+150, cy+170), fill=RED)                 # голова/капюшон
    d.rectangle((cx-170, cy+120, cx+170, cy+215), fill=RED)               # плечи
    d.ellipse((cx-220, cy+150, cx+220, cy+262), fill=RED)
    for ex in (-62, 62):
        d.ellipse((cx+ex-42, cy-55, cx+ex+42, cy+29), fill=CREAM)        # окуляры
        d.ellipse((cx+ex-30, cy-43, cx+ex+30, cy+17), fill=(160, 150, 120))
    d.rounded_rectangle((cx-40, cy+50, cx+40, cy+140), 12, fill=CREAM)   # фильтр
    for k in range(4): d.line((cx-28, cy+68+k*18, cx+28, cy+68+k*18), fill=RED, width=5)
    center_text(d, 590, "БУДЬ", font(104), RED, w)
    center_text(d, 700, "ГОТОВ!", font(104), RED, w)
    aged(im).save(os.path.join(OUT, "poster_ready.png"))

# --- Плакат 2: "ГРАЖДАНСКАЯ ОБОРОНА" ---
def poster_civil():
    w, h = 600, 840
    im = Image.new("RGB", (w, h), CREAM); d = ImageDraw.Draw(im)
    center_text(d, 40, "ГРАЖДАНСКАЯ", font(70), RED, w)
    center_text(d, 120, "ОБОРОНА", font(78), RED, w)
    d.line((60, 215, w-60, 215), fill=INK, width=4)
    # знак радиации
    cx, cy, R = 180, 360, 110
    d.ellipse((cx-R, cy-R, cx+R, cy+R), fill=(232, 190, 60), outline=INK, width=6)
    for i in range(3):
        a0 = -90 + i*120 - 30
        d.pieslice((cx-R*0.85, cy-R*0.85, cx+R*0.85, cy+R*0.85), a0, a0+60, fill=INK)
    d.ellipse((cx-R*0.28, cy-R*0.28, cx+R*0.28, cy+R*0.28), fill=(232, 190, 60))
    d.ellipse((cx-R*0.17, cy-R*0.17, cx+R*0.17, cy+R*0.17), fill=INK)
    # домик-убежище
    hx, hy = 430, 360
    d.polygon([(hx-110, hy-10), (hx, hy-110), (hx+110, hy-10)], outline=INK, fill=None, width=10)
    d.rectangle((hx-80, hy-10, hx+80, hy+110), outline=INK, width=10)
    d.rectangle((hx-25, hy+40, hx+25, hy+110), fill=RED)
    for i, t in enumerate(("ЗНАЙ", "СОБЛЮДАЙ", "ДЕЙСТВУЙ")):
        center_text(d, 540 + i*90, t, font(66), RED, w)
    aged(im).save(os.path.join(OUT, "poster_civil.png"))

# --- Флаг-вымпел с вымышленным гербом ---
def banner():
    w, h = 400, 700
    im = Image.new("RGB", (w, h), (150, 30, 24)); d = ImageDraw.Draw(im)
    d.rectangle((14, 14, w-14, h-14), outline=(214, 170, 70), width=6)
    emblem(d, w//2, 250, 120, (214, 170, 70), (150, 30, 24))
    center_text(d, 430, "УБЕЖИЩЕ", font(58), (214, 170, 70), w)
    center_text(d, 500, "№ 7", font(90), (214, 170, 70), w)
    for x in range(30, w-20, 34): d.polygon([(x, h-14), (x+17, h-14), (x+8, h)], fill=(214, 170, 70))
    aged(im, 0.6).save(os.path.join(OUT, "banner.png"))

# --- Карта района ---
def map_tex():
    w, h = 1024, 760
    im = Image.new("RGB", (w, h), (222, 204, 160)); d = ImageDraw.Draw(im)
    for x in range(0, w, 64): d.line((x, 0, x, h), fill=(196, 176, 130), width=1)
    for y in range(0, h, 64): d.line((0, y, w, y), fill=(196, 176, 130), width=1)
    pts = [(0, 520)]; x = 0
    while x < w: x += random.randint(40, 90); pts.append((x, pts[-1][1] + random.randint(-40, 30)))
    d.line(pts, fill=(90, 120, 150), width=16)                        # река
    for _ in range(14):                                                # дороги
        p = [(random.randint(0, w), random.randint(0, h))]
        for _ in range(5): p.append((p[-1][0] + random.randint(-200, 200), p[-1][1] + random.randint(-160, 160)))
        d.line(p, fill=(120, 90, 60), width=random.choice((3, 4, 6)))
    for _ in range(40):                                                # кварталы
        x, y = random.randint(0, w), random.randint(0, h)
        d.rectangle((x, y, x+random.randint(14, 40), y+random.randint(14, 40)), outline=(110, 85, 60), width=2)
    d.ellipse((560, 260, 720, 400), outline=(170, 40, 30), width=5)    # обведено карандашом
    d.line((600, 300, 680, 360), fill=(170, 40, 30), width=5); d.line((680, 300, 600, 360), fill=(170, 40, 30), width=5)
    d.text((40, 30), "СХЕМА РАЙОНА  Л-14", font=font(34), fill=(70, 55, 40))
    im = aged(im, 0.8)
    im.save(os.path.join(OUT, "map.png"))

# --- Перекидное табло ---
def counter(text="0007"):
    w, h = 800, 260
    im = Image.new("RGB", (w, h), (34, 33, 30)); d = ImageDraw.Draw(im)
    f = font(190, FB)
    tw = (w-60)/len(text)
    for i, ch in enumerate(text):
        x0 = 30 + i*tw + 8
        d.rounded_rectangle((x0, 20, x0+tw-16, h-20), 10, fill=(58, 56, 52))
        cw = d.textlength(ch, font=f)
        d.text((x0 + (tw-16-cw)/2, 22), ch, font=f, fill=(232, 226, 210))
        d.line((x0, h//2, x0+tw-16, h//2), fill=(20, 20, 18), width=5)
    im.save(os.path.join(OUT, "counter.png"))

# --- Передняя панель радио ---
def radio_panel():
    w, h = 800, 420
    im = Image.new("RGB", (w, h), (92, 58, 34)); d = ImageDraw.Draw(im)
    d.rounded_rectangle((20, 20, w-20, h-20), 24, fill=(70, 44, 26))
    d.rounded_rectangle((40, 50, 380, 370), 20, fill=(150, 128, 92))   # ткань динамика
    for y in range(60, 370, 14): d.line((50, y, 370, y), fill=(120, 100, 70), width=5)
    d.rounded_rectangle((420, 60, 760, 210), 14, fill=(240, 190, 100))  # шкала
    for i in range(18):
        x = 440 + i*18; d.line((x, 120, x, 150 if i % 3 else 165), fill=(80, 50, 20), width=3)
    d.text((440, 70), "ДВ  СВ  КВ  УКВ", font=font(30), fill=(90, 55, 25))
    d.line((560, 95, 560, 200), fill=(190, 40, 20), width=5)
    d.text((440, 250), "РАССВЕТ-2", font=font(46), fill=(210, 180, 120))
    im.save(os.path.join(OUT, "radio_panel.png"))

# --- Фото-карточки персонажей ---
def photo(i):
    w, h = 300, 380
    g = random.randint(150, 190)
    im = Image.new("RGB", (w, h), (236, 230, 214)); d = ImageDraw.Draw(im)
    d.rectangle((18, 18, w-18, h-80), fill=(g, g-6, g-16))
    sx, sy = random.randint(130, 170), random.randint(110, 140)
    dk = (60, 54, 48)
    d.ellipse((sx-52, sy-62, sx+52, sy+62), fill=dk)
    d.ellipse((sx-115, sy+75, sx+115, sy+260), fill=dk)
    d.rectangle((18, h-80, w-18, h-18), fill=(236, 230, 214))
    for k in range(2): d.line((34, h-62+k*20, w-34-random.randint(0, 80), h-62+k*20), fill=(110, 100, 90), width=5)
    aged(im, 0.7).save(os.path.join(OUT, f"photo_{i}.png"))

# --- Этикетка консервов ---
def can_label(name, col, text):
    w, h = 512, 128
    im = Image.new("RGB", (w, h), col); d = ImageDraw.Draw(im)
    d.rectangle((0, 18, w, h-18), fill=(232, 220, 190))
    for k in range(2):
        f = font(36); tw = d.textlength(text, font=f)
        d.text((k*w//2 + (w//2 - tw)/2, 38), text, font=f, fill=col)
    aged(im, 0.5).save(os.path.join(OUT, f"can_{name}.png"))

poster_ready(); poster_civil(); banner(); map_tex(); counter(); radio_panel()
for i in range(4): photo(i)
can_label("meat", (150, 40, 30), "ТУШЁНКА"); can_label("fish", (40, 80, 120), "СКУМБРИЯ")
can_label("milk", (60, 110, 70), "СГУЩЁНКА")
print("textures ok")
