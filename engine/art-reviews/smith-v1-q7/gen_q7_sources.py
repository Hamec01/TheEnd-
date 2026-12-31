"""Generate all 72 Queue 7 parts (Part 19: 23 maces, Part 20: 16 flails/chains, Part 21: 33 spears/polearms),
1 detail per image, >=15% #FF00FF margin, 8 parallel workers."""
from __future__ import annotations

import concurrent.futures
import json
import sys
import threading
from pathlib import Path

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
import gen_image_api as api  # noqa: E402

HTML_PATH = Path(r"C:\theend\engine\docs\materials\index.html")
Q7_ROOT = Path(r"C:\theend\engine\art-reviews\smith-v1-q7")
SRC = Q7_ROOT / "sources"
META_JSON = Q7_ROOT / "q7_items.json"

REF_MACE = Path(r"C:\theend\engine\art-reviews\smith-v1-q5-probe\sources\mace_morningstar.png")
REF_SPEAR = Path(r"C:\theend\engine\art-reviews\smith-v1-q5-probe\sources\spear_leaf.png")
REF_SW0 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\swords_fantasy_0.png")
REF_GAME_MACE = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\arsenal_morningstar_0.png")
REF_GAME_SPEAR = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\weapons_1.png")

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
    "BRIGHT neutral forged grey steel (medium-light steel grey ~150/255, NO blue tint, NO yellow tint, NO pure white glare). "
    "Warm yellow-gold ONLY for trim/accents if explicitly described; natural colors for wood/leather/bone/stone. "
    "NO gems (leave sockets empty), NO magic glow, NO fire, NO blood. Light from top-left. Strictly flat straight-on side view. "
    "Single isolated item centered with AT LEAST 15% empty solid bright magenta #FF00FF margin on all four sides "
    "(nothing touching or cropped by any edge, NO white frame, NO shadow, NO text)."
)

TARGET_SECTIONS = {19, 20, 21}


def parse_q7() -> list[dict]:
    lines = HTML_PATH.read_text("utf-8").splitlines()
    start = next(i for i, l in enumerate(lines) if l.startswith("# 1. Клинки"))
    sec_num = 0
    items = []
    for l in lines[start:]:
        if "</script>" in l:
            break
        if l.startswith("# "):
            head = l[2:].split(".", 1)[0].strip()
            sec_num = int(head) if head.isdigit() else 0
        elif l.startswith("[ ] | ") and sec_num in TARGET_SECTIONS:
            parts = [x.strip() for x in l.split(" | ")]
            items.append(dict(section=sec_num, id=parts[1], canvas=parts[2], tier=parts[3], desc=parts[4] if len(parts) > 4 else ""))
    return items


def build_prompt_and_refs(item: dict) -> tuple[str, str, list[Path]]:
    sec, nm, desc = item["section"], item["id"], item["desc"]
    tier = "UNIQUE named-weapon silhouette (instantly recognizable even as a black shadow!)" if item["tier"] == "уникальная" else "Standard blacksmith working piece"

    if sec == 19:  # Maces / morningstars / flanged maces 800x800 with integrated bottom socket
        return (
            "1:1",
            f"{STYLE} {tier}. Draw ONLY the forged steel MACE / MORNINGSTAR HEAD WITH INTEGRATED VERTICAL SOCKET AT BOTTOM ({nm}) pointing straight UP — NO wooden shaft below the socket! "
            f"Specification (Russian): {desc}.",
            [REF_MACE, REF_GAME_MACE],
        )
    if sec == 20:  # Flails & chain links
        if "chain" in nm or "link" in nm or "цеп" in desc.lower() or "звен" in desc.lower():
            return (
                "1:1",
                f"{STYLE} {tier}. Draw ONLY a single vertical forged steel FLAIL CHAIN LINK / CONNECTOR ({nm}) — NO flail ball, NO wooden shaft! "
                f"Specification (Russian): {desc}.",
                [REF_SW0, REF_MACE],
            )
        return (
            "1:1",
            f"{STYLE} {tier}. Draw ONLY a hanging forged steel FLAIL WEIGHT / BALL HEAD ({nm}) hanging DOWNWARD with a sturdy round forged iron attachment eye-ring at the very TOP — NO chain, NO wooden shaft! "
            f"Specification (Russian): {desc}.",
            [REF_MACE, REF_GAME_MACE],
        )
    if sec == 21:  # Spearheads & polearm heads 800x800 with integrated bottom socket
        return (
            "9:16",
            f"{STYLE} {tier}. Draw ONLY the forged steel SPEARHEAD / POLEARM BLADE HEAD WITH INTEGRATED VERTICAL SOCKET AT BOTTOM ({nm}) pointing straight UP — NO wooden shaft below the socket! "
            f"Specification (Russian): {desc}.",
            [REF_SPEAR, REF_GAME_SPEAR],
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
    items = parse_q7()
    META_JSON.write_text(json.dumps(items, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Queue 7 parsed: {len(items)} open items", flush=True)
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
