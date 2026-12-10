# Anti Heat Guard — генератор иконки: щит с градусником.
# Рисуем в 1024x1024 с даунскейлом (чистое сглаживание), затем собираем многослойный .ico.
import math
from PIL import Image, ImageDraw

S = 1024


def shield_path(s):
    """Контур щита: скруглённый верх, заострённый низ. Координаты в долях s."""
    pts = [(0.22 * s, 0.10 * s), (0.78 * s, 0.10 * s)]
    # правый верхний угол (дуга)
    cx, cy, r = 0.78 * s, 0.20 * s, 0.10 * s
    for a in range(-90, 1, 6):
        pts.append((cx + r * math.cos(math.radians(a)), cy + r * math.sin(math.radians(a))))
    pts.append((0.88 * s, 0.52 * s))
    # правая нижняя кривая к острию
    p0, p1, p2 = (0.88 * s, 0.52 * s), (0.86 * s, 0.82 * s), (0.50 * s, 0.94 * s)
    for t_i in range(1, 17):
        t = t_i / 16
        x = (1 - t) ** 2 * p0[0] + 2 * (1 - t) * t * p1[0] + t ** 2 * p2[0]
        y = (1 - t) ** 2 * p0[1] + 2 * (1 - t) * t * p1[1] + t ** 2 * p2[1]
        pts.append((x, y))
    # левая нижняя кривая (зеркально)
    p0, p1, p2 = (0.50 * s, 0.94 * s), (0.14 * s, 0.82 * s), (0.12 * s, 0.52 * s)
    for t_i in range(1, 17):
        t = t_i / 16
        x = (1 - t) ** 2 * p0[0] + 2 * (1 - t) * t * p1[0] + t ** 2 * p2[0]
        y = (1 - t) ** 2 * p0[1] + 2 * (1 - t) * t * p1[1] + t ** 2 * p2[1]
        pts.append((x, y))
    pts.append((0.12 * s, 0.20 * s))
    # левый верхний угол (дуга)
    cx, cy, r = 0.22 * s, 0.20 * s, 0.10 * s
    for a in range(180, 269, 6):
        pts.append((cx + r * math.cos(math.radians(a)), cy + r * math.sin(math.radians(a))))
    return pts


def vertical_gradient(size, stops):
    """Вертикальный градиент по списку (позиция 0..1, (r,g,b))."""
    w, h = size
    grad = Image.new("RGB", (1, h))
    for y in range(h):
        t = y / max(h - 1, 1)
        for i in range(len(stops) - 1):
            t0, c0 = stops[i]
            t1, c1 = stops[i + 1]
            if t0 <= t <= t1:
                k = (t - t0) / max(t1 - t0, 1e-6)
                grad.putpixel((0, y), tuple(round(c0[j] + (c1[j] - c0[j]) * k) for j in range(3)))
                break
    return grad.resize((w, h))


def rounded_rect(draw, box, radius, **kw):
    draw.rounded_rectangle(box, radius=radius, **kw)


img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)

shield = shield_path(S)

# --- заливка щита: глубокий синий градиент ---
mask = Image.new("L", (S, S), 0)
ImageDraw.Draw(mask).polygon(shield, fill=255)
fill = vertical_gradient((S, S), [
    (0.00, (37, 99, 235)),    # #2563eb
    (0.55, (30, 64, 175)),    # #1e40af
    (1.00, (15, 23, 42)),     # #0f172a
])
img.paste(fill, (0, 0), mask)

# --- рамка щита ---
d.line(shield + [shield[0]], fill=(147, 197, 253, 255), width=int(0.028 * S), joint="curve")

# мягкое внутреннее свечение сверху
glow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
ImageDraw.Draw(glow).ellipse([0.18 * S, -0.25 * S, 0.82 * S, 0.35 * S], fill=(96, 165, 250, 70))
img = Image.alpha_composite(img, Image.composite(glow, Image.new("RGBA", (S, S), (0, 0, 0, 0)), mask))
d = ImageDraw.Draw(img)

# --- градусник ---
cx = 0.50 * S
tube_w = 0.150 * S
tube_top = 0.230 * S
tube_bot = 0.640 * S
bulb_r = 0.135 * S
bulb_cy = 0.715 * S

# белое тело (трубка + колба)
rounded_rect(d, [cx - tube_w / 2, tube_top, cx + tube_w / 2, tube_bot], tube_w / 2, fill=(248, 250, 252, 255))
d.ellipse([cx - bulb_r, bulb_cy - bulb_r, cx + bulb_r, bulb_cy + bulb_r], fill=(248, 250, 252, 255))

# «ртуть»: тепловой градиент снизу вверх
merc_w = tube_w * 0.46
merc_top = 0.400 * S
merc_mask = Image.new("L", (S, S), 0)
md = ImageDraw.Draw(merc_mask)
rounded_rect(md, [cx - merc_w / 2, merc_top, cx + merc_w / 2, bulb_cy], merc_w / 2, fill=255)
md.ellipse([cx - bulb_r * 0.72, bulb_cy - bulb_r * 0.72, cx + bulb_r * 0.72, bulb_cy + bulb_r * 0.72], fill=255)
merc = vertical_gradient((S, S), [
    (0.00, (250, 204, 21)),   # #facc15 — жёлтый сверху колонки
    (0.45, (249, 115, 22)),   # #f97316
    (1.00, (220, 38, 38)),    # #dc2626 — красная колба
])
img.paste(merc, (0, 0), merc_mask)
d = ImageDraw.Draw(img)

# блик на колбе
d.ellipse([cx - bulb_r * 0.42, bulb_cy - bulb_r * 0.52, cx - bulb_r * 0.05, bulb_cy - bulb_r * 0.15],
          fill=(255, 255, 255, 90))

# деления на трубке
for i, ty in enumerate((0.30, 0.37, 0.44, 0.51)):
    y = ty * S
    ln = 0.055 * S if i % 2 == 0 else 0.038 * S
    d.line([cx + tube_w / 2 - 0.012 * S, y, cx + tube_w / 2 - 0.012 * S - ln, y],
           fill=(30, 64, 175, 255), width=int(0.012 * S))

# --- сохраняем PNG-превью и многослойный ICO ---
img_256 = img.resize((256, 256), Image.LANCZOS)
img_256.save("Assets/app.png")

sizes = [(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)]
img.save("Assets/app.ico", sizes=[(w, h) for w, h in sizes])
print("OK: Assets/app.png, Assets/app.ico")
