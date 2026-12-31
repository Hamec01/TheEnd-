"""Export existing narrator recordings; never submit or replace Sound jobs."""
from pathlib import Path
import difflib
import hashlib
import html
import json
import re
import subprocess

import imageio_ffmpeg
import numpy as np
import soundfile as sf

ROOT = Path(__file__).resolve().parent
QUEUE = json.loads((ROOT / 'queue.json').read_text(encoding='utf8'))
FFMPEG = imageio_ffmpeg.get_ffmpeg_exe()


def tokens(text):
    return re.findall(r'[а-яa-z0-9]+', text.lower().replace('ё', 'е'))


def recognized(path):
    data = json.loads(path.read_text(encoding='utf8'))
    words = []
    for segment in data['segments']:
        for word in segment['words']:
            for token in tokens(word['word']):
                words.append(dict(token=token, start=word['start'], end=word['end'],
                                  text=word['word'].strip()))
    return words


def compare(expected, words):
    a, b = tokens(expected), [w['token'] for w in words]
    matcher = difflib.SequenceMatcher(a=a, b=b, autojunk=False)
    changes = [dict(kind=tag, expected=' '.join(a[i:j]), recognized=' '.join(b[k:l]))
               for tag, i, j, k, l in matcher.get_opcodes() if tag != 'equal']
    return dict(asrText=' '.join(b), asrRatio=round(matcher.ratio(), 4),
                asrDifferences=changes,
                reviewStatus='asr_difference' if changes else 'asr_match_unlistened')


