"""Transcribe existing, previously unreviewed sources locally. No new audio generation."""
from pathlib import Path
import hashlib
import json
from faster_whisper import WhisperModel

root = Path(__file__).resolve().parent
model = WhisperModel('small', device='cpu', compute_type='int8', local_files_only=True, cpu_threads=6)
for folder in sorted((root / 'sources').glob('narrator-batch-*')):
    wav = next(folder.glob('*.wav'))
    out = root / 'review' / (folder.name + '-asr.json')
    if out.exists():
        continue
    segments, info = model.transcribe(str(wav), language='ru', beam_size=5, word_timestamps=True,
                                      condition_on_previous_text=False, vad_filter=True)
    rows = []
    for segment in segments:
        rows.append(dict(start=segment.start, end=segment.end, text=segment.text,
                         words=[dict(start=w.start, end=w.end, word=w.word, probability=w.probability) for w in segment.words or []]))
    out.write_text(json.dumps(dict(language=info.language, duration=info.duration,
                                  sourceSha256=hashlib.sha256(wav.read_bytes()).hexdigest(),
                                  segments=rows), ensure_ascii=False, indent=2), encoding='utf8')
    print(folder.name + ': ASR saved', flush=True)
