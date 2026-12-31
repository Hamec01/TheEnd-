"""Generate and package fantasy-village-v2 (18 buildings & props) in the exact
warm, chunky, clean storybook-fantasy 2D style of fantasy-village-v1."""
from __future__ import annotations

import hashlib
import json
import shutil
import sys
import threading
from concurrent.futures import ThreadPoolExecutor, as_completed
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
import gen_image_api as api  # noqa: E402

REF_PATH = Path(r"C:\theend\engine\art-reviews\smith-v1-q11\sources\_ref_top_row_game_houses.png")
WORK_DIR = Path(r"C:\theend\engine\art-reviews\fantasy-village-v2")
SRC_DIR = WORK_DIR / "sources"
REV_DIR = WORK_DIR / "review"
OUT_DIR = Path(r"C:\theend\engine\assets\fantasy-village-v2")
COMP_DIR = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\fantasy-village-v2")

STYLE = (
    "Match the EXACT 2D painted fantasy RPG building art style, three-quarter front-top-down camera angle, "
    "chunky chibi-world proportions, warm inviting color palette, clean warm-brown outlines, "
    "chunky rounded dressed light-grey/warm-beige stone blocks, rich honey-brown/chestnut timber beams, "
    "warm glowing amber leaded windows, and crisp clean painterly shading of the 3 reference buildings! "
    "ZERO gritty black crosshatching, ZERO dark muddy grimdark gloom, ZERO mossy black clutter — "
    "keep the exact clean, readable, warm-toned painted style of the 3 reference buildings! "
    "Single isolated structure centered with >=12% empty margin on all four sides. "
    "Solid flat bright magenta #FF00FF background filling all edges and any open gaps, "
    "NO ground grass or dirt patch, NO cast drop shadow, NO people, NO text."
)

