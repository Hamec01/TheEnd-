"""Generate all 56 Queue 12 parts (Part 29: 16 labor tools on 800x800, Part 30: 28 chibi helmets on 1240x1440,
Part 31: 12 helmet crests on 1240x1440) + 2 Part 10 chibi modules (work_tongs_open, smith_apron) = 58 items, 8 parallel workers."""
from __future__ import annotations

import concurrent.futures
import json
import sys
import threading
from pathlib import Path

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
import gen_image_api as api  # noqa: E402

HTML_PATH = Path(r"C:\theend\engine\docs\materials\index.html")
Q12_ROOT = Path(r"C:\theend\engine\art-reviews\smith-v1-q12")
SRC = Q12_ROOT / "sources"
META_JSON = Q12_ROOT / "q12_items.json"

REF_H0 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\helmets_fantasy_0.png")
REF_H1 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\helmets_fantasy_1.png")
REF_AXE = Path(r"C:\theend\engine\art-reviews\smith-v1-q5-probe\sources\axe_sekira.png")
REF_SW0 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\swords_fantasy_0.png")
REF_CUIR = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\cuirass_plain_v3.png")

LOCK = threading.Lock()
_orig_load, _orig_save = api.load_spend, api.save_spend
api.load_spend = lambda: (LOCK.acquire(), res := _orig_load(), LOCK.release())[1]  # type: ignore


def _locked_save(d):
    with LOCK:
        return _orig_save(d)


api.save_spend = _locked_save

STYLE = (
    "Match the EXACT 2D chibi RPG art style of the reference images: "
    "clean smooth bold dark charcoal-brown outer ink outline with crisp painterly dark-fantasy shading inside. "
    "BRIGHT neutral forged grey steel (~150/255, NO blue/yellow tint, NO pure white glare); "
    "warm yellow-gold ONLY for trim if described; natural colors for leather/wood/bone/feathers/cloth. "
    "NO gems (empty sockets), NO magic glow, NO blood. Light from top-left. "
    "Single isolated item centered with AT LEAST 15% empty solid bright magenta #FF00FF margin on all four sides "
    "(nothing touching or cropped by any edge, NO white frame, NO shadow, NO text)."
)

TARGET_SECTIONS = {29, 30, 31}


def parse_q12() -> list[dict]:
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
        elif l.startswith("[ ] | "):
            parts = [x.strip() for x in l.split(" | ")]
            nm = parts[1]
            if sec_num in TARGET_SECTIONS or nm in ("work_tongs_open", "smith_apron"):
                items.append(dict(section=sec_num, id=nm, canvas=parts[2], tier=parts[3], desc=parts[4] if len(parts) > 4 else ""))
    return items


def build_prompt_and_refs(item: dict) -> tuple[str, str, list[Path]]:
    sec, nm, desc = item["section"], item["id"], item["desc"]
    tier = "UNIQUE silhouette" if item["tier"] == "уникальная" else "Standard blacksmith piece"
    h_refs = [p for p in (REF_H0, REF_H1) if p.exists()] or [REF_SW0]

    if sec == 29:  # Peaceful labor iron heads on 800x800 with integrated vertical bottom socket
        return "1:1", f"{STYLE} Draw ONLY the forged neutral-grey steel LABOR TOOL HEAD WITH INTEGRATED SOCKET AT BOTTOM ({nm}) — NO wooden handle below the socket! Specification (Russian): {desc}.", [REF_AXE, REF_SW0]
    if sec == 30:  # Chibi helmets facing 3/4-right matching helmets_fantasy_0/1, NO hair underneath!
        return "1:1", f"{STYLE} {tier}. Draw ONLY a 3/4-right CHIBI HELMET ({nm}) matching the exact chunky oversized chibi head proportions, camera angle, and bold dark-ink outline of the reference helmets (helmets_fantasy_0/1) — CRITICAL: NO hair, NO face, NO head inside, leave interior dark empty shadow! Specification (Russian): {desc}.", h_refs
    if sec == 31:  # Helmet crests/toppers facing 3/4-right, floating alone on #FF00FF!
        return "1:1", f"{STYLE} {tier}. Draw ONLY a 3/4-right HELMET TOP CREST / PLUME / HORNS ORNAMENT ({nm}) floating alone on solid magenta #FF00FF — NO helmet dome below it! Designed to mount cleanly on top of any chibi helmet. Specification (Russian): {desc}.", h_refs
    if nm == "work_tongs_open":
        return "9:16", f"{STYLE} Draw blacksmith IRON TONGS ({nm}) standing vertically straight UP with the hinged jaws at the top slightly OPEN and EMPTY (an ingot/blade will be inserted between the open jaws by the game!). Specification (Russian): {desc}.", [REF_SW0]
    if nm == "smith_apron":
        return "1:1", f"{STYLE} Draw a 3/4-right CHIBI BLACKSMITH LEATHER APRON ({nm}) worn over a cream linen shirt matching the exact stout chibi torso silhouette of reference 1 (cuirass_plain_v3): heavy worn brown leather smithing apron with scorch marks, front tool pocket, leather straps, dark ink outlines. Specification (Russian): {desc}.", [REF_CUIR]
    raise ValueError((sec, nm))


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
    items = parse_q12()
    META_JSON.write_text(json.dumps(items, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Queue 12 + Part 10 modules parsed: {len(items)} open items", flush=True)
    ok_cnt, fails = 0, []
    with concurrent.futures.ThreadPoolExecutor(max_workers=8) as ex:
        for fut in concurrent.futures.as_completed([ex.submit(run_one, it) for it in items]):
            nm, ok, msg = fut.result()
            if ok:
                ok_cnt += 1
                if ok_cnt % 8 == 0 or ok_cnt == len(items):
                    print(f"[{ok_cnt:2d}/{len(items)}] latest={nm} ({msg})", flush=True)
            else:
                fails.append((nm, msg))
                print(f"[FAIL] {nm}: {msg}", flush=True)
    print(f"\nDONE: {ok_cnt}/{len(items)} ok | fails={len(fails)}")
    if fails:
        sys.exit(1)


if __name__ == "__main__":
    main()
