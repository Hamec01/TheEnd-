"""Generate all 62 Queue 11 parts (Part 5: 16 shields/bosses, Part 7: 12 seamless metal patterns,
Part 8: 10 remaining smithy props & buildings in warm honey-brown wood/clean stone, Part 32: 24 more shields/bosses),
1 detail per image, 8 parallel workers."""
from __future__ import annotations

import concurrent.futures
import json
import sys
import threading
from pathlib import Path

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
import gen_image_api as api  # noqa: E402

HTML_PATH = Path(r"C:\theend\engine\docs\materials\index.html")
Q11_ROOT = Path(r"C:\theend\engine\art-reviews\smith-v1-q11")
SRC = Q11_ROOT / "sources"
META_JSON = Q11_ROOT / "q11_items.json"

REF_SW0 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\swords_fantasy_0.png")
REF_SHIELD = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\weapons_6.png")
REF_TABLE = Path(r"C:\theend\engine\assets\interiors-v1\table.png")
REF_BARREL = Path(r"C:\theend\engine\assets\matter-fire-v1\barrel.png")
REF_HEARTH = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\forge_hearth_v3.png")

LOCK = threading.Lock()
_orig_load, _orig_save = api.load_spend, api.save_spend
api.load_spend = lambda: (LOCK.acquire(), res := _orig_load(), LOCK.release())[1]  # type: ignore


def _locked_save(d):
    with LOCK:
        return _orig_save(d)


api.save_spend = _locked_save

SHIELD_STYLE = (
    "Match the EXACT 2D game art style of the reference shield/weapon images: "
    "clean smooth bold dark charcoal-brown outer ink outline with crisp painterly dark-fantasy shading inside. "
    "BRIGHT neutral forged grey steel (~150/255, NO blue/yellow tint, NO pure white glare); "
    "warm honey-brown wood for wooden shields; warm yellow-gold ONLY for trim if specified. "
    "NO gems (empty sockets), NO magic glow, NO blood. Light from top-left. Strictly flat straight-on FRONT view. "
    "Single isolated item centered with AT LEAST 15% empty solid bright magenta #FF00FF margin on all four sides "
    "(NO white frame, NO shadow, NO text)."
)

PROP_STYLE = (
    "Match the EXACT warm, clean, readable 2D painted RPG furniture style of the game references (table.png, barrel.png, and bright grey stone forge_hearth_v3): "
    "WARM HONEY-BROWN oak wood with broad clean planks and calm planes, clean medium-grey stone (mean luma ~95), crisp dark iron fittings, ZERO muddy grime! "
    "Strictly FRONT-FACING slightly top-down camera (horizontal bottom edge, NOT angled isometric!). "
    "Single isolated prop centered with AT LEAST 15% empty solid bright magenta #FF00FF margin on all four sides, NO ground patch, NO shadow, NO text."
)

TARGET_SECTIONS = {5, 7, 8, 32}


def parse_q11() -> list[dict]:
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
    tier = "UNIQUE ornate silhouette" if item["tier"] == "уникальная" else "Standard blacksmith piece"
    sh_refs = [REF_SHIELD, REF_SW0] if REF_SHIELD.exists() else [REF_SW0]

    if sec in (5, 32):
        if nm.startswith("boss_"):
            return "1:1", f"{STYLE_BOSS(SHIELD_STYLE, tier, nm, desc)}", sh_refs
        return "3:4", f"{SHIELD_STYLE} {tier}. Draw ONLY a bare medieval SHIELD BASE ({nm}) facing strictly straight forward — NO central boss/emblem in the middle so modular shield bosses can sit cleanly on top! Specification (Russian): {desc}.", sh_refs

    if sec == 7:  # Seamless 512x512 metal overlay patterns (no magenta, seamless tileable on mid-grey!)
        return (
            "1:1",
            f"SEAMLESS TILEABLE 2D game texture overlay ({nm}) filling the ENTIRE square edge-to-edge (NO border, NO frame, NO text). "
            f"Flat neutral medium grey #808080 base with crisp, subtle, seamlessly repeating metal surface pattern/marks painted cleanly over it for overlay blending on forged steel. "
            f"Specification (Russian): {desc}.",
            [],
        )

    if sec == 8:  # Smithy props & 2 buildings
        if nm in ("village_smithy", "army_smithy"):
            return (
                "1:1",
                f"Dark adult medieval 2D RPG top-down/3/4 world building ({nm}), matching warm honey-brown timber and clean medium-grey stone of the references. "
                f"Front-facing slightly top-down game building view, open empty front awning/porch (no furniture inside), finished stone chimney(s). "
                f"Solid flat bright magenta #FF00FF background with >=12% empty margin on all four sides, NO ground patch, NO drop shadow, NO text. Specification (Russian): {desc}.",
                [REF_HEARTH, REF_TABLE],
            )
        return "1:1", f"{PROP_STYLE} Draw ONLY the blacksmith interior prop ({nm}). Specification (Russian): {desc}.", [REF_TABLE, REF_BARREL, REF_HEARTH]

    raise ValueError(sec)


def STYLE_BOSS(base: str, tier: str, nm: str, desc: str) -> str:
    return (
        f"{base} {tier}. Draw ONLY a compact centered medieval SHIELD BOSS / EMBLEM OVERLAY ({nm}) floating alone on solid magenta #FF00FF "
        f"(NO wooden or iron shield body behind it!). Designed to snap onto the center of any shield. Specification (Russian): {desc}."
    )


def run_one(item: dict) -> tuple[str, bool, str]:
    out = SRC / f"{item['id']}.png"
    if out.exists():
        return item["id"], True, "SKIP"
    aspect, prompt, refs = build_prompt_and_refs(item)
    try:
        api.generate_image(prompt=prompt, out_path=out, ref_paths=refs or None, aspect_ratio=aspect, image_size="1K")
        return item["id"], True, "OK"
    except Exception as e:
        return item["id"], False, str(e)


def main() -> None:
    SRC.mkdir(parents=True, exist_ok=True)
    items = parse_q11()
    META_JSON.write_text(json.dumps(items, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Queue 11 parsed: {len(items)} open items", flush=True)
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