# (key, ru_name, group, canvas_w, canvas_h, world_width, collision_radius, composer_height, prompt_desc)
ITEMS: list[tuple[str, str, str, int, int, float, float, int, str]] = [
    (
        "poor_shack_thatch", "Бедная лачуга (солома)", "buildings", 1152, 1080, 5.0, 1.5, 1200,
        "A small humble medieval POOR SHACK / HOVEL with a slightly uneven weathered golden-tan thatched roof "
        "patched with wooden boards, modest rough cream-plaster walls with patched honey-brown timber posts, "
        "a simple low cobblestone base, one tiny crooked wooden door, a single small shuttered window with soft warm glow, "
        "and a small crooked stone chimney. Cozy and worn, never dark or grim."
    ),
    (
        "poor_shack_plank", "Бедная лачуга (дощатая крыша)", "buildings", 1152, 1080, 5.0, 1.5, 1200,
        "A small humble medieval POOR SHACK / HOVEL with a weathered warm-brown overlapping wooden plank and bark-shingle roof, "
        "rough horizontal log and plaster walls, low fieldstone footing, a simple banded plank door, "
        "one small warm-lit window with a crooked wooden shutter, and a small firewood bundle tucked against the side wall."
    ),
    (
        "peasant_house_thatch", "Дом крестьянина (соломенная крыша)", "buildings", 1312, 1199, 6.0, 1.8, 1400,
        "A cozy medieval PEASANT HOUSE with a thick rounded golden-yellow thatched roof and a small dormer window, "
        "warm cream-plaster half-timbered walls with honey-brown wooden beams, sturdy chunky light-grey cobblestone foundation, "
        "arched plank front door with low stone steps, warm glowing amber windows with wooden shutters, and a chunky stone chimney."
    ),
    (
        "peasant_house_shingle", "Дом крестьянина (гонтовая крыша)", "buildings", 1312, 1199, 6.0, 1.8, 1400,
        "A cozy medieval PEASANT HOUSE with a steep warm chestnut-brown wooden shingle pitched roof and timber gable trim, "
        "chunky light-grey stone lower walls and warm cream half-timbered upper gable, sturdy arched wooden front door, "
        "warm glowing amber leaded windows with flower boxes, and a neat stone chimney on the right."
    ),
    (
        "peasant_house_terracotta", "Дом крестьянина (черепичная крыша)", "buildings", 1312, 1199, 6.0, 1.8, 1400,
        "A cozy medieval PEASANT HOUSE with a bright warm terracotta-red clay tile roof and small gabled porch overhang, "
        "chunky dressed stone foundation, warm cream-plaster and dark-oak half-timber walls, warm amber-lit leaded windows, "
        "a sturdy wooden door with stone stoop, and a chunky stone chimney with terracotta pot."
    ),
    (
        "merchant_shop", "Лавка торговца", "buildings", 1360, 1220, 6.5, 2.0, 1450,
        "A lively medieval MERCHANT SHOP / TRADING STORE: two-story half-timbered and dressed-stone building with a warm "
        "terracotta-red tiled roof, a striped warm-blue-and-cream canvas awning over an open front wooden display counter "
        "stocked with neat baskets, cloth bolts, pottery jugs, and small wooden crates, warm glowing amber shop windows, "
        "and a hanging wooden shop sign bracket (no text on sign)."
    ),
    (
        "guild_hall_warriors", "Дом гильдии воинов", "buildings", 1560, 1360, 8.5, 2.6, 1650,
        "A sturdy proud medieval WARRIORS GUILD HALL: fortified chunky light-grey dressed stone lower floor with a grand arched "
        "iron-bound timber entrance and wide stone steps, half-timbered upper story with thick honey-brown beams, "
        "steep warm crimson-terracotta tiled roof with a small corner watch-turret, warm glowing amber windows, "
        "and an ornate decorative crest shield emblem mounted above the doorway (no text)."
    ),
    (
        "guild_hall_craft", "Дом гильдии ремесленников", "buildings", 1560, 1360, 8.5, 2.6, 1650,
        "A handsome wealthy medieval CRAFTSMEN & MERCHANTS GUILD HALL: dressed warm-grey stone masonry and rich chestnut "
        "half-timbered upper floor with decorative carved timber bay windows, curved warm copper-and-slate roof with dormers "
        "(harmonizing with the copper-roofed 3rd reference house), grand arched double wooden doors with stone steps, "
        "warm amber leaded windows, and a gilded decorative emblem medallion above the door (no text)."
    ),
    (
        "magic_school", "Магическая школа", "buildings", 1600, 1440, 9.0, 2.8, 1750,
        "An enchanting storybook-fantasy MAGIC SCHOOL / ARCANE ACADEMY in the EXACT same chunky clean warm style as the 3 reference buildings: "
        "chunky light-grey/warm-beige dressed stone walls with warm honey-gold stone trim, steep deep-royal-blue and warm-copper "
        "shingled roofs with a tall round stone observatory spire tower on one side topped with a brass astrolabe finial, "
        "arched stone doorway with carved stone keystone, and arched leaded windows glowing warmly with soft amber and hints of magical turquoise light."
    ),
    (
        "warehouse", "Склад", "buildings", 1480, 1260, 8.0, 2.5, 1500,
        "A solid sturdy medieval WAREHOUSE / STOREHOUSE: wide chunky dressed-stone foundation and heavy honey-brown timber-framed walls, "
        "broad pitched warm brown-slate shingle roof, large double iron-bound wooden cargo doors at the front, "
        "a small wooden hoist crane beam sticking out from the upper loft hatch under the gable, "
        "and neat stacked wooden crates and oak barrels resting on a small stone loading stoop beside the doors."
    ),
    (
        "barn", "Амбар", "buildings", 1480, 1280, 8.0, 2.5, 1520,
        "A classic cozy medieval VILLAGE BARN / GRANARY: chunky low cobblestone base, warm honey-brown and chestnut timber plank "
        "and beam walls, a tall steep golden-tan thatched or warm-shingle gambrel/pitched roof with an open upper hayloft shutter "
        "showing golden hay bales inside, wide double X-braced wooden barn doors in the front, and a neat wooden ladder leaning beside the door."
    ),
    (
        "tavern_village", "Деревенская таверна", "buildings", 1440, 1300, 7.5, 2.3, 1550,
        "A cozy inviting medieval VILLAGE TAVERN / INN: chunky stone foundation, warm cream-plaster half-timbered two-story walls "
        "with overhanging upper timber floor, warm rustic orange-brown tiled roof with a chunky stone chimney, "
        "covered timber entrance porch with warm glowing lantern, oak ale barrels beside the steps, bright warm glowing amber windows, "
        "and a hanging wooden tavern sign shaped like a tankard (no text)."
    ),
    (
        "tavern_roadside", "Придорожный трактир", "buildings", 1500, 1320, 8.0, 2.5, 1580,
        "A welcoming medieval ROADSIDE TAVERN / WAYSIDE INN: sturdy warm-grey stone ground floor with timber-framed upper dormers, "
        "broad warm-brown wooden shingle roof with two chunky stone chimneys, a wide covered wooden veranda/porch along the front "
        "with warm glowing lanterns, a hitching rail and wooden ale barrels neatly placed by the porch, and cozy glowing amber windows."
    ),
    (
        "tavern_grand", "Большая городская таверна", "buildings", 1640, 1400, 9.5, 2.9, 1700,
        "A grand lively medieval TOWN TAVERN / GRAND INN: multi-gabled two-and-a-half-story building with chunky dressed stone lower arches, "
        "rich honey-brown half-timbered upper bays and ornate wooden balconies, vibrant warm terracotta-red tiled roofs with dormers "
        "and a tall stone hearth chimney, wide arched double inn doors with stone steps, warm glowing stained-amber windows, "
        "and warm brass lanterns flanking the entrance."
    ),
    (
        "animal_pen", "Загон для животных", "props", 1280, 960, 6.0, 2.0, 1050,
        "A charming medieval wooden ANIMAL PEN / LIVESTOCK PADDOCK in the exact same chunky clean storybook-fantasy style: "
        "a square/rectangular enclosure made of thick chunky honey-brown split-rail timber fence posts and a latched wooden gate, "
        "with a small cozy corner lean-to wooden shelter with a golden thatched roof, a wooden water trough, and a small hay feeder inside. "
        "NO animals inside, NO green grass floor, NO dirt ground pad — leave the interior ground completely transparent magenta #FF00FF so it blends onto any terrain!"
    ),
    (
        "well_wood", "Деревянный колодец", "props", 768, 768, 2.2, 0.8, 720,
        "A simple cozy medieval WOODEN VILLAGE WELL: chunky square log-timber well box built from warm honey-brown rounded logs, "
        "two sturdy wooden side posts supporting a wooden hand-crank windlass with coiled hemp rope and a small wooden bucket "
        "perched on the rim, simple small weathered plank rain hood on top. No ground patch, no shadow."
    ),
    (
        "well_stone", "Каменный колодец с навесом", "props", 768, 820, 2.5, 0.9, 780,
        "A classic medieval STONE VILLAGE WELL WITH ROOF: chunky circular base built of rounded light-grey/warm-beige dressed stone blocks, "
        "two thick honey-brown wooden posts supporting a neat pitched warm terracotta-red tiled roof, "
        "wooden windlass crank with rope and wooden bucket hanging over the well mouth. No ground patch, no shadow."
    ),
    (
        "well_ornate", "Городской парадный колодец", "props", 820, 880, 2.8, 1.0, 850,
        "An ornate medieval TOWN PLAZA WELL harmonizing with the 3rd copper-roofed reference house: "
        "chunky octagonal carved warm-grey stone basin set on a neat circular stone step, four carved stone corner pillars "
        "with decorative warm-gold stone accents supporting a domed warm copper-and-timber canopy roof with a small finial, "
        "and a polished bronze/wood bucket on a chain. No ground patch, no shadow."
    ),
]

