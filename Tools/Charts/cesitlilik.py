"""docs/data/cesitlilik-*.csv -> docs/cesitlilik-haritasi.png  (gereken: Pillow)
Çalıştırma: repo kökünde  python Tools/Charts/cesitlilik.py"""
import csv
from PIL import Image, ImageDraw, ImageFont

S, W, H, C = 2, 1160, 752, 42
img = Image.new('RGB', (W * S, H * S), '#ffffff')
draw = ImageDraw.Draw(img)
INK, SEC, EMPTY = '#191919', '#666666', '#f3f3f3'
RAMP = ['#cde2fb', '#86b6ef', '#3987e5', '#1c5cab', '#0d366b']      # az -> çok
LIMITS = [5, 15, 40, 80]


def text(x, y, s, size=14, color=SEC, anchor='la', bold=False):
    font = ImageFont.truetype('segoeuib.ttf' if bold else 'segoeui.ttf', size * S)
    draw.text((x * S, y * S), s, font=font, fill=color, anchor=anchor)


def box(x, y, w, h, color):
    draw.rounded_rectangle([(x + 1) * S, (y + 1) * S, (x + w - 1) * S, (y + h - 1) * S], 3 * S, fill=color)


def step(n):
    return sum(n > limit for limit in LIMITS)


def panel(left, title, note, path):
    top = 176
    cells = {}
    for row in csv.DictReader(open(path, encoding='utf-8')):
        key = min(9, int(float(row['linearity']) * 10 + 0.001)), round(float(row['difficulty']) * 10)
        cells[key] = cells.get(key, 0) + 1
    text(left, 112, title, 17, INK, bold=True)
    text(left, 138, '%s. %d harita, dolu kutu: %d' % (note, sum(cells.values()), len(cells)))
    for x in range(10):
        for y in range(11):
            n = cells.get((x, y), 0)
            px, py = left + x * C, top + (10 - y) * C
            box(px, py, C, C, RAMP[step(n)] if n else EMPTY)
            if n:
                text(px + C / 2, py + C / 2, str(n), 13, '#ffffff' if step(n) >= 2 else INK, 'mm')
    for y in range(0, 11, 2):
        text(left - 8, top + (10 - y) * C + C / 2, '%%%d' % (y * 10), 13, SEC, 'rm')
    for x in range(0, 11, 2):
        text(left + x * C, top + 11 * C + 8, '%%%d' % (x * 10), 13, SEC, 'ma')
    text(left + 5 * C, top + 11 * C + 30, 'Düzlük: ana yoldaki oda oranı', 14, INK, 'ma')


text(40, 24, 'Kaydırıcılar üreticinin verebildiği harita çeşidini genişletiyor', 24, INK, bold=True)
text(40, 62, 'Kutudaki sayı, o düzlük ve zorluktaki harita sayısı. Dikey eksen zorluk: 10 bottan kaçı yakalandı.', 15)
panel(90, 'Hep aynı ayar', 'Yalnızca seed değişiyor', 'docs/data/cesitlilik-tek-ayar.csv')
panel(660, 'Kaydırıcılar geziyor', 'Seed ve ayarlar değişiyor', 'docs/data/cesitlilik-kaydiricilar.csv')

x = 90
for color, label in zip(RAMP, ['1-5', '6-15', '16-40', '41-80', '81+']):
    box(x, 712, 18, 18, color)
    text(x + 24, 721, label, 13, SEC, 'lm')
    x += 84 if label != "81+" else 62
text(x, 721, 'harita', 13, SEC, 'lm')
img.save('docs/cesitlilik-haritasi.png')
