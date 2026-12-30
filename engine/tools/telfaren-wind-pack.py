"""Пак telfaren-wind-v1 для игры: смерч, позёмка, перекати-поле, лист и лоскут из сдачи Кодекса, уменьшенные до нужного на экране размера.
Порыв (sand_gust) не берётся: на его средних кадрах вокруг песка белое пятно. Стена бури ждёт самой бури.
    python -X utf8 engine/tools/telfaren-wind-pack.py
"""
import json, os
from PIL import Image, ImageFilter
E = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
I, O = os.path.join(E, 'art-reviews', 'telfaren-codex', 'stage2-wind-fauna', 'delivery'), os.path.join(E, 'assets', 'telfaren-wind-v1')
os.makedirs(O, exist_ok=True); assets = []
for key, frames, wide, high in [('dust_devil', 12, 256, 512), ('sand_drift', 8, 512, 128), ('blown_leaf', 4, 64, 64), ('blown_rag', 4, 64, 64), ('tumbleweed_1', 1, 144, 144), ('tumbleweed_2', 1, 144, 144)]:
    im = Image.open(os.path.join(I, key + '.png')).convert('RGBA'); w = im.width // frames; sheet = Image.new('RGBA', (wide * frames, high))
    for n in range(frames): sheet.paste(im.crop((n * w, 0, n * w + w, im.height)).convert('RGBa').resize((wide, high), Image.LANCZOS).convert('RGBA'), (n * wide, 0))
    # На песке такая бледная пыль теряется: смерч и позёмка плотнее, чем нарисованы.
    if key == 'dust_devil': sheet.putalpha(sheet.getchannel('A').point(lambda v: 0 if v < 12 else round(255 * (1 - (1 - (v - 12) / 243) ** 2.1))))
    # Позёмка нарисована серо-белой и читается как рябь на воде: белая с мягким краем, цвет земли ей даёт игра.
    if key == 'sand_drift':
        soft = sheet.getchannel('A').filter(ImageFilter.GaussianBlur(5)).point(lambda v: min(170, round(v * 1.05))); sheet = Image.new('RGBA', sheet.size, (255, 255, 255, 0)); sheet.putalpha(soft)
    sheet.save(os.path.join(O, key + '.png'), optimize=True); assets.append({'key': key, 'file': key + '.png', 'frames': frames, 'frameWidth': wide, 'frameHeight': high})
json.dump({'schemaVersion': 1, 'id': 'telfaren-wind-v1', 'name': 'Тел’фарен · ветер пустыни', 'assets': assets}, open(os.path.join(O, 'manifest.json'), 'w', encoding='utf-8', newline='\n'), ensure_ascii=False, indent=1)
