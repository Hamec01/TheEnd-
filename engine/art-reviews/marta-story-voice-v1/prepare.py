"""Review/export saved story recordings locally; never submit a new generation."""
from pathlib import Path
import difflib
import hashlib
import html
import json
import subprocess
import numpy as np
import soundfile as sf
import imageio_ffmpeg
from faster_whisper import WhisperModel

HERE = Path(__file__).resolve().parent
PACK = HERE.parents[1] / 'assets/scene-voice-v1'
QUEUE = json.loads((HERE / 'queue.json').read_text(encoding='utf8'))
REVIEW = HERE / 'review'; REVIEW.mkdir(exist_ok=True)
FF = imageio_ffmpeg.get_ffmpeg_exe()
model = None
clips = {c['id']: c for c in QUEUE['clips']}
exports = []
assembled = []


def tokens(text):
    return re.findall(r'[а-яa-z0-9]+', text.lower().replace('ё', 'е'))


import re


def encode(wav):
    subprocess.run([FF, '-v', 'error', '-y', '-i', str(wav), '-codec:a', 'libmp3lame', '-q:a', '2', str(wav.with_suffix('.mp3'))], check=True)
    subprocess.run([FF, '-v', 'error', '-i', str(wav.with_suffix('.mp3')), '-f', 'null', '-'], check=True)


