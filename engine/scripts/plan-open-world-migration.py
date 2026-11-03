"""Create a reviewable migration proposal, never a playable world or content rewrite.

Only exact legacy links are used. No invented coordinates, interiors or collisions.
"""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parents[2]
source = root / "apps/backend/data/theend_content.local.json"
source_bytes = source.read_bytes()
content = json.loads(source_bytes.decode("utf-8-sig"))
while isinstance(content, dict) and isinstance(content.get("content"), dict):
    content = content["content"]
zones = content.get("worldMap", {}).get("zones", [])
zone_ids = {zone["id"] for zone in zones}
settlements, locations, issues = [], [], []

for city in content.get("cities", []):
    matches = []
    for zone in zones:
        if zone.get("type") != "city":
            continue
        reasons = []
        if city.get("worldZoneId") == zone["id"]:
            reasons.append("city.worldZoneId")
        if zone["id"] == city["id"]:
            reasons.append("zone.id")
        reasons += [f"zone.{field}" for field in ("cityId", "targetScene") if zone.get(field) == city["id"]]
        if reasons:
            matches.append({"zoneId": zone["id"], "evidence": reasons})
    local_issues = []
    if city.get("worldZoneId") and city["worldZoneId"] not in zone_ids:
        local_issues.append("declared-world-zone-missing")
    if len(matches) != 1:
        local_issues.append("no-exact-world-zone" if not matches else "ambiguous-world-zone")
    places = [{"legacyPath": f"content.cities/{city['id']}/locations/{place['id']}", "legacyId": place["id"],
               "name": place.get("name"), "legacyType": place.get("type"), "newKind": "place-definition",
               "placement": None, "interiorSpaceId": None, "portalIds": [],
               "requiresAuthoring": ["classify-outdoor-place-or-building", "place-in-settlement", "choose-visual-and-collision",
                                     "define-interior-and-paired-portals-if-needed"]} for place in city.get("locations", [])]
    settlements.append({"legacyId": city["id"], "name": city.get("name"), "newKind": "settlement-definition",
                        "spaceId": "world-main", "worldZoneCandidates": matches, "placement": None,
                        "legacyWorldZoneId": city.get("worldZoneId"), "issues": local_issues, "places": places})
    issues += [{"owner": city["id"], "code": issue} for issue in local_issues]

for location in content.get("locations", []):
    matches = [{"zoneId": zone["id"], "evidence": ["linkedLocationId-or-linkedLocation"]} for zone in zones
               if (zone.get("linkedLocationId") or zone.get("linkedLocation")) == location["id"]]
    local_issues = [] if len(matches) == 1 else ["no-exact-world-zone" if not matches else "ambiguous-world-zone"]
    locations.append({"legacyId": location["id"], "name": location.get("name"), "legacySubtype": location.get("subtype"),
                      "newKind": "location-definition", "spatialRole": "requires-author-review", "placement": None,
                      "worldZoneCandidates": matches, "issues": local_issues,
                      "stateKeys": [variant.get("stateKey") for variant in location.get("stateVariants", [])],
                      "areas": [{"legacyId": area["id"], "name": area.get("name"), "placement": None,
                                 "requiresAuthoring": ["classify-space-and-place", "preserve-content-references-and-state-visibility"]}
                                for area in location.get("areas", [])]})
    issues += [{"owner": location["id"], "code": issue} for issue in local_issues]

proposal = {"schemaVersion": 1, "kind": "theend.open-world-migration-proposal", "status": "analysis-only",
            "source": {"file": source.relative_to(root).as_posix(), "sha256": hashlib.sha256(source_bytes).hexdigest()},
            "policy": {"exteriors": "one-continuous-space", "allowedLoadingBoundaries": ["building-interior", "cave-interior", "dungeon-interior"],
                       "automaticPlacement": False, "automaticInteriorCreation": False, "automaticIdAliasMerge": False},
            "counts": {"settlements": len(settlements), "cityPlaces": sum(len(city["places"]) for city in settlements),
                       "locations": len(locations), "locationAreas": sum(len(location["areas"]) for location in locations),
                       "worldZones": len(zones)},
            "settlements": settlements, "locations": locations, "issues": issues,
            "outdoorZones": [{"legacyId": zone["id"], "legacyType": zone.get("type"), "newKind": "world-area-definition",
                              "spaceId": "world-main", "legacyGeometryRetainedInSource": True,
                              "placementTransform": None, "automaticSceneTransition": False} for zone in zones]}
output = root / "engine/docs/open-world-migration-proposal.json"
output.write_text(json.dumps(proposal, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print(json.dumps({"output": str(output), "counts": proposal["counts"], "issues": issues}, ensure_ascii=True))
