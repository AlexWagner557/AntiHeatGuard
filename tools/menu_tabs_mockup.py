# Макет: окно настроек Anti Heat Guard с вкладками + укороченное трей-меню.
from PIL import Image, ImageDraw, ImageFont

W, H = 920, 580
img = Image.new("RGBA", (W, H), (11, 18, 32, 255))
d = ImageDraw.Draw(img)

F = "C:/Windows/Fonts/segoeui.ttf"
FB = "C:/Windows/Fonts/segoeuib.ttf"
def font(size, bold=False):
    return ImageFont.truetype(FB if bold else F, size)

INK = (226, 232, 240, 255)
DIM = (148, 163, 184, 255)
ACCENT = (59, 130, 246, 255)
CARD = (30, 41, 59, 255)
FIELD = (15, 23, 42, 255)
BORDER = (71, 85, 105, 255)
HOT = (249, 115, 22, 255)

def rr(box, r, **kw):
    d.rounded_rectangle(box, radius=r, **kw)

def text(x, y, s, f, fill=INK, bold=False):
    d.text((x, y), s, font=font(f, bold), fill=fill)

def radio(x, y, label, on, sub=None):
    d.ellipse([x, y + 3, x + 16, y + 19], outline=ACCENT if on else BORDER, width=2,
              fill=None)
    if on:
        d.ellipse([x + 4, y + 7, x + 12, y + 15], fill=ACCENT)
    text(x + 24, y, label, 14)
    if sub:
        text(x + 24, y + 20, sub, 11, DIM)

def check(x, y, label, on):
    rr([x, y + 2, x + 16, y + 18], 4, outline=ACCENT if on else BORDER, width=2,
       fill=ACCENT if on else None)
    if on:
        d.line([x + 3, y + 10, x + 7, y + 14, x + 13, y + 5], fill=(255, 255, 255, 255), width=2)
    text(x + 24, y, label, 14)

def spin(x, y, w, value, unit=""):
    rr([x, y, x + w, y + 24], 6, fill=FIELD, outline=BORDER, width=1)
    text(x + 10, y + 3, value, 14)
    if unit:
        text(x + w + 6, y + 3, unit, 13, DIM)
    d.polygon([(x + w - 16, y + 8), (x + w - 8, y + 8), (x + w - 12, y + 4)], fill=DIM)
    d.polygon([(x + w - 16, y + 16), (x + w - 8, y + 16), (x + w - 12, y + 20)], fill=DIM)

# ---------- окно настроек с вкладками ----------
wx, wy, ww, wh = 20, 20, 600, 540
rr([wx, wy, wx + ww, wy + wh], 14, fill=(17, 24, 39, 255), outline=BORDER, width=1)

# заголовок с иконкой-щитом
icon = Image.open(r"C:\Projects\C#\TrayTempMonitor\SysTempControl\AntiHeatGuard.WinForms\Assets\app.png").resize((30, 30), Image.LANCZOS)
img.paste(icon, (wx + 16, wy + 12), icon)
text(wx + 56, wy + 16, "Anti Heat Guard — настройки", 17, INK)

# вкладки
tabs = ["Датчики", "Вентиляторы", "Профили и группы", "Питание", "Общие"]
tx = wx + 14
ty = wy + 56
active = 3
for i, name in enumerate(tabs):
    w = d.textlength(name, font=font(13, True)) + 28
    if i == active:
        rr([tx, ty, tx + w, ty + 30], 8, fill=ACCENT)
        text(tx + 14, ty + 6, name, 13, (255, 255, 255, 255))
    else:
        rr([tx, ty, tx + w, ty + 30], 8, fill=CARD)
        text(tx + 14, ty + 6, name, 13, DIM)
    tx += w + 8

cx, cw = wx + 14, ww - 28
cy = ty + 44

def card(y, h, title):
    rr([cx, y, cx + cw, y + h], 10, fill=CARD)
    text(cx + 14, y + 10, title, 14, (147, 197, 253, 255), bold=True)
    return y + 38

# карточка «Выключение ПК»
y = card(cy, 118, "Выключение ПК")
radio(cx + 16, y, "Не выключать", False)
radio(cx + 170, y, "Через", True)
spin(cx + 236, y - 2, 66, "45", "мин")
radio(cx + 360, y, "В", False)
spin(cx + 392, y - 2, 66, "23:30")
text(cx + 16, y + 30, "Таймер сохраняется между перезапусками. Отмена — тут же или shutdown /a.", 11, DIM)

# карточка «Бодрствование»
y2 = cy + 128
y = card(y2, 92, "Бодрствование (не спать и не гасить экран)")
radio(cx + 16, y, "Стандартное (по схеме питания)", False)
radio(cx + 16, y + 26, "Бесконечно", False)
radio(cx + 150, y + 26, "В течение", True)
spin(cx + 250, y + 24, 66, "45", "мин")

# карточка «Защита от перегрева»
y3 = y2 + 102
y = card(y3, 96, "Защита от перегрева")
check(cx + 16, y, "Включена — принудительное выключение ПК", True)
text(cx + 16, y + 30, "Если любой датчик выше", 13, DIM)
spin(cx + 190, y + 26, 66, "92", "°C")
text(cx + 292, y + 30, "дольше", 13, DIM)
spin(cx + 352, y + 26, 66, "7", "мин")
d.line([cx + 16, y + 58, cx + cw - 16, y + 58], fill=BORDER, width=1)
text(cx + 16, y + 64, "Шкала нагрева:  50° … 115°", 11, DIM)
# мини-шкала градиента
gx = cx + 170
for i in range(120):
    t = i / 119
    col = (int(59 + (239 - 59) * t), int(130 - 92 * t), int(246 - 208 * t), 255)
    d.line([gx + i, y + 66, gx + i, y + 72], fill=col)

# кнопки
by = wy + wh - 46
rr([wx + ww - 218, by, wx + ww - 116, by + 32], 8, fill=ACCENT)
text(wx + ww - 192, by + 7, "OK", 13, (255, 255, 255, 255))
rr([wx + ww - 106, by, wx + ww - 14, by + 32], 8, fill=CARD, outline=BORDER)
text(wx + ww - 88, by + 7, "Отмена", 13, INK)

# ---------- укороченное трей-меню ----------
mx, my, mw = 648, 20, 252
items = [
    ("✓  CPU Intel — 55,0°", INK, False),
    ("✓  GPU 5070 — 45,9°", INK, False),
    ("✓  NVMe — 60°", INK, False),
    ("", None, True),
    ("Вентиляторы  ›", INK, False),
    ("Режим: Оптимальный  ›", INK, False),
    ("", None, True),
    ("Настройки…", (147, 197, 253, 255), False),
    ("О программе…", DIM, False),
    ("Выход", HOT, False),
]
mh = 14 + len(items) * 26
rr([mx, my, mx + mw, my + mh], 10, fill=(17, 24, 39, 255), outline=BORDER, width=1)
yy = my + 8
for label, color, sep in items:
    if sep:
        d.line([mx + 10, yy + 6, mx + mw - 10, yy + 6], fill=BORDER, width=1)
    else:
        text(mx + 14, yy, label, 13, color)
    yy += 26
text(mx, my + mh + 10, "Трей-меню — только быстрое:\nдатчики, режим, выход.\nВсё остальное — в окне\nс вкладками.", 12, DIM)

img.save(r"C:\Projects\C#\TrayTempMonitor\SysTempControl\tools\menu_tabs_mockup.png")
print("OK")