def export(clip, source, start, end, words, boundary_note):
    audio, rate = sf.read(source, always_2d=True)
    sample = audio[round(start * rate):round(end * rate), 0].copy()
    if not len(sample):
        raise ValueError('Empty clip: ' + clip['id'])
    fade = min(round(rate * .004), len(sample) // 2)
    sample[:fade] *= np.linspace(0, 1, fade)
    sample[-fade:] *= np.linspace(1, 0, fade)
    # Match the recording levels without changing pitch, pace or room sound.
    rms = float(np.sqrt(np.mean(sample * sample)))
    peak = float(np.max(np.abs(sample)))
    gain = min(6.0, .055 / max(rms, 1e-9), .8 / max(peak, 1e-9))
    sample *= gain
    wav = ROOT / clip['file']
    wav.parent.mkdir(parents=True, exist_ok=True)
    sf.write(wav, sample, rate, subtype='PCM_16')
    subprocess.run([FFMPEG, '-v', 'error', '-y', '-i', str(wav),
                    '-codec:a', 'libmp3lame', '-q:a', '2', str(ROOT / clip['mp3'])], check=True)
    subprocess.run([FFMPEG, '-v', 'error', '-i', str(ROOT / clip['mp3']),
                    '-f', 'null', '-'], check=True)
    reread, decoded_rate = sf.read(wav)
    if decoded_rate != rate or len(reread) != len(sample):
        raise ValueError('WAV decode mismatch')
    report = compare(clip['text'], words)
    return dict(id=clip['id'], text=clip['text'], textSha256=clip['textSha256'],
                category=clip['category'], bindings=clip['bindings'], file=clip['file'],
                mp3=clip['mp3'], seconds=round(len(sample) / rate, 4), sampleRate=rate,
                channels=1, peak=round(float(np.max(np.abs(reread))), 6),
                rms=round(float(np.sqrt(np.mean(reread * reread))), 6), gain=round(gain, 5),
                source=str(source.relative_to(ROOT)).replace('\\', '/'),
                sourceStart=round(start, 4), sourceEnd=round(end, 4),
                boundaryNote=boundary_note, listeningVerified=False,
                wavSha256=hashlib.sha256(wav.read_bytes()).hexdigest(), **report)


clips = {c['id']: c for c in QUEUE['clips']}
exports = []

def export_batch(batch):
    source = next((ROOT / ('sources/narrator-' + batch['id'])).glob('*.wav'))
    words = recognized(ROOT / ('review/narrator-' + batch['id'] + '-asr.json'))
    expected, ranges = [], []
    for line in batch['lines']:
        begin = len(expected)
        expected.extend(tokens(line['text']))
        ranges.append((begin, len(expected)))
    mapping = {i: [] for i in range(len(expected))}
    alignment = difflib.SequenceMatcher(a=expected, b=[w['token'] for w in words], autojunk=False)
    for tag, i, j, k, l in alignment.get_opcodes():
        if tag == 'equal':
            for offset in range(j - i):
                mapping[i + offset].append(k + offset)
        elif tag == 'replace':
            # Keep split/misrecognized words with the expected word they replace.
            for offset in range(l - k):
                owner = i + min(j - i - 1, offset * (j - i) // (l - k))
                mapping[owner].append(k + offset)
        elif tag == 'insert':
            mapping[max(0, i - 1)].extend(range(k, l))
    anchors = [[actual for j in range(begin, end) for actual in mapping[j]] for begin, end in ranges]
    # Repeated groom greetings differ by one name. Global text alignment can
    # collapse them onto an earlier copy; retain the model's original timed slots.
    timed = {}
    for index, line in enumerate(batch['lines']):
        if not clips[line['clipId']]['bindings'][0]['id'].startswith('stable_return_'):
            continue
        lower = (batch['lines'][index - 1]['end'] + line['start']) / 2 if index else 0
        upper = (line['end'] + batch['lines'][index + 1]['start']) / 2 if index + 1 < len(batch['lines']) else sf.info(source).duration
        timed[index] = [j for j, word in enumerate(words) if lower <= (word['start'] + word['end']) / 2 < upper]
    owned = {j for values in timed.values() for j in values}
    anchors = [timed[index] if index in timed else [j for j in values if j not in owned] for index, values in enumerate(anchors)]
    if any(not values for values in anchors):
        missing = [line['clipId'] for line, values in zip(batch['lines'], anchors) if not values]
        raise ValueError(batch['id'] + ': no transcript anchors for ' + ', '.join(missing))
    duration = sf.info(source).duration
    boundaries = [0.0]
    for left, right in zip(anchors, anchors[1:]):
        if left[-1] >= right[0]:
            raise ValueError('Non-monotonic transcript anchors')
        boundaries.append((words[left[-1]]['end'] + words[right[0]]['start']) / 2)
    boundaries.append(duration)
    if boundaries != sorted(boundaries):
        raise ValueError('Non-monotonic line boundaries')
    for index, line in enumerate(batch['lines']):
        lower, upper = boundaries[index:index + 2]
        chosen = [w for w in words if lower <= (w['start'] + w['end']) / 2 < upper]
        start = max(lower, chosen[0]['start'] - .18)
        end = min(upper, chosen[-1]['end'] + .24)
        exports.append(export(clips[line['clipId']], source, start, end, chosen,
                              'ASR word alignment; 180ms lead/240ms tail where spacing permits; listening pending'))

for batch in QUEUE['batches']:
    if (ROOT / ('sources/narrator-' + batch['id'])).exists():
        export_batch(batch)

pilot = next(c for c in clips.values() if c['bindings'][0]['id'] == 'dlg_marta_father__offer')
pilot_words = recognized(ROOT / 'review/narrator-pilot-asr.json')
exports.append(export(pilot, ROOT / 'audio/dlg_marta_father__offer-narrator.wav', 0, 15,
                      pilot_words, 'First 15s of separate narrator recording; listening pending'))
available = {e['id'] for e in exports}
blocked = {line['clipId'] for line in QUEUE['batches'][1]['lines']}
for clip in QUEUE['clips']:
    clip['status'] = 'recorded_review_pending' if clip['id'] in available else 'generation_blocked' if clip['id'] in blocked else 'not_attempted'
QUEUE['status'] = 'partial_narrator_second_batch_blocked'
(ROOT / 'queue.json').write_text(json.dumps(QUEUE, ensure_ascii=False, indent=2), encoding='utf8')
manifest = dict(schemaVersion=1, status=QUEUE['status'], voice='catalog_narrator_1',
                sourceProjectId=QUEUE['sourceProjectId'], sourceRevision=QUEUE['sourceRevision'],
                sourceSha256=QUEUE['sourceSha256'], requestedClips=len(clips), recordedClips=len(exports),
                remainingClips=len(clips) - len(exports), listeningVerified=False,
                integrationStatus='not_integrated', scope=QUEUE['scope'],
                note='User abandoned VHS brief and delegated narrator selection. Sound blocked batch 02; it was not resubmitted. Other independent batches were recorded. Listening remains unverified.',
                clips=exports)
(ROOT / 'manifest.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding='utf8')
rows = ''.join('<tr><td>' + html.escape(e['id']) + '</td><td>' + html.escape(e['text'])
               + '</td><td>' + html.escape(e['reviewStatus']) + '</td><td><audio controls preload="none" src="'
               + html.escape(e['file'], quote=True) + '"></audio><br><a href="'
               + html.escape(e['file'], quote=True) + '">WAV</a> · <a href="'
               + html.escape(e['mp3'], quote=True) + '">MP3</a></td></tr>' for e in exports)
page = '''<!doctype html><html lang="ru"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Квестовая озвучка — рассказчик</title><style>body{font:16px/1.5 system-ui;background:#1a1815;color:#e8e1d5;max-width:1300px;margin:32px auto;padding:16px}a{color:#e8b779}td,th{padding:12px;border-bottom:1px solid #554b3d;text-align:left}td:first-child{font-size:12px;overflow-wrap:anywhere;max-width:200px}audio{width:260px}table{width:100%;border-collapse:collapse}</style>
<h1>Квесты и торговцы: обычный рассказчик</h1><p>Записаны __RECORDED__ из 137 реплик. Второй пакет из 25 реплик заблокирован Sound и не повторялся. Остальные пакеты записаны. Направление VHS отменено автором. Подключение выполнено по заданию автора; проверка на слух не подтверждена.</p>
<p>Черновики: проверены декодирование и распознанный текст. Прослушивание исполнителю недоступно; произношение, тембр и границы требуют оценки на слух. asr_difference означает расхождение распознавания с текстом; asr_match_unlistened — совпадение слов без проверки на слух.</p>
<p><a href="manifest.json">Файлы и игровые привязки</a> · <a href="NEXT_STAGE.md">Передача</a></p><table><thead><tr><th>Ключ</th><th>Текст</th><th>Проверка</th><th>Запись</th></tr></thead><tbody>''' + rows + '</tbody></table></html>'
(ROOT / 'index.html').write_text(page.replace('__RECORDED__', str(len(exports))), encoding='utf8')
print(json.dumps(dict(recorded=len(exports), remaining=manifest['remainingClips'],
                      asrDifferences=sum(e['reviewStatus'] == 'asr_difference' for e in exports),
                      exportedSeconds=round(sum(e['seconds'] for e in exports), 2)), ensure_ascii=False))
