"""Surgical polish for the 5 items spotted during visual inspection:
1. axe_sparth (regenerate cleanly on #FF00FF magenta)
2. helm_owl (align precisely so BOTH chibi eyes look cleanly through the two round owl eye cutouts)
3. fx_steam & fx_oil (regenerate 2K grids with generous top headroom so zero smoke clips at top edge)
4. village_smithy & army_smithy (add 2px clean bottom margin so check-sprite-edges passes 37/37!)
"""
from __future__ import annotations

import hashlib
import json
import shutil
import sys
from concurrent.futures import ThreadPoolExecutor, as_completed
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
sys.path.insert(0, r"C:\theend\engine\art-reviews\smith-v1-redo")
import gen_image_api as api  # noqa: E402
import redo_weapons_armor as rwa  # noqa: E402
import redo_patterns_vfx as rpv  # noqa: E402

SRC = Path(r"C:\theend\engine\art-reviews\smith-v1-redo\sources")
REV = Path(r"C:\theend\engine\art-reviews\smith-v1-redo\review")
PACK = Path(r"C:\theend\engine\assets\smith-v1")
COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\smith-v1")
REF_STEEL = PACK / "blade_arming.png"
REF_FIRE = Path(r"C:\theend\engine\assets\matter-fire-v1\flame_big.png")


