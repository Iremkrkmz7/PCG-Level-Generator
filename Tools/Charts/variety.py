"""docs/data/variety-*.csv -> docs/variety.png (English) and docs/variety.tr.png (Turkish).
Needs Pillow. Run from the repo root: python Tools/Charts/variety.py"""
import csv
from PIL import Image, ImageDraw, ImageFont

S, W, H, C = 2, 1160, 752, 42
INK, SEC, EMPTY = '#191919', '#666666', '#f3f3f3'
RAMP = ['#cde2fb', '#86b6ef', '#3987e5', '#1c5cab', '#0d366b']      # few -> many
LIMITS = [5, 15, 40, 80]


WORDS = {
    'en': dict(title='The sliders widen the range of maps the generator can make',
               sub='Number in a box: maps with that linearity and difficulty. Vertical axis is difficulty: how many of 10 bots were caught.',
               same='Same settings', same_note='Only the seed changes', moving='Moving sliders', moving_note='Seed and settings change',
               count='%s. %d maps, filled boxes: %d', axis='Linearity: share of rooms on the main path', maps='maps', pct='%d%%'),
    'tr': dict(title='Kaydırıcılar üreticinin verebildiği harita çeşidini genişletiyor',
               sub='Kutudaki sayı, o düzlük ve zorluktaki harita sayısı. Dikey eksen zorluk: 10 bottan kaçı yakalandı.',
               same='Hep aynı ayar', same_note='Yalnızca seed değişiyor', moving='Kaydırıcılar geziyor', moving_note='Seed ve ayarlar değişiyor',
               count='%s. %d harita, dolu kutu: %d', axis='Düzlük: ana yoldaki oda oranı', maps='harita', pct='%%%d'),
}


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
    text(left, 138, words['count'] % (note, sum(cells.values()), len(cells)))
    for x in range(10):
        for y in range(11):
            n = cells.get((x, y), 0)
            px, py = left + x * C, top + (10 - y) * C
            box(px, py, C, C, RAMP[step(n)] if n else EMPTY)
            if n:
                text(px + C / 2, py + C / 2, str(n), 13, '#ffffff' if step(n) >= 2 else INK, 'mm')
    for y in range(0, 11, 2):
        text(left - 8, top + (10 - y) * C + C / 2, words['pct'] % (y * 10), 13, SEC, 'rm')
    for x in range(0, 11, 2):
        text(left + x * C, top + 11 * C + 8, words['pct'] % (x * 10), 13, SEC, 'ma')
    text(left + 5 * C, top + 11 * C + 30, words['axis'], 14, INK, 'ma')


for lang, file in (('en', 'docs/variety.png'), ('tr', 'docs/variety.tr.png')):
    words = WORDS[lang]
    img = Image.new('RGB', (W * S, H * S), '#ffffff')
    draw = ImageDraw.Draw(img)
    text(40, 24, words['title'], 24, INK, bold=True)
    text(40, 62, words['sub'], 15)
    panel(90, words['same'], words['same_note'], 'docs/data/variety-same-settings.csv')
    panel(660, words['moving'], words['moving_note'], 'docs/data/variety-moving-sliders.csv')
    x = 90
    for color, label in zip(RAMP, ['1-5', '6-15', '16-40', '41-80', '81+']):
        box(x, 712, 18, 18, color)
        text(x + 24, 721, label, 13, SEC, 'lm')
        x += 84 if label != '81+' else 62
    text(x, 721, words['maps'], 13, SEC, 'lm')
    img.save(file)
