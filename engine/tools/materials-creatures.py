"""Refresh the embedded bestiary from the author's lore and existing asset packs."""
from pathlib import Path
from zipfile import ZipFile
import json
import re
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
HTML = ROOT / "engine/docs/materials/index.html"
ASSETS = ROOT / "engine/assets"
GROUPS = {
    "peoples": "Народы мира",
    "domestic": "Домашние животные",
    "mounts": "Лошади и вьючные",
    "wild": "Дикие звери",
    "reptiles": "Пресмыкающиеся и членистоногие",
    "air": "Крылатые и воздушные",
    "water": "Водные и болотные",
    "magic": "Магические звери и духи",
    "underground": "Горные и подземные",
    "undead": "Нежить и проклятые",
    "demons": "Демоны",
    "constructs": "Создания мастеров",
}
SOURCES = {
    "project": {"name": "Чиби и персонажи игры", "path": "../../art-reviews/chibi-mounted/NEXT_STAGE.md"},
    "brombli": {"name": "Заметки Бромбли — Существа", "path": "../../../Lore/Заметки Бромбли _ Существа.docx"},
    "werewolves": {"name": "Оборотни", "path": "../../../Lore/Оборотни.docx"},
    "vampires": {"name": "Вампиризм", "path": "../../../Lore/Вампиризм.docx"},
    "quest": {"name": "Квест Лорика", "path": "../quests/quests.md"},
}
NS = {"w": "http://schemas.openxmlformats.org/wordprocessingml/2006/main"}
with ZipFile(ROOT / "Lore/Заметки Бромбли _ Существа.docx") as archive:
    tree = ET.fromstring(archive.read("word/document.xml"))
lines = [
    "".join(t.text or "" for t in p.findall(".//w:t", NS)).strip()
    for p in tree.findall(".//w:body/w:p", NS)
]
lines = [line for line in lines if line]
creatures = []
by_name = {}


def add(key, name, group, description, regions=(), sources=(), note=""):
    row = dict(id=key, name=name, group=group, description=description,
               regions=list(regions), sources=list(sources), forms=[])
    if note:
        row["note"] = note
    creatures.append(row)
    by_name[name] = row
    return row


def regions(text):
    places = {
        "Айлас’сил": ["Айлас'сил", "Айлас’сил"],
        "Тел’фарен": ["Тел'фарен", "Тел’фарен"],
        "Илар’аэн": ["Илар'аэн", "Илар’аэн"],
        "Мирил’нуар": ["Мирил'нуар", "Мирил’нуар"],
        "Терамор": ["Терамор"],
        "Край огненных теней": ["Краю огненных теней", "Краю Огненных Теней", "Край Огненных Теней"],
        "Элеандор": ["Элеандор"],
    }
    found = [name for name, spellings in places.items() if any(s.casefold() in text.casefold() for s in spellings)]
    if any(w in text.casefold() for w in ["морях и океанах", "океанов", "вокруг всех земель", "над всеми землями"]):
        found.append("Разные земли")
    return found


race_starts = [0, 5, 9, 14, 17, 20]
for i, start in enumerate(race_starts):
    end = race_starts[i + 1] if i + 1 < len(race_starts) else 23
    text = "\n".join(lines[start + 1:end])
    add("brombli_people_" + str(i + 1), lines[start], "peoples", text, regions(text), ["brombli"])

classifications = {
    "reptiles": "Огненные Змеи",
    "mounts": "Странники Белого Тумана|Золотые Дюны|Зеленогривы|Солнечные Бегуны|Горные Титаны",
    "air": "Пламенные Драконы|Грозовые Серпантины|Силверни|Айлвар|Громадрилы|Фламео|Ветроносы|Небесные Киты|Золотые Фениксы|Кровавые Вороны|Волчеры",
    "water": "Водяные Странники|Тенери|Раджари|Сияющие Медузы|Болотные Твари|Глубинные Кракены",
    "magic": "Лунные Рыси|Туманные Олени|Ориндари|Фейрфоксы|Лунные Серены|Лунные Странники|Лесные Провидцы|Хрустальные Олени|Ледяношкур",
    "underground": "Тени Скитальцы|Нерофанты|Скалоборцы|Кристальные Крабы|Сталехищники|Подземные Колоссы|Глыбоглаз",
    "wild": "Песчаные Пантеры|Скалистые Гончие",
    "undead": "Теневые Крипты|Костяные Стражи|Теневые Ловцы|Мертвые Великаны",
    "demons": "Жар-Бесы",
    "constructs": "Железные Колоссы",
}
group_by_name = {name: group for group, names in classifications.items() for name in names.split("|")}
entries = []
i = 23
while i < len(lines):
    line = lines[i]
    if ":" in line:
        name, description = line.split(":", 1)
    else:
        name, description = line, lines[i + 1].removeprefix("Описание:").strip()
        i += 1
    entries.append((name.strip(), description.strip()))
    i += 1