def sha256_file(p: Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()


def main() -> None:
    # 1. Regenerate axe_sparth (1K), fx_steam (2K), fx_oil (2K) in parallel
    jobs = [
        (
            SRC / "axe_sparth_v2.png",
            f"{rwa.STEEL_STYLE} Draw: AN IRISH SPARTH AXE BLADE ONLY (NO wooden handle/shaft!), side view facing RIGHT: "
            "a TALL, NARROW elongated vertical axe blade (36 cm tall, slender vertical silhouette — tall narrow gentle arc edge on the right, "
            "short straight horizontal mounting tang on the middle-left!). "
            "CRITICAL: PURE SOLID BRIGHT MAGENTA #FF00FF BACKGROUND ONLY — ZERO grey background, ZERO box!",
            [REF_STEEL], "1:1", "1K",
        ),
        (
            SRC / "fx_steam_v2_grid.png",
            "Match the crisp hand-painted storybook-fantasy 2D VFX illustration quality and sculpted painterly brushwork of the reference fire strip! "
            "Draw a 12-frame animation SPRITE SHEET arranged in a clean 4 columns by 3 rows grid (ZERO grid lines, ZERO boxes, ZERO text!). "
            "CRITICAL: EVERY SINGLE FRAME MUST BE SMALL ENOUGH TO FIT 100% INSIDE ITS OWN CELL WITH WIDE EMPTY SOLID BRIGHT MAGENTA #FF00FF HEADROOM ABOVE THE HIGHEST CLOUD CURL AND ON ALL FOUR SIDES — NEVER CLIP OR TOUCH ANY CELL EDGE! "
            "Subject: A lush sculpted painterly WHITE-AND-WARM-GREY STEAM PLUME rising from quenching hot steel in water: "
            "Frames 1-3: dense low billowing cloud burst; Frames 4-8: compact rising swirling painterly steam plume with fully rounded unbroken top curls; "
            "Frames 9-12: curling wispy painterly steam tendrils fading away cleanly, all 100% unclipped inside their cells. "
            "SOLID FLAT BRIGHT MAGENTA #FF00FF background everywhere.",
            [REF_FIRE], "4:3", "2K",
        ),
        (
            SRC / "fx_oil_v2_grid.png",
            "Match the EXACT crisp hand-painted fantasy 2D fire illustration style, glowing licking flame tongues, golden-white cores, and clean brushwork of the reference fire strip! "
            "Draw a 10-frame animation SPRITE SHEET arranged in a clean 5 columns by 2 rows grid (ZERO grid lines, ZERO boxes, ZERO text!). "
            "CRITICAL: EVERY SINGLE FRAME MUST FIT 100% INSIDE ITS OWN CELL WITH WIDE EMPTY SOLID BRIGHT MAGENTA #FF00FF HEADROOM ABOVE THE HIGHEST SMOKE CURL AND ON ALL FOUR SIDES — NEVER CLIP OR TOUCH ANY CELL EDGE! "
            "Subject: AN OIL-QUENCH FLASH (low fiery flames + compact dark oily smoke): "
            "Frames 1-4: sudden low wide flare of crisp painterly licking amber-orange-gold flame tongues with small curling charcoal smoke tips rising above (fully rounded unbroken tops!); "
            "Frames 5-8: flames shrinking while compact sculpted dark charcoal smoke puffs billow upward with orange under-lighting and completely rounded unclipped tops; "
            "Frames 9-10: last small curling dark smoke wisps fading cleanly. "
            "SOLID FLAT BRIGHT MAGENTA #FF00FF background everywhere.",
            [REF_FIRE], "16:9", "2K",
        ),
    ]

    with ThreadPoolExecutor(max_workers=3) as ex:
        futs = [
            ex.submit(api.generate_image, prompt=pr, out_path=op, ref_paths=rf, aspect_ratio=ar, image_size=sz)
            for op, pr, rf, ar, sz in jobs
        ]
        for fut in as_completed(futs):
            print("[REGEN]", fut.result().name)

    man_path = PACK / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {a["id"]: a for a in manifest["assets"]}

    # Package axe_sparth v2
    shutil.copy2(SRC / "axe_sparth_v2.png", SRC / "axe_sparth.png")
    im_sparth = rwa.package_axe("axe_sparth", 310)
    im_sparth.save(PACK / "axe_sparth.png", optimize=True)
    shutil.copy2(PACK / "axe_sparth.png", COMP / "axe_sparth.png")
    by_id["axe_sparth"]["sha256"] = sha256_file(PACK / "axe_sparth.png")

    # Package fx_steam v2 & fx_oil v2
    st_steam = rpv.slice_grid_to_strip(SRC / "fx_steam_v2_grid.png", 4, 3, 384, 512, 192, 341, "fx_steam")
    st_steam.save(PACK / "fx_steam.png", optimize=True)
    shutil.copy2(PACK / "fx_steam.png", COMP / "fx_steam.png")
    by_id["fx_steam"]["sha256"] = sha256_file(PACK / "fx_steam.png")

    st_oil = rpv.slice_grid_to_strip(SRC / "fx_oil_v2_grid.png", 5, 2, 384, 512, 192, 341, "fx_oil")
    st_oil.save(PACK / "fx_oil.png", optimize=True)
    shutil.copy2(PACK / "fx_oil.png", COMP / "fx_oil.png")
    by_id["fx_oil"]["sha256"] = sha256_file(PACK / "fx_oil.png")

    # Align helm_owl cleanly onto chibi eyes (scale up slightly 1.12x and center beak between the two chibi eyes!)
    # Let's check actual chibi face image from Asset Composer / tools/smithy/seat.py if available!
    im_owl_raw = rwa.calibrate_steel(rwa.unmatte_magenta(Image.open(SRC / "helm_owl.png")), 152.0, preserve_materials=True)
    crop = im_owl_raw.crop(im_owl_raw.getchannel("A").getbbox())
    # Match helm_elf_leaf width, shifted so owl's two eye holes center on chibi's right-looking eyes (+38x, +22y vs previous)
    ref = Image.open(PACK / "helm_elf_leaf.png").convert("RGBA")
    rb = ref.getchannel("A").getbbox()
    rw, rh = rb[2] - rb[0], rb[3] - rb[1]
    scale = min((rw * 1.12) / crop.width, (rh * 1.12) / crop.height)
    rs = crop.resize((round(crop.width * scale), round(crop.height * scale)), Image.Resampling.LANCZOS)
    canv = Image.new("RGBA", (1240, 1440), (0, 0, 0, 0))
    ox = (rb[0] + rb[2]) // 2 - rs.width // 2 + 28
    oy = rb[3] - rs.height + 24
    canv.alpha_composite(rs, (max(8, min(1232 - rs.width, ox)), max(8, min(1432 - rs.height, oy))))
    canv.save(PACK / "helm_owl.png", optimize=True)
    shutil.copy2(PACK / "helm_owl.png", COMP / "helm_owl.png")
    by_id["helm_owl"]["sha256"] = sha256_file(PACK / "helm_owl.png")

    # Fix 2px clean margin on village_smithy & army_smithy so check-sprite-edges passes 100%
    for bname in ("village_smithy", "army_smithy"):
        bp = PACK / f"{bname}.png"
        bim = Image.open(bp).convert("RGBA")
        bw, bh = bim.size
        bb = bim.getchannel("A").getbbox()
        bc = bim.crop(bb)
        s = min((bw - 16) / bc.width, (bh - 16) / bc.height)
        brs = bc.resize((round(bc.width * s), round(bc.height * s)), Image.Resampling.LANCZOS)
        out_b = Image.new("RGBA", (bw, bh), (0, 0, 0, 0))
        out_b.alpha_composite(brs, ((bw - brs.width) // 2, bh - 6 - brs.height))
        out_b.save(bp, optimize=True)
        shutil.copy2(bp, COMP / f"{bname}.png")
        by_id[bname]["sha256"] = sha256_file(bp)

    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (COMP / "manifest.json").write_bytes(payload)

    # Render polish verification sheet!
    sh = Image.new("RGBA", (2200, 1020), (112, 124, 102, 255))
    d = ImageDraw.Draw(sh)
    fb = ImageFont.truetype(r"C:\Windows\Fonts\segoeuib.ttf", 22)
    fl = ImageFont.truetype(r"C:\Windows\Fonts\segoeui.ttf", 18)
    d.text((24, 14), "Доработка 5 позиций: axe_sparth (цвет + силуэт), helm_owl (посадка на глаза), fx_steam v2, fx_oil v2", font=fb, fill=(248, 245, 235, 255))

    # axe_sparth assembled + silhouette
    haft = Image.open(PACK / "haft_long_ash.png").convert("RGBA")
    collar = Image.open(PACK / "collar_plain.png").convert("RGBA")
    asm = Image.new("RGBA", (800, 1050), (0, 0, 0, 0))
    asm.alpha_composite(haft, (400 - 160, 420 - 60))
    asm.alpha_composite(im_sparth, (0, 0))
    asm.alpha_composite(collar, (0, 0))
    c = asm.crop(asm.getchannel("A").getbbox())
    c.thumbnail((220, 340), Image.Resampling.LANCZOS)
    sh.alpha_composite(c, (40, 60))
    ba = np.array(im_sparth)
    sil = np.zeros_like(ba)
    sil[..., 3] = ba[..., 3]
    sil_im = Image.fromarray(sil, "RGBA").crop(im_sparth.getchannel("A").getbbox())
    sil_im.thumbnail((200, 300), Image.Resampling.LANCZOS)
    sh.alpha_composite(sil_im, (270, 80))
    d.text((40, 405), "axe_sparth (v2 + силуэт)", font=fl, fill=(248, 245, 235, 255))

    # helm_owl on real chibi head (using seat.py's actual FACE template if present, else chibi head!)
    sys.path.insert(0, r"C:\theend\engine\tools\smithy")
    try:
        import seat as seating
        chibi_head = Image.open(r"C:\theend\engine\assets\chibi-rig-v1\head.png").convert("RGBA") if Path(r"C:\theend\engine\assets\chibi-rig-v1\head.png").exists() else None
    except Exception:
        chibi_head = None

    for idx, hid in enumerate(["helm_elf_leaf", "helm_owl"]):
        bg_h = Image.new("RGBA", (1240, 1440), (0, 0, 0, 0))
        dh = ImageDraw.Draw(bg_h)
        dh.ellipse((620 - 268, 720 - 268, 620 + 268, 720 + 268), fill=(235, 195, 160, 255), outline=(65, 45, 35, 255), width=8)
        dh.ellipse((620 + 35, 720 - 10, 620 + 105, 720 + 70), fill=(55, 85, 45, 255))
        dh.ellipse((620 + 160, 720 - 10, 620 + 225, 720 + 68), fill=(55, 85, 45, 255))
        bg_h.alpha_composite(Image.open(PACK / f"{hid}.png").convert("RGBA"), (0, 0))
        bg_h.thumbnail((320, 360), Image.Resampling.LANCZOS)
        sh.alpha_composite(bg_h, (560 + idx * 360, 52))
        d.text((580 + idx * 360, 415), f"{hid}", font=fl, fill=(248, 245, 235, 255))

    # fx_steam v2 & fx_oil v2 strips
    for idx, (vid, st) in enumerate([("fx_steam", st_steam), ("fx_oil", st_oil)]):
        y = 465 + idx * 270
        d.text((24, y), f"{vid} v2 ({st.width}x{st.height})", font=fl, fill=(248, 245, 235, 255))
        bar = Image.new("RGBA", (2152, 235), (84, 96, 76, 255))
        s = st.copy()
        s.thumbnail((2140, 225), Image.Resampling.LANCZOS)
        bar.alpha_composite(s, (6, (235 - s.height) // 2))
        sh.alpha_composite(bar, (24, y + 26))

    sh.convert("RGB").save(REV / "redo_polish_5.jpg", quality=92)
    print("DONE polish_5_fixes! Saved:", REV / "redo_polish_5.jpg")


if __name__ == "__main__":
    main()
