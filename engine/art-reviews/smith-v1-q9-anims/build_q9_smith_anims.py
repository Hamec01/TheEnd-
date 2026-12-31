"""Build all 10 Part 10 blacksmith chibi animations (RIGHT-facing strips, 512x384 per frame, pivot [256, 336])
using the real chibi head + smith_apron + chibi leather grip hands + work_tongs_open + forged hammer + blank/sword!
Outputs directly to engine/assets/smith-v1/ and Asset Composer mirror, updates manifest.json, and builds review sheet."""
from __future__ import annotations

import hashlib
import json
import math
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

REPO = Path(r"C:\theend\engine")
Q9_ROOT = REPO / "art-reviews" / "smith-v1-q9-anims"
REV = Q9_ROOT / "review"
OUT = REPO / "assets" / "smith-v1"
OUT_COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\smith-v1")

CHIBI_PATH = REPO / "art-reviews" / "telfaren-redrock-prototype" / "native" / "chibi" / "redrock-chibi-scale.png"
HAND_R = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-hands-v1\grip_leather_right.png")
HAND_L = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-hands-v1\grip_leather_left.png")
HAMMER_GAME = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\work_tools_3.png")


def sha256_file(p: Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()


def load_font(size: int = 16):
    for p in (r"C:\Windows\Fonts\segoeui.ttf", r"C:\Windows\Fonts\arial.ttf"):
        if Path(p).exists():
            return ImageFont.truetype(p, size)
    return ImageFont.load_default()


def paste_rot(canv: Image.Image, im: Image.Image, cx: float, cy: float, angle_deg: float) -> None:
    rot = im.rotate(-angle_deg, resample=Image.Resampling.BICUBIC, expand=True)
    canv.alpha_composite(rot, (round(cx - rot.width / 2), round(cy - rot.height / 2)))


def main() -> None:
    REV.mkdir(parents=True, exist_ok=True)
    fw, fh = 512, 384
    pivot = [256, 336]

    # Prepare modular chibi smith parts scaled cleanly to ~215px tall hero inside 512x384 frame
    chibi = Image.open(CHIBI_PATH).convert("RGBA")
    chibi = chibi.crop(chibi.getchannel("A").getbbox())
    ch_h = 216
    ch_w = round(chibi.width * ch_h / chibi.height)
    ch_s = chibi.resize((ch_w, ch_h), Image.Resampling.LANCZOS)
    head_im = ch_s.copy()
    ha = np.asarray(head_im).copy()
    ha[round(ch_h * 0.625):, :, 3] = 0
    head_im = Image.fromarray(ha, mode="RGBA")
    head_im = head_im.crop(head_im.getchannel("A").getbbox())

    apron = Image.open(OUT / "smith_apron.png").convert("RGBA")
    apron = apron.crop(apron.getchannel("A").getbbox())
    ap_w = round(ch_w * 0.96)
    ap_h = round(apron.height * ap_w / apron.width)
    apron_im = apron.resize((ap_w, ap_h), Image.Resampling.LANCZOS)

    hand_r = Image.open(HAND_R).convert("RGBA")
    hand_r = hand_r.crop(hand_r.getchannel("A").getbbox()).resize((36, 36), Image.Resampling.LANCZOS)
    hand_l = Image.open(HAND_L).convert("RGBA")
    hand_l = hand_l.crop(hand_l.getchannel("A").getbbox()).resize((36, 36), Image.Resampling.LANCZOS)

    tongs = Image.open(OUT / "work_tongs_open.png").convert("RGBA")
    tongs = tongs.crop(tongs.getchannel("A").getbbox())
    tongs.thumbnail((72, 108), Image.Resampling.LANCZOS)

    if HAMMER_GAME.exists():
        hammer = Image.open(HAMMER_GAME).convert("RGBA")
        hammer = hammer.crop(hammer.getchannel("A").getbbox())
        hammer.thumbnail((96, 118), Image.Resampling.LANCZOS)
    else:
        hammer = Image.open(OUT / "hammer_smith.png").convert("RGBA")
        hammer = hammer.crop(hammer.getchannel("A").getbbox())
        hammer.thumbnail((90, 90), Image.Resampling.LANCZOS)

    blank = Image.open(OUT / "blank_rough.png").convert("RGBA")
    blank = blank.crop(blank.getchannel("A").getbbox())
    blank.thumbnail((42, 112), Image.Resampling.LANCZOS)

    # Assemble a glowing sword for raise/quench/grind/assemble
    b_im = Image.open(OUT / "blade_arming.png").convert("RGBA")
    g_im = Image.open(OUT / "guard_bar.png").convert("RGBA")
    h_im = Image.open(OUT / "hilt_leather_brown.png").convert("RGBA")
    sw_full = Image.new("RGBA", (880, 1500), (0, 0, 0, 0))
    sw_full.alpha_composite(h_im, (320, 1160))
    sw_full.alpha_composite(b_im, (280, 60))
    sw_full.alpha_composite(g_im, (200, 1000))
    sword = sw_full.crop(sw_full.getchannel("A").getbbox())
    sword.thumbnail((74, 150), Image.Resampling.LANCZOS)

    scrap = Image.open(OUT / "scrap_bent.png").convert("RGBA")
    scrap = scrap.crop(scrap.getchannel("A").getbbox())
    scrap.thumbnail((52, 112), Image.Resampling.LANCZOS)

    def render_pose(
        body_dx: float = 0, body_dy: float = 0, body_rot: float = 0,
        head_dx: float = 0, head_dy: float = 0, head_rot: float = 0,
        lh_x: float = 295, lh_y: float = 278, l_prop: tuple | None = None,
        rh_x: float = 228, rh_y: float = 282, r_prop: tuple | None = None,
        extra_prop: tuple | None = None,
    ) -> Image.Image:
        fr = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
        bx, by = 256 + body_dx, 286 + body_dy
        # Far/left hand + prop behind/beside body
        if l_prop is not None:
            im, px, py, ang = l_prop
            paste_rot(fr, im, px, py, ang)
        paste_rot(fr, hand_l, lh_x, lh_y, 0)
        # Torso (smith_apron)
        paste_rot(fr, apron_im, bx, by, body_rot)
        # Head on top of collar
        paste_rot(fr, head_im, bx + head_dx, by - 96 + head_dy, head_rot)
        # Extra floating prop (e.g., thrown spoiled blade)
        if extra_prop is not None:
            im, px, py, ang = extra_prop
            paste_rot(fr, im, px, py, ang)
        # Near/right hand + prop in front
        if r_prop is not None:
            im, px, py, ang = r_prop
            paste_rot(fr, im, px, py, ang)
        paste_rot(fr, hand_r, rh_x, rh_y, 0)
        return fr

    anims = {}

    # 1. smith_bellows (8f loop, 10fps): pulls lever down and releases
    nf, st = 8, Image.new("RGBA", (fw * 8, fh), (0, 0, 0, 0))
    for f in range(nf):
        t = 0.5 - 0.5 * math.cos(2 * math.pi * f / nf)
        fr = render_pose(body_dy=10 * t, body_rot=6 * t, head_dy=10 * t, head_rot=4 * t,
                         lh_x=312 + 8 * t, lh_y=215 + 62 * t, rh_x=298 + 10 * t, rh_y=225 + 64 * t)
        st.alpha_composite(fr, (f * fw, 0))
    anims["smith_bellows"] = (st, nf, 10, True, {})

    # 2. smith_heat (8f loop, 10fps): holds blank with tongs in coals, turns it gently
    nf, st = 8, Image.new("RGBA", (fw * 8, fh), (0, 0, 0, 0))
    for f in range(nf):
        s = math.sin(2 * math.pi * f / nf)
        fr = render_pose(body_dy=3 * s, body_rot=4 + 2 * s, head_rot=4 + 3 * s,
                         lh_x=315 + 8 * s, lh_y=276 + 4 * s,
                         l_prop=(blank, 395 + 8 * s, 274 + 4 * s, 88 + 10 * s),
                         rh_x=282 + 6 * s, rh_y=282 + 4 * s,
                         r_prop=(tongs, 338 + 8 * s, 278 + 4 * s, 86 + 6 * s))
        st.alpha_composite(fr, (f * fw, 0))
    anims["smith_heat"] = (st, nf, 10, True, {})

    # 3. smith_carry (8f loop, 12fps): walks holding tongs with hot blank forward
    nf, st = 8, Image.new("RGBA", (fw * 8, fh), (0, 0, 0, 0))
    for f in range(nf):
        bob = abs(math.sin(2 * math.pi * f / nf))
        sway = math.sin(2 * math.pi * f / nf)
        fr = render_pose(body_dy=-10 * bob, body_rot=4 + 3 * sway, head_dy=-10 * bob, head_rot=2 * sway,
                         lh_x=318, lh_y=272 - 8 * bob,
                         l_prop=(blank, 392, 266 - 8 * bob, 80 + 4 * sway),
                         rh_x=288, rh_y=278 - 8 * bob,
                         r_prop=(tongs, 342, 272 - 8 * bob, 78 + 4 * sway))
        st.alpha_composite(fr, (f * fw, 0))
    anims["smith_carry"] = (st, nf, 12, True, {})

    # 4. smith_strike_light (6f, 14fps -> ~0.43s): tongs in left, quick hammer tap with right
    nf, st = 6, Image.new("RGBA", (fw * 6, fh), (0, 0, 0, 0))
    angles = [-25, -55, -70, 55, 72, 15]
    hys = [265, 225, 210, 270, 286, 275]
    for f in range(nf):
        ang = angles[f]
        hit = 1.0 if f in (3, 4) else 0.0
        fr = render_pose(body_dy=5 * hit, body_rot=6 * hit, head_rot=4 * hit,
                         lh_x=305, lh_y=282, l_prop=(tongs, 348, 282, 85),
                         rh_x=270 + 36 * hit, rh_y=hys[f],
                         r_prop=(hammer, 286 + 52 * hit, hys[f] - 28 + 38 * hit, ang))
        st.alpha_composite(fr, (f * fw, 0))
    anims["smith_strike_light"] = (st, nf, 14, False, dict(hitFrame=4))

    # 5. smith_strike_heavy (10f, 11fps -> ~0.9s): windup behind head (hold frames 2..4), massive strike!
    nf, st = 10, Image.new("RGBA", (fw * 10, fh), (0, 0, 0, 0))
    hangs = [-35, -95, -135, -142, -138, -45, 78, 86, 52, 10]
    rhxs = [258, 232, 218, 214, 216, 278, 326, 330, 302, 274]
    rhys = [250, 180, 146, 142, 144, 188, 282, 290, 280, 274]
    for f in range(nf):
        lean = -8 if f in (2, 3, 4) else (12 if f in (6, 7) else 0)
        fr = render_pose(body_dy=max(0, lean * 0.7), body_rot=lean, head_rot=lean * 0.6,
                         lh_x=305, lh_y=284, l_prop=(tongs, 348, 284, 86),
                         rh_x=rhxs[f], rh_y=rhys[f],
                         r_prop=(hammer, rhxs[f] + 18 * math.sin(math.radians(hangs[f])), rhys[f] - 32 * math.cos(math.radians(hangs[f])), hangs[f]))
        st.alpha_composite(fr, (f * fw, 0))
    anims["smith_strike_heavy"] = (st, nf, 11, False, dict(windupHoldFrames=[2, 4], hitFrame=6))

    # 6. smith_quench (10f, 8fps -> ~1.25s): plunges blade into barrel, holds (frames 3..6), lifts out!
    nf, st = 10, Image.new("RGBA", (fw * 10, fh), (0, 0, 0, 0))
    depths = [0.0, 0.5, 0.9, 1.0, 1.0, 1.0, 0.95, 0.55, 0.15, 0.0]
    for f in range(nf):
        dp = depths[f]
        fr = render_pose(body_dy=8 * dp, body_rot=7 * dp, head_rot=8 * dp,
                         lh_x=312, lh_y=252 + 42 * dp,
                         l_prop=(sword, 345, 232 + 76 * dp, 175),
                         rh_x=296, rh_y=256 + 42 * dp)
        st.alpha_composite(fr, (f * fw, 0))
    anims["smith_quench"] = (st, nf, 8, False, dict(holdFrames=[3, 6]))

    # 7. smith_grind (8f loop, 12fps): presses blade against wheel, slides left & right
    nf, st = 8, Image.new("RGBA", (fw * 8, fh), (0, 0, 0, 0))
    for f in range(nf):
        sw = math.sin(2 * math.pi * f / nf)
        fr = render_pose(body_dy=4, body_rot=6, head_rot=6,
                         lh_x=320 + 16 * sw, lh_y=264,
                         l_prop=(sword, 355 + 18 * sw, 260, 82 + 4 * sw),
                         rh_x=285 + 14 * sw, rh_y=270)
        st.alpha_composite(fr, (f * fw, 0))
    anims["smith_grind"] = (st, nf, 12, True, {})

    # 8. smith_assemble (10f, 7fps -> ~1.43s): fits hilt at workbench & taps it snug
    nf, st = 10, Image.new("RGBA", (fw * 10, fh), (0, 0, 0, 0))
    for f in range(nf):
        tap = 1.0 if f in (2, 5, 8) else 0.0
        fr = render_pose(body_dy=4 + 3 * tap, body_rot=5 + 3 * tap, head_rot=8,
                         lh_x=308, lh_y=278, l_prop=(sword, 344, 276, 92),
                         rh_x=276 + 18 * tap, rh_y=252 + 22 * tap,
                         r_prop=(hammer, 294 + 26 * tap, 232 + 34 * tap, -35 + 88 * tap))
        st.alpha_composite(fr, (f * fw, 0))
    anims["smith_assemble"] = (st, nf, 7, False, {})

    # 9. smith_raise (10f, 7fps -> ~1.43s): lifts finished sword point-up and admires it
    nf, st = 10, Image.new("RGBA", (fw * 10, fh), (0, 0, 0, 0))
    lifts = [0.0, 0.3, 0.65, 0.92, 1.0, 1.0, 1.0, 0.95, 0.85, 0.8]
    for f in range(nf):
        lv = lifts[f]
        fr = render_pose(body_dy=-4 * lv, body_rot=-4 * lv, head_rot=-10 * lv,
                         lh_x=298 + 16 * lv, lh_y=278 - 68 * lv,
                         rh_x=308 + 14 * lv, rh_y=272 - 72 * lv,
                         r_prop=(sword, 326 + 14 * lv, 224 - 84 * lv, 12 - 12 * lv))
        st.alpha_composite(fr, (f * fw, 0))
    anims["smith_raise"] = (st, nf, 7, False, {})

    # 10. smith_spoiled (8f, 7fps -> ~1.15s): looks at ruined blade, tosses it away
    nf, st = 8, Image.new("RGBA", (fw * 8, fh), (0, 0, 0, 0))
    for f in range(nf):
        if f < 4:
            fr = render_pose(body_dy=3, head_rot=12,
                             lh_x=305, lh_y=265, r_prop=(scrap, 342, 240, 28 + f * 6), rh_x=292, rh_y=274)
        else:
            dt = (f - 3) / 4.0
            fr = render_pose(body_dy=6 * (1 - dt), body_rot=-8 * dt, head_rot=14,
                             lh_x=305 + 15 * dt, lh_y=265 - 12 * dt, rh_x=292 - 20 * dt, rh_y=282,
                             extra_prop=(scrap, 355 + 105 * dt, 248 + 75 * (dt ** 1.6), 45 + 140 * dt))
        st.alpha_composite(fr, (f * fw, 0))
    anims["smith_spoiled"] = (st, nf, 7, False, {})

    # Save strips & update manifest.json
    man_path = OUT / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {rec["id"]: rec for rec in manifest["assets"]}

    for nm, (st, nf, fps, lp, extra) in anims.items():
        p = OUT / f"{nm}.png"
        st.save(p, optimize=True)
        (OUT_COMP / p.name).write_bytes(p.read_bytes())
        by_id[nm] = dict(
            id=nm, file=p.name, category="chibi_animation",
            imageWidth=st.width, imageHeight=st.height,
            frameWidth=fw, frameHeight=fh, frames=nf, fps=fps, loop=lp, pivot=pivot,
            sha256=sha256_file(p), **extra,
        )
        print(f"[ANIM ] {nm:20s} {st.size} ({nf}f @ {fps}fps, loop={lp})")

    manifest["name"] = "THE END · Кузня (ПОЛНЫЙ НАБОР, 100%)"
    manifest["status"] = "complete"
    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    # Build review sheet showing all 10 smith animations (key frames side-by-side)
    font, tfont = load_font(13), load_font(22)
    sh = Image.new("RGBA", (1840, 1480), (128, 128, 128, 255))
    d = ImageDraw.Draw(sh)
    d.rectangle([0, 0, sh.width, 54], fill=(38, 36, 34, 255))
    d.text((20, 14), "THE END · Кузня · Часть 10: все 10 движений кузнеца на чиби (512×384, вправо; влево — зеркало)", font=tfont, fill=(244, 240, 232, 255))
    rh = 140
    for r_i, (nm, (st, nf, fps, lp, _)) in enumerate(anims.items()):
        ry = 64 + r_i * rh
        d.text((16, ry + 48), f"{nm}\n{nf}к · {fps}fps", font=font, fill=(18, 18, 22, 255))
        cw = min(158, 1600 // nf)
        for f in range(nf):
            fr = st.crop((f * fw, 0, (f + 1) * fw, fh))
            fr.thumbnail((cw - 4, rh - 10), Image.Resampling.LANCZOS)
            sh.alpha_composite(fr, (195 + f * cw, ry + (rh - fr.height) // 2))
    sh.convert("RGB").save(REV / "q9_10_smith_animations.jpg", quality=90)
    print("Saved Part 10 animations review sheet to", REV / "q9_10_smith_animations.jpg")


if __name__ == "__main__":
    main()
