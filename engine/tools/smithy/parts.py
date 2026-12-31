# The parts of the smithy's swords: checks the rows of SmithParts.cs against the artist's pictures and writes the same names and lengths for Asset Composer.
# parts.py [folder of Asset Composer] [--check: only say what is wrong, write nothing]
import json,re,sys
from pathlib import Path
from PIL import Image
root=Path(__file__).resolve().parents[2]; args=[a for a in sys.argv[1:] if a!='--check']; check='--check' in sys.argv
composer=Path(args[0] if args else 'E:/vectoreditor/artifacts/asset-composer'); pack=root/'assets/smith-v1'
code=(root/'src/TheEnd.Runtime/Library/SmithParts.cs').read_text(encoding='utf8'); drawn={a['id']:a for a in json.loads((pack/'manifest.json').read_text(encoding='utf8'))['assets']}
AXIS={'blade':160,'guard':240,'hilt':120}; bad=[]; known={}
for kind,block in zip(AXIS,re.findall(r'\n    \[\n(.*?)\n    \];',code,re.S)):
    for m in re.finditer(r'new\("(\w+)", "([^"]+)", (\d+), (true|false)(?:, (\d+))?',block):
        name,title,half,unique,cm=m[1],m[2],int(m[3]),m[4]=='true',int(m[5] or 0); i=f'{kind}_{name}'; known[i]=(title,cm,unique); a=drawn.get(i)
        if not a: bad.append(f'{i}: not drawn'); continue
        box=Image.open(pack/a['file']).convert('RGBA').getchannel('A').point(lambda v:255*(v>8)).getbbox(); wide=max(AXIS[kind]-box[0],box[2]-1-AXIS[kind])
        if wide>half+1: bad.append(f'{i}: {wide} points wide, {half} in the row: the picture will be cut')
        if cm and a.get('lengthCm')!=cm: bad.append(f"{i}: {a.get('lengthCm')} cm drawn, {cm} in the row")
        if 'tier' in a and (a['tier']=='unique')!=unique: bad.append(f"{i}: {a['tier']} in the pack")
new=[i for i,a in drawn.items() if a['category'] in AXIS and i not in known]
if new: bad.append('no row in SmithParts.cs: '+', '.join(new))
text='// Written by engine/tools/smithy/parts.py from the game\'s own list (SmithParts.cs). Not by hand.\n/** Name, length in centimetres (0: a guard), unique. */\nexport const SMITH_PARTS: Record<string, readonly [name: string, cm: number, unique: boolean]> = {\n'
text+=''.join(f'  {i}: ["{t[0].upper()+t[1:]}", {cm}, {str(u).lower()}],\n' for i,(t,cm,u) in known.items())+'};\n'
out=composer/'src/lib/smithParts.ts'
if check:
    if not out.exists() or out.read_text(encoding='utf8').replace('\r\n','\n')!=text: bad.append('smithParts.ts is older than SmithParts.cs')
else: out.write_text(text,encoding='utf8',newline='\n')
print('\n'.join(bad) if bad else f'{len(known)} parts, all as drawn'); sys.exit(bool(bad))
