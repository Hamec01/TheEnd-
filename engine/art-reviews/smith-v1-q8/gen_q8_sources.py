"""Generate all 97 Queue 8 parts (Parts 24, 24a, 25, 26, 27, 28: arrows/bolts, arrow shafts & fletching,
bows without string, crossbows facing right, empty quivers, fist/thrown weapons), 1 per image, 8 parallel workers."""
from __future__ import annotations

import concurrent.futures
import json
import sys
import threading
from pathlib import Path

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
import gen_image_api as api  # noqa: E402

HTML_PATH = Path(r"C:\theend\engine\docs\materials\index.html")
Q8_ROOT = Path(r"C:\theend\engine\art-reviews\smith-v1-q8")
SRC = Q8_ROOT / "sources"
META_JSON = Q8_ROOT / "q8_items.json"

REF_ARROW = Path(r"C:\theend\engine\art-reviews\smith-v1-q5-probe\sources\arrow_bodkin.png")
REF_SW0 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\swords_fantasy_0.png")
REF_BOW = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\weapons_0.png")

LOCK = threading.Lock()
_orig_load, _orig_save = api.load_spend, api.save_spend
api.load_spend = lambda: (LOCK.acquire(), res := _orig_load(), LOCK.release())[1]  # type: ignore


def _locked_save(d):
    with LOCK:
        return _orig_save(d)


api.save_spend = _locked_save

STYLE = (
    "Match the EXACT 2D game art style of the reference weapon images: "
    "clean smooth bold dark charcoal-brown outer ink outline with crisp painterly dark-fantasy shading inside. "
    "BRIGHT neutral forged grey steel (~150/255, NO blue/yellow tint, NO pure white glare); "
    "natural warm wood/leather/feather/bone colors for non-metal parts; warm yellow-gold ONLY for trim if described. "
    "NO gems (empty sockets), NO magic glow, NO fire, NO blood. Light from top-left. Strictly flat straight-on side view. "
    "Single isolated item centered with AT LEAST 15% empty solid bright magenta #FF00FF margin on all four sides "
    "(nothing touching or cropped by any edge, NO white frame, NO shadow, NO text)."
)

TARGET_PREFIXES = ("24.", "24а.", "25.", "26.", "27.", "28.")


def parse_q8() -> list[dict]:
    lines = HTML_PATH.read_text("utf-8").splitlines()
    start = next(i for i, l in enumerate(lines) if l.startswith("# 1. Клинки"))
    sec_tag = ""
    items = []
    for l in lines[start:]:
        if "</script>" in l:
            break
        if l.startswith("# "):
            head = l[2:].split(" ", 1)[0].strip()
            sec_tag = head if head in TARGET_PREFIXES else ""
        elif l.startswith("[ ] | ") and sec_tag:
            parts = [x.strip() for x in l.split(" | ")]
            items.append(dict(section=sec_tag, id=parts[1], canvas=parts[2], tier=parts[3], desc=parts[4] if len(parts) > 4 else ""))
    return items


def build_prompt_and_refs(item: dict) -> tuple[str, str, list[Path]]:
    sec, nm, desc = item["section"], item["id"], item["desc"]
    tier = "UNIQUE silhouette" if item["tier"] == "уникальная" else "Standard blacksmith/fletcher piece"
    refs = [REF_ARROW, REF_SW0] if sec in ("24.", "24а.") else ([REF_BOW, REF_SW0] if REF_BOW.exists() else [REF_SW0])

    if sec == "24.":  # Arrowheads & bolt heads pointing UP
        return "9:16", f"{STYLE} {tier}. Draw ONLY a single forged steel ARROWHEAD / CROSSBOW BOLT HEAD ({nm}) pointing straight UP with a cylindrical socket at the bottom — NO wooden arrow shaft, NO feathers! Specification (Russian): {desc}.", refs
    if sec == "24а.":  # Arrow shafts & fletching
        if "shaft" in nm or "древк" in desc.lower():
            return "9:16", f"{STYLE} {tier}. Draw ONLY a straight vertical wooden/metal ARROW OR BOLT SHAFT ({nm}) — NO arrowhead, NO feathers! Clean straight vertical rod. Specification (Russian): {desc}.", refs
        return "9:16", f"{STYLE} {tier}. Draw ONLY ARROW FLETCHING FEATHERS ({nm}) — left and right feather vanes arranged vertically with a narrow EMPTY vertical magenta #FF00FF strip down the center where the arrow shaft goes (NO wooden shaft, NO arrowhead!). Specification (Russian): {desc}.", refs
    if sec == "25.":  # Bows standing straight, curved right, NO string!
        return "9:16", f"{STYLE} {tier}. Draw ONLY a medieval BOW ({nm}) standing strictly vertical, bow belly/stave curving to the RIGHT (bowstring side on the left) with string notches at top and bottom tips — CRITICAL: DO NOT draw any bowstring! NO arrow! Specification (Russian): {desc}.", refs
    if sec == "26.":  # Crossbows facing RIGHT, NO string, NO bolt!
        return "16:9", f"{STYLE} {tier}. Draw ONLY a medieval CROSSBOW ({nm}) seen in clean side/slightly top-down profile pointing RIGHT, with notched prod tips — CRITICAL: DO NOT draw any bowstring and DO NOT draw any bolt! Specification (Russian): {desc}.", refs
    if sec == "27.":  # Empty quivers
        return "9:16", f"{STYLE} {tier}. Draw ONLY an EMPTY medieval arrow QUIVER ({nm}) standing slightly angled/vertical — CRITICAL: completely EMPTY open top, NO arrows sticking out! Specification (Russian): {desc}.", refs
    if sec == "28.":  # Fist & throwing weapons (complete)
        return "1:1", f"{STYLE} {tier}. Draw a complete medieval FIST OR THROWING WEAPON ({nm}) in clean flat side view. Specification (Russian): {desc}.", [REF_SW0]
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
    items = parse_q8()
    META_JSON.write_text(json.dumps(items, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Queue 8 parsed: {len(items)} open items", flush=True)
    ok_cnt, fails = 0, []
    with concurrent.futures.ThreadPoolExecutor(max_workers=8) as ex:
        for fut in concurrent.futures.as_completed([ex.submit(run_one, it) for it in items]):
            nm, ok, msg = fut.result()
            if ok:
                ok_cnt += 1
                if ok_cnt % 10 == 0 or ok_cnt == len(items):
                    print(f"[{ok_cnt:2d}/{len(items)}] latest={nm} ({msg})", flush=True)
            else:
                fails.append((nm, msg))
                print(f"[FAIL] {nm}: {msg}", flush=True)
    print(f"\nDONE: {ok_cnt}/{len(items)} ok | fails={len(fails)}")
    if fails:
        sys.exit(1)


if __name__ == "__main__":
    main()
