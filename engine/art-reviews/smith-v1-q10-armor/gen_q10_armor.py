"""Generate all 36 remaining Queue 10 modular chibi armor parts (Part 4: 11 cuirasses, 11 pauldrons, 7 belts, 7 crests),
1 detail per image matching armor_fantasy_2 & our approved _v3 probe armor, 8 parallel workers."""
from __future__ import annotations

import concurrent.futures
import json
import sys
import threading
from pathlib import Path

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
import gen_image_api as api  # noqa: E402

HTML_PATH = Path(r"C:\theend\engine\docs\materials\index.html")
Q10_ROOT = Path(r"C:\theend\engine\art-reviews\smith-v1-q10-armor")
SRC = Q10_ROOT / "sources"
META_JSON = Q10_ROOT / "q10_items.json"

REF_ARM2 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\armor_fantasy_2.png")
REF_ARM3 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\armor_fantasy_3.png")
REF_CUIR = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\cuirass_plain_v3.png")
REF_PAUL = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\pauldrons_layers_v3.png")
REF_BELT = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\belt_wide_v3.png")
REF_CREST = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\crest_wolf_v3.png")

LOCK = threading.Lock()
_orig_load, _orig_save = api.load_spend, api.save_spend
api.load_spend = lambda: (LOCK.acquire(), res := _orig_load(), LOCK.release())[1]  # type: ignore


def _locked_save(d):
    with LOCK:
        return _orig_save(d)


api.save_spend = _locked_save

STYLE = (
    "Match the EXACT 2D chibi RPG art style of the reference armor images: "
    "clean bold dark charcoal-brown outer ink outlines, crisp stylized painted shading, stout chubby 3/4-right chibi torso proportions. "
    "BRIGHT neutral forged grey steel (~150/255, NO blue/yellow tint, NO pure white glare); "
    "warm yellow-gold ONLY for trim/accents if specified; natural colors for leather/cloth/fur. "
    "NO gems (empty sockets), NO magic glow, NO fire, NO blood. Light from top-left. "
    "Single isolated armor piece centered with AT LEAST 15% empty solid bright magenta #FF00FF margin on all four sides "
    "(NO white frame, NO shadow, NO text)."
)


def parse_q10() -> list[dict]:
    lines = HTML_PATH.read_text("utf-8").splitlines()
    start = next(i for i, l in enumerate(lines) if l.startswith("# 4. Броня"))
    items = []
    for l in lines[start + 1:]:
        if l.startswith("# ") or "</script>" in l:
            break
        if l.startswith("[ ] | "):
            parts = [x.strip() for x in l.split(" | ")]
            items.append(dict(id=parts[1], canvas=parts[2], tier=parts[3], desc=parts[4] if len(parts) > 4 else ""))
    return items


def build_prompt_and_refs(item: dict) -> tuple[str, list[Path]]:
    nm, desc = item["id"], item["desc"]
    tier = "UNIQUE ornate silhouette" if item["tier"] == "уникальная" else "Standard blacksmith armor piece"
    if nm.startswith("cuirass_"):
        return (
            f"{STYLE} {tier}. Draw ONLY the bare 3/4-right chibi torso CUIRASS ({nm}) with short dark padded sleeves matching the exact stout silhouette and collar of reference 1 (cuirass_plain_v3) — "
            f"NO shoulder pauldrons, NO waist belt, NO chest emblem! Specification (Russian): {desc}.",
            [REF_CUIR, REF_ARM2],
        )
    if nm.startswith("pauldrons_"):
        return (
            f"{STYLE} {tier}. Draw ONLY an asymmetric 3/4-right pair of chibi SHOULDER PAULDRONS ({nm}) floating in their exact wearing positions (empty magenta space between them — NO cuirass, NO collar, NO belt!), "
            f"left (near) shoulder larger, right (far) shoulder foreshortened, matching reference 1 (pauldrons_layers_v3). Specification (Russian): {desc}.",
            [REF_PAUL, REF_ARM2],
        )
    if nm.startswith("belt_"):
        return (
            f"{STYLE} {tier}. Draw ONLY the FRONT HALF of a curved 3/4-right chibi WAIST BELT / TASSET SKIRT ({nm}) floating alone on solid magenta #FF00FF (NO cuirass above it, NO back inside ring!). "
            f"Matches the curved waist of reference 2 (armor_fantasy_3). Specification (Russian): {desc}.",
            [REF_BELT, REF_ARM3],
        )
    if nm.startswith("crest_"):
        return (
            f"{STYLE} {tier}. Draw ONLY a compact 3/4-right chibi ARMOR CHEST CREST / EMBLEM ({nm}) floating alone on solid magenta #FF00FF (NO cuirass behind it!). "
            f"Matches the crisp bold-ink style of reference 1 (crest_wolf_v3). Specification (Russian): {desc}.",
            [REF_CREST, REF_ARM2],
        )
    raise ValueError(nm)


def run_one(item: dict) -> tuple[str, bool, str]:
    out = SRC / f"{item['id']}.png"
    if out.exists():
        return item["id"], True, "SKIP"
    prompt, refs = build_prompt_and_refs(item)
    try:
        api.generate_image(prompt=prompt, out_path=out, ref_paths=refs, aspect_ratio="1:1", image_size="1K")
        return item["id"], True, "OK"
    except Exception as e:
        return item["id"], False, str(e)


def main() -> None:
    SRC.mkdir(parents=True, exist_ok=True)
    items = parse_q10()
    META_JSON.write_text(json.dumps(items, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Queue 10 (Armor) parsed: {len(items)} open items", flush=True)
    ok_cnt, fails = 0, []
    with concurrent.futures.ThreadPoolExecutor(max_workers=8) as ex:
        for fut in concurrent.futures.as_completed([ex.submit(run_one, it) for it in items]):
            nm, ok, msg = fut.result()
            if ok:
                ok_cnt += 1
                if ok_cnt % 6 == 0 or ok_cnt == len(items):
                    print(f"[{ok_cnt:2d}/{len(items)}] latest={nm} ({msg})", flush=True)
            else:
                fails.append((nm, msg))
                print(f"[FAIL] {nm}: {msg}", flush=True)
    print(f"\nDONE: {ok_cnt}/{len(items)} ok | fails={len(fails)}")
    if fails:
        sys.exit(1)


if __name__ == "__main__":
    main()