for name, text in entries:
    if name not in group_by_name:
        raise ValueError("Unclassified creature " + name)
    if name in by_name:
        row = by_name[name]
        row["description"] += "\n\n" + text
        row["regions"] = list(dict.fromkeys(row["regions"] + regions(text)))
        row["note"] = "В книге два описания Зеленогривов. Упомянуты леса Илар’аэн и поля Мирил’нуар. Они сохранены вместе, без выбора одного места."
        continue
    add("brombli_" + str(len(creatures) + 1), name, group_by_name[name], text, regions(text), ["brombli"])


def read_pack(pack):
    return json.loads((ASSETS / pack / "manifest.json").read_text("utf-8-sig"))


def attach(row, pack, species, motions):
    candidates = []
    for motion in motions:
        files = motion.get("directions", {})
        if not isinstance(files, dict):
            continue
        if all(isinstance(files.get(view), str) and (ASSETS / pack / files[view]).is_file() for view in ["right", "left"]):
            candidates.append(motion)
    actual = sorted(set(a["action"] for a in candidates))
    expected = species.get("plannedActions", species.get("actions", actual))
    form = dict(id=species["id"], name=species["name"], pack=pack, actions=actual,
                missing=[a for a in expected if a not in actual],
                manifest="../../assets/" + pack + "/manifest.json")
    first = next((a for a in candidates if a["action"] == "idle"), candidates[0] if candidates else None)
    if first:
        form["thumbnail"] = dict(path="../../assets/" + pack + "/" + first["directions"]["right"],
                                 frames=first["frames"], width=first["frameWidth"], height=first["frameHeight"])
    row["forms"].append(form)
    return form


for pack, group in [
    ("chibi-farm-v1", "domestic"),
    ("chibi-beasts-v1", "wild"),
    ("chibi-desert-beasts-v1", "reptiles"),
]:
    data = read_pack(pack)
    for species in data["species"]:
        text = "Разновидность из готового набора игры."
        measurements = []
        for field, label in [("heightMetres", "Высота"), ("lengthMetres", "Длина")]:
            if field in species:
                measurements.append(label + " " + str(species[field]).replace(".", ",") + " м")
        if measurements:
            text += " " + ". ".join(measurements) + "."
        row = add(species["id"], species["name"], group, text, ["Тел’фарен"] if "desert" in pack else [])
        attach(row, pack, species, [a for a in data["animations"] if a.get("beast") == species["id"]])

wolves = read_pack("chibi-wolves-v1")
for color, name in [("grey", "Серый волк"), ("black", "Чёрный волк"), ("white", "Белый волк")]:
    row = add("wolf_" + color, name, "wild", "Разновидность волка из готового набора чиби.")
    attach(row, "chibi-wolves-v1", {"id": row["id"], "name": name, "actions": wolves["actions"]},
           [a for a in wolves["animations"] if a["color"] == color])

horses = read_pack("horse-strips-v1")
horse_lore = {
    "horse_dune": "Золотые Дюны", "horse_greenmane": "Зеленогривы",
    "horse_sunrunner": "Солнечные Бегуны", "horse_titan": "Горные Титаны",
    "horse_whitemist": "Странники Белого Тумана",
}
common = add("horse_common", "Обычная лошадь", "mounts",
             "Гнедая, вороная, серая и рыжая масти. Сбруя, вьюки и три уровня брони показаны как варианты одной лошади.")
