from pathlib import Path
import re,json,collections,sys
sys.stdout.reconfigure(encoding='utf-8')
root=Path(__file__).resolve().parents[2]
s=(root/'engine/docs/materials/index.html').read_text('utf-8')
art=re.search(r'^<template id="task-art">(.*?)</template>',s,re.S|re.M).group(1)
if '--instructions' in sys.argv:print(art)
result={}
for block in ['pictures','pictures-walls','pictures-gemini','pictures-smith','equipment']:
    t=re.search(r'^<script[^>]+id="'+block+r'"[^>]*>(.*?)</script>',s,re.S|re.M).group(1)
    section='';rows=[];counts=collections.Counter();missing=[]
    for line in t.splitlines():
        if line.startswith('#'):section=line
        if not re.match(r'^\[[ xх]\]',line,re.I):continue
        columns=[v.strip() for v in line.split('|')]
        row=dict(section=section,done=columns[0]!='[ ]',id=columns[1],columns=columns)
        rows.append(row)
        if not row['done']:
            counts[section]+=1
            if '--open' in sys.argv:print(line)
        elif block=='pictures' and len(columns)>6 and not (root/columns[6]).exists():missing.append(row)
        elif block in ['pictures-walls','pictures-gemini']:
            folder='codex-walls' if block=='pictures-walls' else 'gemini-walls'
            if not (root/'engine/art-reviews'/folder/(row['id']+'.png')).exists():missing.append(row)
    if block=='pictures-smith':missing=[r for r in rows if r['done'] and len(r['columns'])>5 and r['columns'][5].endswith('.png') and not (root/r['columns'][5]).exists()]
    result[block]=dict(rows=rows,openBySection=dict(counts),checkedMissingFiles=missing)
    print(block,'OPEN',dict(counts),'CHECKED_MISSING',len(missing))
out=root/'engine/art-reviews/materials-queue.json';out.parent.mkdir(parents=True,exist_ok=True)
out.write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n','utf-8')
