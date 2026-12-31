"""Export only the saved Sound recordings. No generators or external fetches."""
from pathlib import Path
import hashlib
import json
import subprocess
import numpy as np
import soundfile as sf
import imageio_ffmpeg

HERE = Path(__file__).resolve().parent
ASSETS = HERE.parents[1] / 'assets/sounds-v1'
ASSETS.mkdir(parents=True, exist_ok=True)
DELIVERY = HERE / 'delivery'
DELIVERY.mkdir(exist_ok=True)
FF = imageio_ffmpeg.get_ffmpeg_exe()
reports = []


def source(key):
    file = next((HERE / 'sources' / key).glob('*.wav'))
    samples, rate = sf.read(file, always_2d=True)
    return file, samples.mean(axis=1), rate


def save(name, samples, rate, file, loop=False):
    peak = float(np.max(np.abs(samples)))
    if peak < .0005:
        raise ValueError('Silent recording: ' + name)
    # Moderate, consistent levels; quieter ambient layers are mixed by the game.
    samples = samples * min(6, .75 / peak)
    if not loop:
        n = min(int(.005 * rate), len(samples) // 2)
        samples[:n] *= np.linspace(0, 1, n)
        samples[-n:] *= np.linspace(1, 0, n)
    wav = DELIVERY / (name + '.wav')
    sf.write(wav, samples, rate, subtype='PCM_16')
    (ASSETS / wav.name).write_bytes(wav.read_bytes())
    mp3 = DELIVERY / (name + '.mp3')
    subprocess.run([FF, '-v', 'error', '-y', '-i', str(wav), '-codec:a', 'libmp3lame', '-q:a', '2', str(mp3)], check=True)
    subprocess.run([FF, '-v', 'error', '-i', str(mp3), '-f', 'null', '-'], check=True)
    check, sr = sf.read(wav)
    reports.append(dict(id=name, file=wav.name, seconds=round(len(check) / sr, 4), rate=sr,
                        peak=round(float(np.max(np.abs(check))), 6),
                        rms=round(float(np.sqrt(np.mean(check ** 2))), 6), loops=loop,
                        seamJump=round(float(abs(check[-1] - check[0])), 6) if loop else None,
                        source=str(file.relative_to(HERE)).replace('\\', '/'),
                        sha256=hashlib.sha256(wav.read_bytes()).hexdigest(), listeningVerified=False))


def cut(key, entries, window):
    file, samples, rate = source(key)
    for index, name in enumerate(entries):
        segment = samples[round(index * window * rate):round((index + 1) * window * rate)]
        frames = np.array([np.sqrt(np.mean(segment[i:i + int(.01 * rate)] ** 2))
                           for i in range(0, len(segment), int(.01 * rate))])
        threshold = max(.001, float(np.max(frames)) * .025)
        active = np.flatnonzero(frames > threshold)
        if not len(active):
            raise ValueError('Missing cue: ' + name)
        begin = max(0, int((active[0] * .01 - .035) * rate))
        end = min(len(segment), int(((active[-1] + 1) * .01 + .09) * rate))
        save(name, segment[begin:end].copy(), rate, file)


cut('impacts', [f'impact_body_{i}' for i in range(1, 5)] + [f'impact_metal_{i}' for i in range(1, 5)], 2)
cut('pain', [f'pain_male_{i}' for i in range(1, 5)] + [f'pain_female_{i}' for i in range(1, 5)], 2)
cut('doors', ['door_open', 'door_close'], 4)
cut('hare', ['hare_death_1', 'hare_death_2'], 3)
for key in ['rain', 'wind', 'forest']:
    file, samples, rate = source(key)
    n = round(.75 * rate)
    theta = np.linspace(0, np.pi / 2, n)
    seam = samples[-n:] * np.cos(theta) + samples[:n] * np.sin(theta)
    save(key + '_loop', np.concatenate([samples[n:-n], seam]), rate, file, True)
manifest = dict(id='combat-weather-audio-v1', version=1, generator='Sound',
                listeningVerified=False, sounds=reports)
(DELIVERY / 'manifest.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding='utf8')
original = json.loads((ASSETS / 'manifest.json').read_text(encoding='utf8'))
new_ids = {r['id'] for r in reports}
original['sounds'] = [r for r in original['sounds'] if r['id'] not in new_ids] + reports
(ASSETS / 'manifest.json').write_text(json.dumps(original, ensure_ascii=False, indent=2), encoding='utf8')
print(json.dumps({'exported':len(reports), 'painDurations':[r['seconds'] for r in reports if r['id'].startswith('pain_')],
                  'loops':[{k:r[k] for k in ['id','seconds','seamJump']} for r in reports if r['loops']]}))