for species in horses["species"]:
    key = species["id"]
    if key in horse_lore:
        row = by_name[horse_lore[key]]
    elif key == "horse_steppe":
        row = add(key, species["name"], "mounts", "Лёгкое сложение. Готовая порода из конского набора игры.")
    elif key == "donkey_grey":
        row = add(key, species["name"], "mounts", "Осёл из готового набора. Показан с вьюками.")
    elif key.startswith("foal_"):
        row = add(key, species["name"], "mounts", "Детёныш лошади. В пакете отмечен как неездовой.")
    else:
        row = common
    attach(row, "horse-strips-v1", species, [a for a in horses["animations"] if a.get("beast") == key])

add("werewolves", "Оборотни", "undead",
    "Потомки Калидора Серого Шепота. Превращаются в звериную форму, полнолуние усиливает звериную природу. Происхождение и законы родов описаны отдельно.",
    sources=["werewolves"], note="Сгруппированы с проклятыми существами для справочника. Это не утверждение, что оборотни являются нежитью.")
add("vampires", "Вампиры", "undead",
    "Существа, связанные с магией крови. История происхождения и противостояния с паладинами описана в отдельном тексте.",
    sources=["vampires"])
row = add("milesana_skeleton", "Скелет Милесаны", "undead",
          "Милесана из квеста Лорика. При входе героя сидит у тела мага и будто плачет. Дважды воскресает. После первого поражения отдельно атакует одна рука, после второго обе. Безрукий скелет может пинаться. Третья смерть окончательная.",
          ["Тел’фарен"], ["quest"])
lorik = read_pack("lorik-skeleton-v1")
for a in lorik["animations"]:
    if a["id"] == "skeleton_mourn":
        row["forms"] = [dict(id="lorik_skeleton_composer_v1", name="Скелет и две самостоятельные руки",
                            pack="lorik-skeleton-v1", actions=[a["id"] for a in lorik["animations"]], missing=[],
                            manifest="../../assets/lorik-skeleton-v1/manifest.json",
                            thumbnail=dict(path="../../assets/lorik-skeleton-v1/" + a["files"]["right"]["file"],
                                           frames=a["frames"], width=a["frameWidth"], height=a["frameHeight"]))]
row["note"] = "Нативные движения готовы в Composer. Подключение этих лент к игре ещё не подтверждено."

portrait = ROOT / "engine/art-reviews/telfaren-redrock-prototype/native/chibi/redrock-chibi-scale.png"
if portrait.is_file():
    row = add("humans", "Люди", "peoples",
              "Герои и жители. Внешность, возраст и экипировка собираются из модулей в Asset Composer.",
              sources=["project"])
    row["forms"] = [dict(id="chibi_token_v1", name="Модульная база чиби", pack="chibi_token_v1",
                        actions=[], missing=[], base=True,
                        manifest="../../art-reviews/chibi-mounted/asset-composer-project.json",
                        thumbnail=dict(path="../../art-reviews/telfaren-redrock-prototype/native/chibi/redrock-chibi-scale.png",
                                       frames=1, width=512, height=512))]

for row in creatures:
    row["art"] = "partial" if any(f["missing"] for f in row["forms"]) else "files" if row["forms"] else "unlinked"
    row["regions"] = list(dict.fromkeys(row["regions"]))
data = dict(schemaVersion=1, groups=GROUPS, sources=SOURCES, creatures=creatures)
text = HTML.read_text("utf-8")
existing = re.search(r'<script type="application/json" id="creatures-data">([\s\S]*?)</script>', text)
if existing:
    old = json.loads(existing[1])
    notes = {c["id"]: c.get("editorNote") for c in old["creatures"]}
    for c in creatures:
        if notes.get(c["id"]):
            c["editorNote"] = notes[c["id"]]
payload = json.dumps(data, ensure_ascii=False, indent=2).replace("</", "<\/")
block = '<script type="application/json" id="creatures-data">\n' + payload + '\n</script>'
if existing:
    text = text[:existing.start()] + block + text[existing.end():]
else:
    marker = "<script>\nconst C=JSON.parse"
    if marker not in text:
        raise ValueError("Missing HTML insertion point")
    text = text.replace(marker, block + "\n" + marker, 1)
HTML.write_text(text, "utf-8")
print(f"{len(creatures)} cards, {len(GROUPS)} sections")
print(json.dumps({label: sum(c["group"] == group for c in creatures) for group, label in GROUPS.items()}, ensure_ascii=False))