_SPEND_LOCK = threading.Lock()


def sha256_file(p: Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()


def unmatte_magenta(im: Image.Image, min_frac: float = 0.003) -> Image.Image:
    rgb = np.asarray(im.convert("RGB"), dtype="float32")
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    luma = 0.299 * r + 0.587 * g + 0.114 * b
    sat = np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)
    mag = np.minimum(r, b) - g

    # Detect magenta background everywhere (outer + interior fence/roof gaps)
    bg = (mag > 42.0) & (r > 110.0) & (b > 110.0)
    # Catch occasional white border bleed
    is_w = (luma > 232.0) & (sat < 18.0)
    if is_w.any():
        seeds = bg.copy()
        seeds[0, :] = seeds[-1, :] = seeds[:, 0] = seeds[:, -1] = True
        w_lbl, _ = ndi.label(is_w)
        touching = set(np.unique(w_lbl[ndi.binary_dilation(seeds, iterations=3) & is_w])) - {0}
        if touching:
            w_cnts = np.bincount(w_lbl.ravel())
            bg_ids = [i for i in touching if w_cnts[i] >= int(rgb.shape[0] * rgb.shape[1] * 0.02)]
            if bg_ids:
                bg = bg | np.isin(w_lbl, bg_ids)

    fg = ~bg
    fringe = fg & ndi.binary_dilation(bg, iterations=2) & ((mag > 14.0) | ((luma > 210.0) & (sat < 20.0)))
    fg = fg & ~fringe

    lbls, n = ndi.label(fg)
    if n > 1:
        cnts = np.bincount(lbls.ravel())
        mx = int(cnts[1:].max())
        fg = fg & (cnts[lbls] >= max(24, int(mx * min_frac)))

    bg = ~fg
    dist = ndi.distance_transform_edt(fg)
    alpha = np.clip(dist / 1.5, 0.0, 1.0)
    alpha[bg] = 0.0

    clean = rgb.copy()
    rim = fg & (dist <= 3.5)
    if rim.any():
        spill = np.maximum(0.0, np.minimum(clean[..., 0], clean[..., 2]) - clean[..., 1])
        ms = rim & (spill > 4.0)
        clean[ms, 0] = np.minimum(clean[ms, 0], clean[ms, 1] + 4.0)
        clean[ms, 2] = np.minimum(clean[ms, 2], clean[ms, 1] + 4.0)

    a_u8 = (alpha * 255.0).round().clip(0, 255).astype("uint8")
    a_u8[a_u8 < 16] = 0
    clear = a_u8 == 0
    if clear.any() and (~clear).any():
        iy, ix = ndi.distance_transform_edt(a_u8 < 128, return_distances=False, return_indices=True)
        clean[clear] = clean[iy[clear], ix[clear]]
    return Image.fromarray(np.dstack((clean.clip(0, 255).round().astype("uint8"), a_u8)), mode="RGBA")


