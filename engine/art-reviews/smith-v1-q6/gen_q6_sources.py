"""Parse Parts 14-18, 22, 23 (Queue 6: 126 open items) directly from index.html and generate all 126 single-item
1K sources (>=15% #FF00FF margin, bold dark ink outline, bright neutral steel ~150) using 8 parallel workers."""
from __future__ import annotations

import concurrent.futures
import json
import sys
import threading
from pathlib import Path

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
import gen_image_api as api  # noqa: E402

HTML_PATH = Path(r"C:\theend\engine\docs\materials\index.html")
Q6_ROOT = Path(r"C:\theend\engine\art-reviews\smith-v1-q6")
SRC = Q6_ROOT / "sources"
META_JSON = Q6_ROOT / "q6_items.json"

REF_AXE = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\axes_fantasy_0.png")
REF_SPEAR = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\weapons_1.png")
REF_SW0 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\swords_fantasy_0.png")
REF_SEKIRA = Path(r"C:\theend\engine\art-reviews\smith-v1-q5-probe\sources\axe_sekira.png")
REF_HAMMER = Path(r"C:\theend\engine\art-reviews\smith-v1-q5-probe\sources\hammer_square.png")
REF_BACK = Path(r"C:\theend\engine\art-reviews\smith-v1-q5-probe\sources\back_spike_down.png")
REF_TOP = Path(r"C:\theend\engine\art-reviews\smith-v1-q5-probe\sources\top_spike_short.png")
REF_COLLAR = Path(r"C:\theend\engine\art-reviews\smith-v1-q5-probe\sources\collar_plain.png")
REF_HAFT = Path(r"C:\theend\engine\art-reviews\smith-v1-q5-probe\sources\haft_long_ash.png")

LOCK = threading.Lock()
_orig_load, _orig_save = api.load_spend, api.save_spend


def _locked_load():
    with LOCK:
        return _orig_load()


def _locked_save(d):
    with LOCK:
        return _orig_save(d)


api.load_spend = _locked_load
api.save_spend = _locked_save

STYLE = (
    "Match the EXACT 2D game art style of the reference weapon images: "
    "clean smooth bold dark charcoal-brown outer ink outline with crisp painterly dark-fantasy shading inside. "
    "BRIGHT neutral forged grey steel (medium-light steel grey ~150/255, NO blue tint, NO yellow tint, NO pure white glare). "
    "Warm yellow-gold ONLY for trim/accents if explicitly described; natural colors for wood/leather/bone/rope. "
    "NO gems (leave sockets empty), NO magic glow, NO fire, NO blood. "
    "Freshly forged clean metal (no unwanted chips/rust unless specified). Light from top-left. Strictly flat straight-on side view. "
    "Single isolated item centered with AT LEAST 15% empty solid bright magenta #FF00FF margin on all four sides "
    "(nothing touching or cropped by any edge, NO white frame, NO shadow, NO text)."
)

TARGET_SECTIONS = {14, 15, 16, 17, 18, 22, 23}


def parse_q6_items() -> list[dict]:
    lines = HTML_PATH.read_text("utf-8").splitlines()
    start = next(i for i, l in enumerate(lines) if l.startswith("# 1. Клинки"))
    sec_num = 0
    items = []
    for l in lines[start:]:
        if "</script>" in l:
            break
        if l.startswith("# "):
            # e.g. "# 14. Лезвия топоров..."
            head = l[2:].split(".", 1)[0].strip()
            sec_num = int(head) if head.isdigit() else 0
        elif l.startswith("[ ] | ") and sec_num in TARGET_SECTIONS:
            parts = [x.strip() for x in l.split(" | ")]
            items.append(dict(
                section=sec_num,
                id=parts[1],
                canvas=parts[2],
                tier=parts[3],
                desc=parts[4] if len(parts) > 4 else "",
            ))
    return items


