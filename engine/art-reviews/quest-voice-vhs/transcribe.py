"""Offline word/timing verification of generated dialogue, using the existing local ASR cache."""
from pathlib import Path
import argparse,json
from faster_whisper import WhisperModel
p=argparse.ArgumentParser();p.add_argument('wav');p.add_argument('out');p.add_argument('--model',default='small');p.add_argument('--device',default='cpu');a=p.parse_args()
model=WhisperModel(a.model,device=a.device,compute_type='float16' if a.device=='cuda' else 'int8',local_files_only=True,cpu_threads=6)
segments,info=model.transcribe(a.wav,language='ru',beam_size=5,word_timestamps=True,condition_on_previous_text=False,vad_filter=True)
rows=[]
for s in segments:rows.append({'start':s.start,'end':s.end,'text':s.text,'words':[{'start':w.start,'end':w.end,'word':w.word,'probability':w.probability} for w in s.words or []]})
Path(a.out).parent.mkdir(exist_ok=True,parents=True)
Path(a.out).write_text(json.dumps({'language':info.language,'duration':info.duration,'segments':rows},ensure_ascii=False,indent=2),encoding='utf-8')
print(' '.join(s['text'].strip() for s in rows))