def fit_on_canvas(im: Image.Image, tw: int, th: int) -> tuple[Image.Image, list[int], list[float]]:
    bbox = im.getchannel("A").getbbox()
    if bbox is None:
        raise ValueError("Empty alpha after unmatte!")
    crop = im.crop(bbox)
    pad_x = max(24, round(tw * 0.04))
    pad_top = max(20, round(th * 0.03))
    pad_bot = max(16, round(th * 0.02))
    s = min((tw - 2 * pad_x) / crop.width, (th - pad_top - pad_bot) / crop.height)
    nw = max(1, round(crop.width * s))
    nh = max(1, round(crop.height * s))
    rs = crop.resize((nw, nh), Image.Resampling.LANCZOS)
    canv = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    ox = (tw - nw) // 2
    oy = th - pad_bot - nh
    canv.alpha_composite(rs, (ox, oy))
    fb = canv.getchannel("A").getbbox()
    src_rect = [fb[0], fb[1], fb[2] - fb[0], fb[3] - fb[1]]
    pivot = [round((fb[0] + fb[2]) / 2.0, 1), fb[3]]
    return canv, src_rect, pivot


def generate_one(item: tuple[str, str, str, int, int, float, float, int, str]) -> tuple[str, Path, bool]:
    key, _, _, _, _, _, _, _, desc = item
    out_src = SRC_DIR / f"{key}.png"
    if out_src.exists() and out_src.stat().st_size > 20_000:
        return key, out_src, False
    prompt = f"{STYLE} Draw: {desc}"
    # Serialize spend-log updates cleanly? gen_image_api calls save_spend; wrap only if needed or call directly
    api.generate_image(
        prompt=prompt,
        out_path=out_src,
        ref_paths=[REF_PATH],
        aspect_ratio="1:1",
        image_size="1K",
    )
    return key, out_src, True


