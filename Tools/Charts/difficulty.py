"""Target versus measured difficulty -> docs/difficulty.png and docs/difficulty.tr.png.
Numbers come from docs/BOT-REPORT.md (4000 maps). Needs Pillow.
Run from the repo root: python Tools/Charts/difficulty.py"""
from PIL import Image, ImageDraw, ImageFont

S, W, H = 3, 1000, 600
INK, SEC, GRID, BASE, BLUE, GRAY = '#191919', '#666666', '#e7e7e7', '#c2c2c2', '#257de0', '#8a8a8a'
TARGET = [5, 10, 15, 20]
NOW = [4.9, 9.2, 15.3, 20.9]
BEFORE = [11.5, 13.0, 12.4, 12.5]
L, R, T, B = 80, 800, 140, 520
WORDS = {
    'en': dict(title='Levels now really get harder', sub='Share of maps where the bot was caught, 1000 maps per level',
               now='Now', before='Before', target='Target', level='Level %d', tick='%d%%', value=lambda v: '%s%%' % v,
               note='Only the enemy speed changed: 1.69 / 2.02 / 2.29 / 2.42. It used to be 2.2 on every level. The player moves at 5.'),
    'tr': dict(title='Seviyeler artık gerçekten zorlaşıyor', sub='Botun yakalandığı haritaların oranı, seviye başına 1000 harita',
               now='Şimdi', before='Önce', target='Hedef', level='Seviye %d', tick='%%%d', value=lambda v: '%' + str(v).replace('.', ','),
               note='Değişen tek şey düşman hızı: 1,69 / 2,02 / 2,29 / 2,42. Önce her seviyede 2,2 idi. Oyuncunun hızı 5.'),
}


def px(i):
    return L + 60 + i * (R - L - 120) / 3


def py(v):
    return B - v * (B - T) / 25


def chart(words, file):
    img = Image.new('RGB', (W * S, H * S), '#ffffff')
    d = ImageDraw.Draw(img)

    def text(x, y, s, size=14, color=SEC, anchor='la', bold=False):
        font = ImageFont.truetype('segoeuib.ttf' if bold else 'segoeui.ttf', size * S)
        d.text((x * S, y * S), s, font=font, fill=color, anchor=anchor)

    def line(x0, y0, x1, y1, color, width):
        d.line([(x0 * S, y0 * S), (x1 * S, y1 * S)], fill=color, width=width * S)

    def dot(x, y, r, color):
        d.ellipse([(x - r) * S, (y - r) * S, (x + r) * S, (y + r) * S], fill=color)

    text(40, 26, words['title'], 24, INK, bold=True)
    text(40, 62, words['sub'], 15)
    for v in range(0, 26, 5):
        line(L, py(v), R, py(v), BASE if v == 0 else GRID, 1)
        text(L - 12, py(v), words['tick'] % v, 14, SEC, 'rm')
    for i in range(4):
        text(px(i), B + 14, words['level'] % (i + 1), 14, SEC, 'ma')

    for x, color, label in ((80, BLUE, words['now']), (170, GRAY, words['before'])):
        line(x, 112, x + 24, 112, color, 2)
        dot(x + 12, 112, 5, color)
        text(x + 32, 112, label, 14, INK, 'lm')
    line(270, 112, 300, 112, INK, 3)
    text(308, 112, words['target'], 14, INK, 'lm')

    for values, color in ((BEFORE, GRAY), (NOW, BLUE)):
        d.line([(px(i) * S, py(values[i]) * S) for i in range(4)], fill=color, width=2 * S, joint='curve')
    for i in range(4):
        line(px(i) - 26, py(TARGET[i]), px(i) + 26, py(TARGET[i]), INK, 3)
    for values, color in ((BEFORE, GRAY), (NOW, BLUE)):
        for i in range(4):
            dot(px(i), py(values[i]), 7, '#ffffff')
            dot(px(i), py(values[i]), 5, color)
    for i in (0, 3):
        text(px(i), py(NOW[i]) + (16 if i == 0 else -14), words['value'](NOW[i]), 15, INK, 'ma' if i == 0 else 'mb', True)
        text(px(i), py(BEFORE[i]) - 14, words['value'](BEFORE[i]), 15, SEC, 'mb')
    text(R - 22, py(21.4), words['now'], 15, INK, 'lm', True)
    text(R - 22, py(12.5), words['before'], 15, SEC, 'lm')
    text(40, 562, words['note'], 14)
    img.resize((W * 2, H * 2), Image.LANCZOS).save(file)


chart(WORDS['en'], 'docs/difficulty.png')
chart(WORDS['tr'], 'docs/difficulty.tr.png')