for batch in QUEUE['batches']:
    source = next((HERE / 'sources' / batch['id']).glob('*.wav'))
    asr = REVIEW / (batch['id'] + '-asr.json')
    if not asr.exists():
        if model is None:
            model = WhisperModel('small', device='cpu', compute_type='int8', local_files_only=True, cpu_threads=6)
        segments, info = model.transcribe(str(source), language='ru', beam_size=5, word_timestamps=True, condition_on_previous_text=False, vad_filter=True)
        rows = [dict(start=s.start, end=s.end, text=s.text, words=[dict(start=w.start, end=w.end, word=w.word, probability=w.probability) for w in s.words or []]) for s in segments]
        asr.write_text(json.dumps(dict(sourceSha256=hashlib.sha256(source.read_bytes()).hexdigest(), segments=rows), ensure_ascii=False, indent=2), encoding='utf8')
    recognized = json.loads(asr.read_text(encoding='utf8'))
    words = [dict(token=t, start=w['start'], end=w['end']) for s in recognized['segments'] for w in s['words'] for t in tokens(w['word'])]
    expected, ranges = [], []
    for line in batch['lines']:
        begin = len(expected); expected.extend(tokens(line['text'])); ranges.append((begin, len(expected)))
    mapping = {i: [] for i in range(len(expected))}
    matcher = difflib.SequenceMatcher(a=expected, b=[w['token'] for w in words], autojunk=False)
    for tag, i, j, k, l in matcher.get_opcodes():
        if tag == 'equal':
            for offset in range(j - i): mapping[i + offset].append(k + offset)
        elif tag == 'replace':
            for offset in range(l - k): mapping[i + min(j - i - 1, offset * (j - i) // (l - k))].append(k + offset)
        elif tag == 'insert': mapping[max(0, i - 1)].extend(range(k, l))
    anchors = [[w for i in range(begin, end) for w in mapping[i]] for begin, end in ranges]
    samples, rate = sf.read(source, always_2d=True); samples = samples[:, 0]
    timing_fallback = any(not a for a in anchors)
    if timing_fallback:
        planned = [0] + [(a['end'] + b['start']) / 2 for a, b in zip(batch['lines'], batch['lines'][1:])] + [len(samples) / rate]
        anchors = [[j for j, w in enumerate(words) if a <= (w['start'] + w['end']) / 2 < b] for a, b in zip(planned, planned[1:])]
    if any(not a for a in anchors): raise ValueError('Missing ASR line; keep originals for manual review')
    boundaries = [0] + [(words[a[-1]]['end'] + words[b[0]]['start']) / 2 for a, b in zip(anchors, anchors[1:])] + [len(samples) / rate]
    if boundaries != sorted(boundaries): raise ValueError('Non-monotonic line boundaries')
    for index, line in enumerate(batch['lines']):
        lower, upper = boundaries[index:index + 2]
        chosen = [w for w in words if lower <= (w['start'] + w['end']) / 2 < upper]
        start = max(lower, chosen[0]['start'] - .16); end = min(upper, chosen[-1]['end'] + .22)
        audio = samples[round(start * rate):round(end * rate)].copy()
        rms = float(np.sqrt(np.mean(audio * audio))); peak = float(np.max(np.abs(audio)))
        if rms < .001: raise ValueError('Silent line: ' + line['clipId'])
        audio *= min(6, .055 / rms, .8 / max(peak, 1e-9))
        fade = min(round(rate * .004), len(audio) // 2)
        audio[:fade] *= np.linspace(0, 1, fade); audio[-fade:] *= np.linspace(1, 0, fade)
        clip = clips[line['clipId']]
        wav = HERE / clip['file']; wav.parent.mkdir(parents=True, exist_ok=True)
        sf.write(wav, audio, rate, subtype='PCM_16'); encode(wav)
        target = PACK / clip['file']; target.parent.mkdir(parents=True, exist_ok=True); target.write_bytes(wav.read_bytes())
        actual = [w['token'] for w in chosen]; compare = difflib.SequenceMatcher(a=tokens(clip['text']), b=actual, autojunk=False)
        report = dict(clip, seconds=round(len(audio) / rate, 5), sampleRate=rate, channels=1,
                      source=str(source.relative_to(HERE)).replace('\\', '/'), sourceStart=start, sourceEnd=end,
                      asrText=' '.join(actual), asrRatio=round(compare.ratio(), 4),
                      asrDifferences=[dict(kind=t, expected=' '.join(tokens(clip['text'])[a:b]), recognized=' '.join(actual[c:d])) for t, a, b, c, d in compare.get_opcodes() if t != 'equal'],
                      timingFallback=timing_fallback, wavSha256=hashlib.sha256(wav.read_bytes()).hexdigest(), listeningVerified=False)
        exports.append(report); assembled.extend([audio, np.zeros(round(rate * .2))])
    print(batch['id'] + ': exported', flush=True)

manifest = dict(id='scene-voice-v1', version=1, role='Marta, female storytelling voice', sceneId=QUEUE['scene']['id'],
                sourceProjectId=QUEUE['sourceProjectId'], sourceRevision=QUEUE['sourceRevision'], listeningVerified=False, clips=exports)
for folder in [HERE, PACK]: (folder / 'manifest.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding='utf8')
full = HERE / 'marta-legend-full.wav'; sf.write(full, np.concatenate(assembled[:-1]), rate, subtype='PCM_16'); encode(full)
rows = ''.join('<article><h2>' + str(c['lineIndex'] + 1) + '. ' + html.escape(c['text']) + '</h2><audio controls preload="none" src="' + c['file'] + '"></audio><p><a href="' + c['file'] + '">WAV</a> · <a href="' + c['mp3'] + '">MP3</a></p></article>' for c in exports)
(HERE / 'index.html').write_text('<!doctype html><html lang="ru"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Марта: легенда</title><style>body{font:16px/1.5 system-ui;max-width:900px;margin:32px auto;padding:16px;background:#1c1b19;color:#eee4d3}a{color:#e4ba79}article{padding:14px;border-bottom:1px solid #625748}h2{font-size:16px}audio{width:100%}</style><h1>Легенда Марты: женская озвучка</h1><p>Все 19 фраз без изменения текста. В игре каждая фраза начинается вместе с текстом; её длительность учитывается перед следующим текстом. Просьба замолчать отменяет рассказ. Прослушивание исполнителю недоступно; произношение на слух не подтверждено.</p><audio controls preload="none" src="marta-legend-full.wav"></audio><p><a href="marta-legend-full.wav">Весь рассказ, WAV</a> · <a href="marta-legend-full.mp3">MP3</a> · <a href="NEXT_STAGE.md">Отчёт</a></p>' + rows + '</html>', encoding='utf8')
print(json.dumps(dict(lines=len(exports), seconds=round(sum(c['seconds'] for c in exports), 2), asrDifferences=sum(bool(c['asrDifferences']) for c in exports))))
