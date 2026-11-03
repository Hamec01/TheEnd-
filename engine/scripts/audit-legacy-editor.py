"""Reproducible read-only index of old editor source and content structure.

This is evidence for manual review, not a claim that every feature works.
No content values, credentials or environment files are exported.
"""
import hashlib
import json
from pathlib import Path
import re

root = Path(__file__).resolve().parents[2]
frontend = root / "apps/frontend/src"
paths = set((frontend / "admin").rglob("*.tsx")) | set((frontend / "admin").rglob("*.ts"))
for folder in ("services/content", "services/professions", "services/mining", "worldmap"):
    paths.update((frontend / folder).glob("*.ts"))
paths.update((frontend / "services").glob("*.ts"))
paths.update((frontend / "types").rglob("*.ts"))
paths.update((root / "apps/backend/src/content").glob("*.ts"))
paths.update((root / "apps/backend/src/worldsim").rglob("*.ts"))
for name in ("BattleMapEditor.tsx", "CityMapCanvas.tsx", "WorldMapCanvas.tsx", "WorldMapScreen.tsx", "ZoneEditorPanel.tsx"):
    paths.update(frontend.rglob(name))
files = []
for path in sorted(paths):
    raw = path.read_bytes()
    text = raw.decode("utf-8-sig")
    lines = text.splitlines()
    files.append({"path": path.relative_to(root).as_posix(), "sha256": hashlib.sha256(raw).hexdigest(), "lines": len(lines),
                  "imports": sorted(set(re.findall(r"\bfrom\s+['\"]([^'\"]+)['\"]", text))),
                  "functions": [{"name": match.group(1), "line": index + 1} for index, line in enumerate(lines)
                                if (match := re.search(r"\bfunction\s+(\w+)\s*[(<]", line))],
                  "persistenceCalls": sorted(set(re.findall(r"\b((?:save|load|import|export|create|update|delete|replace|get)[A-Z]\w*)\s*\(", text))),
                  "browserStorage": sorted(set(re.findall(r"(?:localStorage|sessionStorage)\.\w+", text))),
                  "literalHeadings": re.findall(r"<h[1-6][^>]*>([^<{]+)</h[1-6]>", text),
                  "reviewMarkers": [{"line": index + 1, "text": line.strip()[:240]} for index, line in enumerate(lines)
                                    if re.search(r"\bTODO\b|\bFIXME\b|coming soon|заглушк|в разработке|пока не реализован", line, re.I)]})
raw_content = (root / "apps/backend/data/theend_content.local.json").read_bytes()
envelope = json.loads(raw_content.decode("utf-8-sig"))
content = envelope.get("content", envelope)
collections = {}
for key, value in content.items():
    if isinstance(value, list):
        records = [entry for entry in value if isinstance(entry, dict)]
        collections[key] = {"count": len(value), "observedFields": sorted({field for entry in records for field in entry}),
                            "duplicateIds": len([entry["id"] for entry in records if "id" in entry]) - len({entry["id"] for entry in records if "id" in entry})}
world = content.get("worldMap", {})
world_sim = content.get("worldSim", {})
inventory = {"schemaVersion": 1, "notice": "Static inventory; browser/API/runtime verification is tracked separately in LEGACY_EDITOR_AUDIT.ru.md.",
             "contentSource": "apps/backend/data/theend_content.local.json", "contentSha256": hashlib.sha256(raw_content).hexdigest(),
             "collections": collections, "worldMap": {key: len(value) for key, value in world.items() if isinstance(value, list)},
             "regionCells": sum(len(entry.get("cells", [])) for entry in world.get("regions", [])),
             "worldSimulation": {key: len(value) for key, value in world_sim.items() if isinstance(value, list)},
             "npcMapBindings": sum(len(entry.get("mapBindings", [])) for entry in content.get("npcs", [])),
             "sourceFiles": files}
browser_evidence = root / "engine/output/admin-audit/browser-states.json"
if browser_evidence.is_file():
    states = json.loads(browser_evidence.read_text(encoding="utf-8"))
    routes = sorted(key for key in states if "#" not in key)
    declared_routes = sorted(set(re.findall(r"['\"](/admin(?:/[a-z-]+)?)['\"]", (frontend / "admin/AdminApp.tsx").read_text(encoding="utf-8"))))
    inventory["browserCoverage"] = {
        "notice": "Read-only UI walkthrough; does not certify persistence or runtime behavior.",
        "routes": routes, "states": sorted(states), "stateCount": len(states),
        "missingDeclaredRoutes": sorted(set(declared_routes) - set(routes)),
        "withoutLoadedHeading": [key for key in routes if not re.search(r"heading .*Value: 1", states[key])],
        "evidenceFile": browser_evidence.relative_to(root).as_posix(),
        "evidenceSha256": hashlib.sha256(browser_evidence.read_bytes()).hexdigest(),
    }
output = root / "engine/docs/legacy-editor-inventory.json"
output.parent.mkdir(parents=True, exist_ok=True)
output.write_text(json.dumps(inventory, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print(json.dumps({"files": len(files), "lines": sum(entry["lines"] for entry in files), "collections": {key: value["count"] for key, value in collections.items()},
                  "worldMap": inventory["worldMap"], "npcMapBindings": inventory["npcMapBindings"], "worldSimulation": inventory["worldSimulation"], "output": str(output)}, ensure_ascii=False))
