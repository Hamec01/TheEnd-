"""Sync chibi-desert-beasts-v1 (strips, manifest, and individual frames/) into Asset Composer."""
import json
import shutil
from pathlib import Path
from PIL import Image

SRC = Path(r"C:\theend\engine\assets\chibi-desert-beasts-v1")
DST = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-desert-beasts-v1")
FRAMES_DIR = DST / "frames"

DST.mkdir(parents=True, exist_ok=True)
FRAMES_DIR.mkdir(parents=True, exist_ok=True)

for f in SRC.iterdir():
    if f.is_file():
        shutil.copyfile(f, DST / f.name)

m = json.loads((SRC / "manifest.json").read_text("utf-8"))
count = 0
for a in m["animations"]:
    strip = Image.open(SRC / a["directions"]["right"])
    fw, fh = a["frameWidth"], a["frameHeight"]
    for i in range(a["frames"]):
        strip.crop((i * fw, 0, (i + 1) * fw, fh)).save(FRAMES_DIR / f"{a['id']}-right-{i}.png")
        count += 1

print(f"Synced {len(m['animations'])} animations ({count} individual frames) to {DST}")
