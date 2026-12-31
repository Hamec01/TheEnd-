"""Puts every sprite of the game that Asset Composer does not have into its pack «theend-game-v1».

The engine's folders stay the source; this only copies out of them. engine/prepare-composer.ps1 runs it at every start
of the editor and then rebuilds the panel; by hand: python engine/tools/sync-composer-sprites.py [--check]
The IDs are the ones of the engine's library, so «Открыть в Composer» finds the same thing.
"""
import hashlib, json, os, re, struct, sys, winreg
from pathlib import Path

ENGINE = Path(__file__).resolve().parents[1]
ASSETS = ENGINE / "assets"
FX = {"ground_crack": "трещина от прыжка", "ground_burst": "осколки от прыжка", "parry_sparks": "искры парирования", "block_sparks": "искры блока", "hit_flash": "вспышка удара", "blood_spray": "брызги крови",
      "blood_drops": "капли крови", "blood_ground": "кровь на земле", "stun_stars": "звёзды оглушения", "step_dust": "пыль из-под ног",
      "charge_glint": "блик замаха", "heavy_impact": "тяжёлый удар", "guard_break": "пробитая защита", "wood_chips": "щепки",
      "puddle-ripple": "круги на луже", "puddle-shapes": "лужи", "rain-body-hit": "капли по телу", "rain-body-runoff": "вода стекает",
      "rain-ground-splash": "брызги от земли", "rain-streaks": "струи",
      "shield_hold_dust": "пыль под щитом", "shield_slam_wave": "волна от удара щитом", "spear_flurry": "град ударов копьём"}
GROUND = {"cobblestone": "булыжник", "dirt": "земля", "dirt_alt": "земля 2", "farm_crops": "посевы", "farm_plowed": "пашня", "farm_wheat": "пшеница",
          "meadow": "луг", "mountains": "горы", "plains": "равнина", "sand": "песок", "sand_alt": "песок 2", "savanna": "саванна", "snow": "снег",
          "snow_peaks": "снежные вершины", "stone": "камень", "swamp": "болото", "water_deep": "глубокая вода", "water_shallow": "мелководье"}
MATTER_SCALE, INTERIOR_SCALE = 1.7, 1.35  # as in ComposerPackLibrary.cs


GROUNDS = {"grass": "трава", "sand": "песок", "stone": "камень", "snow": "снег"}


def skill_picture(name):
    if not name.startswith(("ground_crack", "ground_burst")):
        return FX.get(name, name)
    base, _, ground = name.removeprefix("ground_").partition("_")
    return FX["ground_" + base] + ": " + GROUNDS.get(ground, "земля")


def composer_root():
    found = os.environ.get("THEEND_ASSET_COMPOSER_ROOT")
    if not found:
        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, "Environment") as key:
                found = winreg.QueryValueEx(key, "THEEND_ASSET_COMPOSER_ROOT")[0]
        except OSError:
            pass
    if not found:
        beside, old = ENGINE.parents[1] / "asset-composer/artifacts/asset-composer", Path("E:/vectoreditor/artifacts/asset-composer")
        found = old if not beside.is_dir() and old.is_dir() else beside
    return Path(found)


def size(file):
    head = file.read_bytes()[:24]
    if head[1:4] != b"PNG":
        raise ValueError(f"not a PNG: {file}")
    return struct.unpack(">II", head[16:24])


