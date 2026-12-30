"""Generate monumental Abyss Tower (base + shaft + walkable summit) and Artalon/Telfaren landmarks in 2K."""
import sys
from pathlib import Path

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
from gen_image_api import generate_image

ROOT = Path(r"C:\theend\engine\art-reviews\telfaren-landmarks")
SRC = ROOT / "sources"
SRC.mkdir(parents=True, exist_ok=True)

STYLE = (
    "Hand-painted dark-fantasy 2D RPG game building sprite for THE END (elevated 3/4 top-down RPG map camera, "
    "warm upper-left sunlight, rich painterly stone/metal brushwork, crisp dark outlines, matching gritty medieval fantasy RPG style). "
    "NO characters, NO people, NO text, NO UI, NO ground tile square, NO cast shadow outside the base. "
    "SOLID FLAT BRIGHT MAGENTA (#FF00FF) background everywhere around the building."
)

JOBS = [
    # 1. ABYSS TOWER — 3 modular parts so the player never sees the roof from the ground, and can walk on the circular summit!
    (
        "abyss_tower_base", "3:4", "2K",
        STYLE + " COLOSSAL BLACK BYZANTINE OBSIDIAN TOWER BASE (abyss_tower_base, lower 26m of a towering skyscraper-like dark fortress — NO ROOF VISIBLE, the massive circular black tower shaft rises straight up to the top edge of the frame so the player on the ground cannot see the top!). "
        "Architecture: ancient dark Byzantine style made of black volcanic obsidian and dark basalt blocks, monumental recessed blind Byzantine arches, heavy vertical ribbed buttresses, NO WINDOWS AT ALL. "
        "Covered in dense weathered incomprehensible ancient eldritch runes and cryptic carved inscriptions etched into the black stone. "
        "At the bottom front center: ONE SINGLE ominous tall narrow Byzantine arched dark portal entrance with worn black stone steps leading into pitch-black darkness. "
        "Near the rocky foundation base: a jagged dark fissure emitting a subtle eerie deep-violet/purple cold glow (oppressive, dread-inducing). "
        "Keep generous magenta margins on left, right, and bottom; the massive cylindrical tower body rises straight toward the top."
    ),
    (
        "abyss_tower_shaft", "3:4", "2K",
        STYLE + " REPEATABLE MIDDLE SHAFT DRUM of the colossal Black Byzantine Obsidian Tower (abyss_tower_shaft, matching abyss_tower_base): "
        "massive cylindrical black obsidian masonry drum with vertical Byzantine blind arches, heavy carved pilasters, and bands of incomprehensible ancient carved runes and cryptic inscriptions, NO windows, NO doors, NO roof. "
        "Clean straight vertical silhouette with magenta margins on left and right, designed to stack vertically above the tower base."
    ),
    (
        "abyss_tower_summit", "1:1", "2K",
        STYLE + " WALKABLE CIRCULAR SUMMIT PLATFORM OF THE BLACK BYZANTINE ABYSS TOWER (abyss_tower_summit, top-down elevated 3/4 RPG playable arena view — inspired by a dark Sauron-style broken obsidian tower crown!). "
        "A WIDE, FLAT, OPEN WALKABLE CIRCULAR BLACK OBSIDIAN TERRACE (18m diameter) where the player can freely walk around and fight! "
        "The flat dark volcanic stone floor is inlaid with a huge weathered concentric circle of incomprehensible ancient carved runes and cryptic inscriptions (faint cold pale-violet shimmer in cracks, NOT blinding). "
        "Around the circular outer rim: dramatic jagged broken black Byzantine battlements, carved horned obsidian crown-spires (partially shattered/broken at the top), and ribbed stone parapets framing the open circular platform. "
        "Near the upper-left inner edge of the platform: ONE small dark stone stairwell entrance/exit opening with descending steps where the player emerges from inside the tower. "
        "Generous 12% empty SOLID BRIGHT MAGENTA (#FF00FF) margin on all 4 sides around the circular tower crown."
    ),

    # 2. KNOWLEDGE TOWER (base + walkable circular observatory summit)
    (
        "knowledge_tower_base", "3:4", "2K",
        STYLE + " MONUMENTAL SLENDER LIGHT SANDSTONE & ALABASTER MAGE ACADEMY TOWER BASE (knowledge_tower_base, lower section — rises tall toward top edge without showing roof): "
        "tall graceful pale cream-sandstone and carved alabaster cylindrical tower with slender arched colonnade, fine bronze astrolabe trim, tall arched entrance steps at bottom center, delicate desert scholar motifs. "
        "Generous magenta margins on left, right, and bottom."
    ),
    (
        "knowledge_tower_summit", "1:1", "2K",
        STYLE + " WALKABLE CIRCULAR OBSERVATORY SUMMIT OF THE KNOWLEDGE TOWER (knowledge_tower_summit, elevated 3/4 playable platform): "
        "wide open circular pale sandstone and inlaid bronze-ring terrace where the player can walk around, ringed by graceful slender alabaster arches and low carved stone balustrade, one small stairwell opening near edge, faint wind-blown golden sand wisps around outer rim. "
        "Generous 12% magenta margin on all 4 sides."
    ),

    # 3. ARTALON & TELFAREN MONUMENTAL CITY LANDMARKS
    (
        "gildenfort_palace", "4:3", "2K",
        STYLE + " MONUMENTAL PALACE OF THE CROWN OF ARTALON IN GILDENFORT (gildenfort_palace, 34x26m grand desert imperial fortress-palace): "
        "strict imposing polished golden-sandstone and bronze architecture, wide grand stone staircase leading to a tall bronze-framed portal, flanked by stoic carved stone statues of faceless Artalon warriors, tall crimson-red banners hanging down the facade, flat terraced roofs and crenellated upper parapet. "
        "Complete building with 12% magenta margin on all 4 sides."
    ),
    (
        "gildenfort_gate", "4:3", "2K",
        STYLE + " GRAND CITY GATEHOUSE OF GILDENFORT (gildenfort_gate, 16x13m): "
        "polished golden-sandstone fortified twin-tower gatehouse reinforced with bronze plates, wide arched city gate passage, above the arch a prominent carved bronze emblem of a BLACK SWORD PIERCING A GOLDEN SUN, long crimson-red banners draped on both towers. "
        "Complete building with 12% magenta margin on all 4 sides."
    ),
    (
        "drakkenholm_forge", "4:3", "2K",
        STYLE + " GREAT FORGE CITADEL OF DRAKKENHOLM (drakkenholm_forge, 26x20m dwarven-built Artalon industrial foundry): "
        "massive blackened volcanic stone and riveted dark iron forge-fortress with towering soot-stained chimneys, heavy iron girders, wide arched foundry entrance glowing with fierce molten orange-amber furnace light inside, carved crossed hammer-and-sword insignia above the arch. "
        "Complete building with 12% magenta margin on all 4 sides."
    ),
    (
        "drakkenholm_gate", "4:3", "2K",
        STYLE + " FORTRESS GATEHOUSE OF DRAKKENHOLM (drakkenholm_gate, 18x14m): "
        "imposing heavy black stone and dark riveted iron dwarven-built fortress gate, heavy iron portcullis archway, carved iron emblem of crossed hammer and sword over the gate, soot-weathered angular bastions. "
        "Complete building with 12% magenta margin on all 4 sides."
    ),
    (
        "harrowdell_lighthouse", "3:4", "2K",
        STYLE + " COASTAL PORT LIGHTHOUSE OF HARROWDELL (harrowdell_lighthouse, 9x22m): "
        "tall weathered whitewashed coastal stone lighthouse tower with pale timber upper gallery, iron beacon brazier cage at the top, stout stone keeper's base with wooden door and coiled ropes. "
        "Complete building with 12% magenta margin on all 4 sides."
    ),
]

for key, aspect, size, prompt in JOBS:
    out = SRC / f"{key}.png"
    if out.exists():
        print(f"SKIP existing {out.name}")
        continue
    generate_image(prompt=prompt, out_path=out, aspect_ratio=aspect, image_size=size)

print("ALL 10 MONUMENTAL LANDMARK SHEETS GENERATED!")