def build_prompt_and_refs(item: dict) -> tuple[str, str, list[Path]]:
    sec = item["section"]
    nm = item["id"]
    tier = "UNIQUE named-weapon silhouette (instantly recognizable even as a black shadow!)" if item["tier"] == "уникальная" else "Standard blacksmith working piece"
    desc = item["desc"]

    if sec == 14:  # Axe blades RIGHT from x=400
        return (
            "1:1",
            f"{STYLE} {tier}. Draw ONLY a forged steel AXE / BATTLE-AXE BLADE HEAD ({nm}) facing RIGHT — NO wooden shaft, NO collar, NO back spike! "
            f"Left mounting side ends cleanly in a flat straight vertical steel tang/neck. Specification (Russian): {desc}.",
            [REF_SEKIRA, REF_AXE],
        )
    if sec == 15:  # Hammer heads RIGHT from x=400
        return (
            "1:1",
            f"{STYLE} {tier}. Draw ONLY a forged steel WARHAMMER HEAD ({nm}) facing RIGHT — NO wooden shaft, NO collar, NO back spike! "
            f"Left mounting side ends cleanly in a flat straight vertical steel neck. Specification (Russian): {desc}.",
            [REF_HAMMER, REF_AXE],
        )
    if sec == 16:  # Back spikes / peens LEFT from x=400
        return (
            "1:1",
            f"{STYLE} {tier}. Draw ONLY a forged steel POLEARM BACK-SPIKE / HAMMER BACK-PEEN ({nm}) pointing LEFT — NO wooden shaft, NO collar, NO front blade! "
            f"Right mounting side ends cleanly in a flat straight vertical steel neck. Specification (Russian): {desc}.",
            [REF_BACK, REF_AXE],
        )
    if sec == 17:  # Top spikes UP from (400, 450)
        return (
            "1:1",
            f"{STYLE} {tier}. Draw ONLY a forged steel POLEARM TOP FINIAL / TOP SPIKE ({nm}) pointing straight UP — NO wooden shaft, NO axe blade, NO collar! "
            f"Bottom ends cleanly in a flat horizontal mounting base. Specification (Russian): {desc}.",
            [REF_TOP, REF_SPEAR],
        )
    if sec == 18:  # Collars centered at (400, 490)
        return (
            "1:1",
            f"{STYLE} {tier}. Draw ONLY a sturdy vertical forged steel POLEARM SOCKET COLLAR / SLEEVE ({nm}) — NO wooden shaft, NO axe blade, NO spikes! "
            f"Solid vertical sleeve/band tall and wide enough to wrap around the top of a wooden shaft and hide joints. Specification (Russian): {desc}.",
            [REF_COLLAR, REF_AXE],
        )
    if sec == 22:  # Hafts 320x1600 vertical
        return (
            "9:16",
            f"{STYLE} {tier}. Draw ONLY a straight vertical POLEARM / AXE / HAMMER WOODEN/METAL HAFT SHAFT ({nm}) — NO axe head, NO spearhead, NO bottom cap! "
            f"Straight vertical shaft of even grip thickness with plain straight unadorned upper fifth (covered by head) and flat horizontal top and bottom ends. Specification (Russian): {desc}.",
            [REF_HAFT, REF_SPEAR],
        )
    if sec == 23:  # Butt caps 240x320 vertical
        return (
            "9:16",
            f"{STYLE} {tier}. Draw ONLY a forged steel POLEARM BOTTOM BUTT CAP / FERRULE ({nm}) hanging downward — NO long wooden shaft above! "
            f"Top third is a clean straight vertical cylindrical steel sleeve socket (flat horizontal top edge where the wooden shaft inserts), ending below in the butt cap/spike. Specification (Russian): {desc}.",
            [REF_SW0, REF_AXE],
        )
    raise ValueError(sec)


def run_one(item: dict) -> tuple[str, bool, str]:
    out = SRC / f"{item['id']}.png"
    if out.exists():
        return item["id"], True, "SKIP"
    aspect, prompt, refs = build_prompt_and_refs(item)
    try:
        api.generate_image(prompt=prompt, out_path=out, ref_paths=refs, aspect_ratio=aspect, image_size="1K")
        return item["id"], True, "OK"
    except Exception as e:
        return item["id"], False, str(e)


def main() -> None:
    SRC.mkdir(parents=True, exist_ok=True)
    items = parse_q6_items()
    META_JSON.write_text(json.dumps(items, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Queue 6 parsed: {len(items)} open items across sections {sorted(TARGET_SECTIONS)}", flush=True)

    ok_cnt = 0
    fails = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=8) as ex:
        for fut in concurrent.futures.as_completed([ex.submit(run_one, it) for it in items]):
            nm, ok, msg = fut.result()
            if ok:
                ok_cnt += 1
                if ok_cnt % 10 == 0 or ok_cnt == len(items):
                    print(f"[{ok_cnt:3d}/{len(items)}] latest={nm} ({msg})", flush=True)
            else:
                fails.append((nm, msg))
                print(f"[FAIL] {nm}: {msg}", flush=True)
    print(f"\nDONE: {ok_cnt}/{len(items)} ok | fails={len(fails)}")
    if fails:
        sys.exit(1)


if __name__ == "__main__":
    main()