def collect():
    out, taken = {}, set()

    def add(id, name, section, group, file, height, rect=None, pivot=None, folder=None):
        if id in out:
            return
        w, h = size(file)
        rect = rect or [0, 0, w, h]
        out[id] = (file, {"id": id, "name": name, "section": section, "group": group, "file": f"{folder or file.parent.name}/{file.name}",
                          "imageWidth": w, "imageHeight": h, "sourceRect": rect, "pivot": pivot or [rect[2] / 2, rect[3]],
                          "composerHeight": round(height, 3)})
        taken.add((file.parent.name, file.name))

    def pack(folder, prefix, section, scale=lambda a: 1):
        for a in json.loads((ASSETS / folder / "manifest.json").read_text("utf-8"))["assets"]:
            file, strip = ASSETS / folder / a["file"], a.get("frames")
            name = a["name"] + (f" · лента, кадров {strip}" if strip else "")
            add(prefix + a["id"], name, section, a["group"], file, a["composerHeight"] * scale(a), a["sourceRect"], None if strip else a["pivot"])

    pack("interiors-v1", "interiors_v1_", "Интерьер и пещеры", lambda a: 1 if a["group"] == "tiles" else INTERIOR_SCALE)
    pack("inventory-v1", "inventory_v1_", "Мешочки", lambda a: MATTER_SCALE)
    pack("matter-fire-v1", "matter_v1_", "Материя и огонь",
         lambda a: MATTER_SCALE * (1.5 if "campfire" in a["id"] or "plank_pile" in a["id"] else 1))
    pack("mountain-kit-v1", "", "Горы по кускам")
    for a in json.loads((ASSETS / "combat-fx-v1" / "manifest.json").read_text("utf-8"))["assets"]:
        add("combat_fx_v1_" + a["id"], f"Бой: {FX.get(a['id'], a['id'])} · лента, кадров {a['frames']}", "Эффекты", "effects",
            ASSETS / "combat-fx-v1" / a["file"], a["cellHeight"] / 96 * 100)
    for a in json.loads((ASSETS / "skill-fx-v1" / "manifest.json").read_text("utf-8"))["assets"]:
        add("skill_fx_v1_" + a["id"], f"Умение: {skill_picture(a['id'])} · лента, кадров {a['frames']}", "Эффекты", "effects",
            ASSETS / "skill-fx-v1" / a["file"], a["cellHeight"] / 96 * 100)
    for file in sorted((ASSETS / "rain-sprites-v1").glob("*.png")):
        add("rain_v1_" + file.stem.replace("-", "_"), "Дождь: " + FX.get(file.stem, file.stem), "Эффекты", "effects", file, 40)
    for file in sorted((ASSETS / "planetki" / "terrain" / "base").glob("*.png")):
        add("planetki_ground_" + file.stem, "Почва: " + GROUND.get(file.stem, file.stem), "Почвы", "tiles", file, 100, folder="planetki-terrain")

    # The pictures ticked on the materials page: icons, logs, ores, trees, plants.
    page = (ENGINE / "docs" / "materials" / "index.html").read_text("utf-8")
    if re.search(r"^(<<<<<<<|>>>>>>>)", page, re.M):
        raise SystemExit("The materials page has an unresolved merge conflict.")
    # An icon's name is its material's: "icon_x"/"log_x" of a material, the drawing's description otherwise.
    names = {m[2]: m[1] for m in re.finditer(r'"name":"([^"]+)"[^{}]*?"icon":"([\w-]+)"', page)}
    nature = {"nature-expansion-v1", "nature-brush-v2"}  # Composer has these packs itself
    missing = []
    for line in page.splitlines():
        cells = [c.strip() for c in line.split("|")]
        if cells[0] != "[x]" or len(cells) < 7:
            continue
        name, world, file = cells[1], cells[4] == "мир", ENGINE.parent / cells[-1]
        if not file.exists():
            missing.append(cells[-1])
            continue
        if file.parent.name in nature or world and (file.parent.name, file.name) in taken:
            continue
        old = "Resurse" in file.parts
        kind, _, material = name.partition("_")
        named = next((names[k] for k in (f"ore_{material}", f"log_{material}", f"icon_{material}") if k in names), None)
        stands = {"tree": "Дерево", "vein": "Жила", "node": "Месторождение", "plant": "Растение", "bush": "Куст"}.get(kind)
        title = names.get(name) or (f"{stands}: {named.split(chr(58) + chr(32))[-1].lower()}" if stands and named else None) or (cells[5] if 0 < len(cells[5]) <= 60 else name)
        add("pic_" + name, title, "Материалы и предметы" if not world else "Деревья, жилы и растения",
            "trees" if name.startswith("tree_") else "bushes" if name.startswith("bush_") else "items", file,
            560 if name.startswith("tree_") else 120 if world else 45, folder="page-icons" if old else None)
    return out, missing


def main():
    out, missing = collect()
    target = composer_root() / "public" / "asset-packs" / "theend-game-v1"
    if not target.parent.is_dir():
        raise SystemExit(f"Asset Composer is not at {composer_root()}")
    want = {a["file"]: file.read_bytes() for file, a in out.values()}
    if len({f.lower() for f in want}) != len({str(file) for file, _ in out.values()}):
        raise SystemExit("Two different pictures would get one name.")
    assets = [dict(a, sha256=hashlib.sha256(want[a["file"]]).hexdigest()) for _, a in out.values()]
    want["manifest.json"] = (json.dumps({"schemaVersion": 1, "id": "theend-game-v1", "name": "THE END · Спрайты игры",
                                         "assets": assets}, ensure_ascii=False, indent=1) + "\n").encode()
    stale = [f for f, b in want.items() if not (target / f).is_file() or (target / f).read_bytes().replace(b"\r\n", b"\n" if f.endswith(".json") else b"\r\n") != b]
    extra = [p for p in target.rglob("*") if p.is_file() and p.relative_to(target).as_posix() not in want]
    sections = {}
    for a in assets:
        sections[a["section"]] = sections.get(a["section"], 0) + 1
    print(f"{len(assets)} sprites, {sum(map(len, want.values())) / 1e6:.1f} MB; to write {len(stale)}, no longer used {len(extra)}")
    print(sections)
    for m in missing:
        print("ticked on the page but not on disk:", m)
    for p in extra:
        print("not used any more, left in place:", p)
    if "--check" in sys.argv:
        raise SystemExit(1 if stale else 0)
    for f in stale:
        (target / f).parent.mkdir(parents=True, exist_ok=True)
        (target / f).write_bytes(want[f])


if __name__ == "__main__":
    main()
