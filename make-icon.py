"""Генерирует app.ico для Trickster: янтарный сквиркл-маскот с глазами и улыбкой.

Тот же маскот, что рисует FlowView.DrawMascot в шапке приложения.
Размеры в ICO: 16, 20, 24, 32, 40, 48, 64, 128, 256 (PNG внутри ICO).
Запуск: python make-icon.py
"""
import math
import os
import struct
from PIL import Image, ImageDraw

ROOT = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(ROOT, "app.ico")
PREVIEW = os.path.join(ROOT, "icon-preview.png")
LOGO = os.path.join(ROOT, "docs", "logo.png")

SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]
RADIUS = 0.30          # радиус сквиркла от стороны
EYE = (26, 18, 6)      # цвет глаз и улыбки
C0 = (255, 216, 146)   # градиент маскота (как в FlowView.DrawMascot)
C1 = (255, 176, 84)
C2 = (255, 148, 40)
ANGLE = 60.0           # направление градиента, градусы (как у GDI+)


def _lerp(a, b, t):
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(3))


def _gradient(size):
    """Диагональный градиент C0 -> C1 -> C2 под углом ANGLE (y вниз, как в GDI+)."""
    ang = math.radians(ANGLE)
    cos_a, sin_a = math.cos(ang), math.sin(ang)
    span = (abs(cos_a) + abs(sin_a)) * size
    half = (size - 1) / 2.0
    img = Image.new("RGB", (size, size))
    px = img.load()
    # считаем только по одной оси проекции — цвет зависит от (x*cos + y*sin)
    for y in range(size):
        dy = (y - half) * sin_a
        for x in range(size):
            proj = ((x - half) * cos_a + dy) / span + 0.5
            t = 0.0 if proj < 0 else (1.0 if proj > 1 else proj)
            if t <= 0.5:
                c = _lerp(C0, C1, t * 2.0)
            else:
                c = _lerp(C1, C2, (t - 0.5) * 2.0)
            px[x, y] = c
    return img


def render(size):
    """Рисует маскот в размере size x size с суперсэмплингом и возвращает RGBA."""
    ss = 8 if size <= 32 else 4
    s = size * ss
    base = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    mask = Image.new("L", (s, s), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, s - 1, s - 1], radius=int(round(RADIUS * s)), fill=255)
    grad = _gradient(s).convert("RGBA")
    base.paste(grad, (0, 0), mask)

    draw = ImageDraw.Draw(base)
    ew, eh = s * 0.15, s * 0.24
    for cx in (s * 0.28, s * 0.72):
        cy = s * 0.40
        draw.ellipse([cx - ew / 2, cy - eh / 2, cx + ew / 2, cy + eh / 2], fill=EYE + (255,))

    # улыбка: дуга 25°..155° по нижней половине, толщина 0.055s, круглые концы
    w = s * 0.055
    bx, by, bw, bh = s * 0.31, s * 0.44, s * 0.38, s * 0.34
    cx, cy = bx + bw / 2, by + bh / 2
    rx, ry = bw / 2 + w / 2, bh / 2 + w / 2
    draw.arc([cx - rx, cy - ry, cx + rx, cy + ry], start=25, end=155, fill=EYE + (255,), width=max(1, int(round(w))))
    for deg in (25, 155):
        a = math.radians(deg)
        # концы дуги — на средней линии штриха (внутри внешнего эллипса на w/2)
        px, py = cx + (bw / 2) * math.cos(a), cy + (bh / 2) * math.sin(a)
        r = w / 2
        draw.ellipse([px - r, py - r, px + r, py + r], fill=EYE + (255,))

    return base.resize((size, size), Image.LANCZOS)


def _png(img):
    import io
    buf = io.BytesIO()
    img.save(buf, format="PNG")
    return buf.getvalue()


def make():
    frames = [(size, _png(render(size))) for size in SIZES]
    # ICO: заголовок + записи каталога + PNG-кадры (Vista+ понимает PNG внутри ICO)
    out = bytearray()
    out += struct.pack("<HHH", 0, 1, len(frames))
    offset = 6 + 16 * len(frames)
    for size, data in frames:
        dim = 0 if size >= 256 else size
        out += struct.pack("<BBBBHHII", dim, dim, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    for _, data in frames:
        out += data
    with open(OUT, "wb") as f:
        f.write(out)
    render(256).save(PREVIEW)
    docs = os.path.dirname(LOGO)
    if os.path.isdir(docs):
        render(128).save(LOGO)
    print("written", OUT, len(out), "bytes;", len(frames), "sizes")


if __name__ == "__main__":
    make()