def make_sheet(
    title: str,
    cards: list[tuple[str, str, Image.Image]],
    out_jpg: Path,
    include_ref: bool = False,
) -> None:
    cols = 3
    cw, ch = 560, 440
    pad = 24
    ref_h = 0
    ref_img = None
    if include_ref:
        ref_img = Image.open(REF_PATH).convert("RGB")
        target_w = cols * cw + (cols - 1) * pad
        ref_h = round(ref_img.height * target_w / ref_img.width) + 46
        ref_img = ref_img.resize((target_w, round(ref_img.height * target_w / ref_img.width)), Image.Resampling.LANCZOS)

    rows = (len(cards) + cols - 1) // cols
    W = cols * cw + (cols + 1) * pad
    H = 60 + ref_h + rows * (ch + pad) + pad
    sh = Image.new("RGBA", (W, H), (112, 124, 102, 255))
    d = ImageDraw.Draw(sh)
    font_t = ImageFont.truetype(r"C:\Windows\Fonts\segoeuib.ttf", 24)
    font_l = ImageFont.truetype(r"C:\Windows\Fonts\segoeui.ttf", 19)
    d.text((pad, 16), title, font=font_t, fill=(248, 245, 235, 255))

    y0 = 56
    if include_ref and ref_img is not None:
        d.text((pad, y0), "ЭТАЛОН (fantasy-village-v1):", font=font_l, fill=(235, 242, 224, 255))
        sh.paste(ref_img, (pad, y0 + 28))
        y0 += ref_h

    for idx, (key, label, im) in enumerate(cards):
        r, c = divmod(idx, cols)
        x = pad + c * (cw + pad)
        y = y0 + r * (ch + pad)
        d.rounded_rectangle((x, y, x + cw, y + ch), radius=12, fill=(104, 116, 95, 255), outline=(134, 146, 124, 255), width=2)
        crop = im.crop(im.getchannel("A").getbbox())
        crop.thumbnail((cw - 28, ch - 56), Image.Resampling.LANCZOS)
        sh.alpha_composite(crop, (x + (cw - crop.width) // 2, y + (ch - 40 - crop.height) // 2 + 6))
        d.text((x + 14, y + ch - 34), f"{label} ({key})", font=font_l, fill=(248, 245, 235, 255))

    sh.convert("RGB").save(out_jpg, quality=92)


def main() -> None:
    SRC_DIR.mkdir(parents=True, exist_ok=True)
    REV_DIR.mkdir(parents=True, exist_ok=True)
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    COMP_DIR.mkdir(parents=True, exist_ok=True)

    # 1. Generate all 18 in parallel
    generated = 0
    with ThreadPoolExecutor(max_workers=6) as ex:
        futs = {ex.submit(generate_one, it): it[0] for it in ITEMS}
        for fut in as_completed(futs):
            key, p, is_new = fut.result()
            if is_new:
                generated += 1
            print(f"[GEN {'NEW' if is_new else 'CACHED'}] {key} -> {p.name}")

    # 2. Package all 18 into fantasy-village-v2 + Composer mirror
    assets = []
    packaged_imgs: dict[str, Image.Image] = {}
    for key, ru_name, group, tw, th, ww, col_r, comp_h, _ in ITEMS:
        raw = Image.open(SRC_DIR / f"{key}.png")
        rgba = unmatte_magenta(raw)
        canv, src_rect, pivot = fit_on_canvas(rgba, tw, th)
        out_p = OUT_DIR / f"{key}.png"
        canv.save(out_p, optimize=True)
        shutil.copy2(out_p, COMP_DIR / out_p.name)
        packaged_imgs[key] = canv
        assets.append({
            "id": f"village_v2_{key}",
            "key": key,
            "name": ru_name,
            "group": group,
            "file": f"{key}.png",
            "imageWidth": tw,
            "imageHeight": th,
            "sourceRect": src_rect,
            "pivot": pivot,
            "composerHeight": comp_h,
            "worldWidth": ww,
            "collisionRadius": col_r,
            "touchesCanvasEdge": False,
            "sha256": sha256_file(out_p),
        })
        print(f"[PKG] {key:26s} {tw}x{th}  rect={src_rect}")

    manifest = {
        "schemaVersion": 1,
        "id": "fantasy-village-v2",
        "name": "THE END · Фэнтези-поселение 2",
        "assets": assets,
    }
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    (OUT_DIR / "manifest.json").write_bytes(payload)
    (COMP_DIR / "manifest.json").write_bytes(payload)

    # 3. Build two comparison review sheets (9 items each)
    cards_1 = [(it[0], f"{it[1]} · {it[5]}м", packaged_imgs[it[0]]) for it in ITEMS[:9]]
    cards_2 = [(it[0], f"{it[1]} · {it[5]}м", packaged_imgs[it[0]]) for it in ITEMS[9:]]
    make_sheet("fantasy-village-v2 · Лист 1/2 (лачуги, дома, лавка, гильдии, маг школа)", cards_1, REV_DIR / "village_v2_sheet_1.jpg", include_ref=True)
    make_sheet("fantasy-village-v2 · Лист 2/2 (склад, амбар, таверны, загон, колодцы)", cards_2, REV_DIR / "village_v2_sheet_2.jpg", include_ref=False)

    print(f"\nDONE: {len(ITEMS)} items packaged ({generated} newly generated, est. ${generated * 0.034:.2f}).")
    print("Review sheets:", REV_DIR / "village_v2_sheet_1.jpg", REV_DIR / "village_v2_sheet_2.jpg")


if __name__ == "__main__":
    main()
