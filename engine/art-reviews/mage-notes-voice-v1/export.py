"""Export the saved reading into pages; no new generation or text changes."""
from pathlib import Path
import difflib
import hashlib
import html
import json
import re
import subprocess
import numpy as np
import soundfile as sf
import imageio_ffmpeg

HERE = Path(__file__).resolve().parent
PACK = HERE.parents[1] / 'assets/book-voice-v1'
q = json.loads((HERE / 'queue.json').read_text(encoding='utf8'))
asr = json.loads((HERE / 'review/asr.json').read_text(encoding='utf8'))
tokens = lambda t: re.findall(r'[а-яa-z0-9]+', t.lower().replace('ё', 'е'))
words = [dict(token=t, start=w['start'], end=w['end']) for s in asr['segments'] for w in s['words'] for t in tokens(w['word'])]
expected, ranges = [], []
for c in q['clips']:
    begin = len(expected); expected.extend(tokens(c['text'])); ranges.append((begin, len(expected)))
mapping = {i: [] for i in range(len(expected))}
for tag, i, j, k, l in difflib.SequenceMatcher(a=expected, b=[w['token'] for w in words], autojunk=False).get_opcodes():
    if tag == 'equal':
        for offset in range(j - i): mapping[i + offset].append(k + offset)
    elif tag == 'replace':
        for offset in range(l - k): mapping[i + min(j - i - 1, offset * (j - i) // (l - k))].append(k + offset)
    elif tag == 'insert': mapping[max(0, i - 1)].extend(range(k, l))
anchors = [[w for i in range(begin, end) for w in mapping[i]] for begin, end in ranges]
if any(not a for a in anchors): raise ValueError('Missing page alignment; preserve originals for review')
source = next((HERE / 'sources/mage-notes').glob('*.wav'))
samples, rate = sf.read(source, always_2d=True); samples = samples[:, 0]
boundaries = [0] + [(words[a[-1]]['end'] + words[b[0]]['start']) / 2 for a, b in zip(anchors, anchors[1:])] + [len(samples) / rate]
if boundaries != sorted(boundaries): raise ValueError('Non-monotonic page boundaries')
ff = imageio_ffmpeg.get_ffmpeg_exe()


def encode(wav):
    subprocess.run([ff, '-v', 'error', '-y', '-i', str(wav), '-codec:a', 'libmp3lame', '-q:a', '2', str(wav.with_suffix('.mp3'))], check=True)
    subprocess.run([ff, '-v', 'error', '-i', str(wav.with_suffix('.mp3')), '-f', 'null', '-'], check=True)


exports, complete = [], []
for c, lower, upper in zip(q['clips'], boundaries, boundaries[1:]):
    chosen = [w for w in words if lower <= (w['start'] + w['end']) / 2 < upper]
    start = max(lower, chosen[0]['start'] - .16); end = min(upper, chosen[-1]['end'] + .22)
    audio = samples[round(start * rate):round(end * rate)].copy()
    rms, peak = float(np.sqrt(np.mean(audio * audio))), float(np.max(np.abs(audio)))
    if rms < .001: raise ValueError('Silent page')
    audio *= min(6, .055 / rms, .8 / max(peak, 1e-9))
    fade = min(round(rate * .004), len(audio) // 2)
    audio[:fade] *= np.linspace(0, 1, fade); audio[-fade:] *= np.linspace(1, 0, fade)
    wav = HERE / c['file']; wav.parent.mkdir(parents=True, exist_ok=True)
    sf.write(wav, audio, rate, subtype='PCM_16'); encode(wav)
    target = PACK / c['file']; target.parent.mkdir(parents=True, exist_ok=True); target.write_bytes(wav.read_bytes())
    actual = [w['token'] for w in chosen]
    match = difflib.SequenceMatcher(a=tokens(c['text']), b=actual, autojunk=False)
    exports.append(dict(c, seconds=round(len(audio) / rate, 5), sampleRate=rate, channels=1,
                        wavSha256=hashlib.sha256(wav.read_bytes()).hexdigest(), sourceStart=start, sourceEnd=end,
                        asrText=' '.join(actual), asrRatio=round(match.ratio(), 4),
                        asrDifferences=[dict(kind=t, expected=' '.join(tokens(c['text'])[a:b]), recognized=' '.join(actual[d:e])) for t, a, b, d, e in match.get_opcodes() if t != 'equal'],
                        listeningVerified=False))
    complete.extend([audio, np.zeros(round(rate * .25))])
assert tokens(' '.join(s['text'] for s in asr['segments'])) == tokens(' '.join(c['asrText'] for c in exports))
manifest = dict(id='book-voice-v1', version=1, role='mage notebook, distinct older male reader', listeningVerified=False, clips=exports)
for folder in [HERE, PACK]: (folder / 'manifest.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding='utf8')
full = HERE / 'mage-notes-full.wav'; sf.write(full, np.concatenate(complete[:-1]), rate, subtype='PCM_16'); encode(full)
rows = ''.join('<article><h2>Страница ' + str(c['pageIndex'] + 1) + '</h2><p>' + html.escape(c['text']).replace('\n', '<br>') + '</p><audio controls preload="none" src="' + c['file'] + '"></audio><p><a href="' + c['file'] + '">WAV</a> · <a href="' + c['mp3'] + '">MP3</a></p></article>' for c in exports)
(HERE / 'index.html').write_text('<!doctype html><html lang="ru"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Записки погибшего мага</title><style>body{font:16px/1.5 system-ui;max-width:900px;margin:32px auto;padding:16px;background:#1c1b19;color:#eee4d3}a{color:#e4ba79}article{padding:14px;border-bottom:1px solid #625748}h2{font-size:17px}audio{width:100%}</style><h1>Записки мага: четыре страницы</h1><p>Другой библиотечный голос: пожилой мужчина. В игре читается открытая страница; перелистывание или закрытие прерывает прежнюю. Герой не озвучивается. Произношение на слух исполнителю недоступно.</p><audio controls preload="none" src="mage-notes-full.wav"></audio><p><a href="mage-notes-full.wav">Всё письмо, WAV</a> · <a href="mage-notes-full.mp3">MP3</a> · <a href="NEXT_STAGE.md">Отчёт</a></p>' + rows + '</html>', encoding='utf8')
q['status'] = 'recorded_connected'; (HERE / 'queue.json').write_text(json.dumps(q, ensure_ascii=False, indent=2), encoding='utf8')
print(json.dumps(dict(pages=len(exports), seconds=round(sum(c['seconds'] for c in exports), 2), asrDifferences=sum(bool(c['asrDifferences']) for c in exports))))
