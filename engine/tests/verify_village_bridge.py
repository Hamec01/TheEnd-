"""Integration checks against the local C# service; no legacy content writes."""
import copy
import json
import urllib.error
import urllib.request
import time
import math

BASE = "http://127.0.0.1:5387/api/editor/village/"
sessions = []
checks = 0


def request(path, body=None, status=200):
    data = None if body is None else json.dumps(body).encode("utf-8")
    req = urllib.request.Request(BASE + path, data=data, headers={"Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(req, timeout=10) as response:
            actual, raw = response.status, response.read()
    except urllib.error.HTTPError as error:
        actual, raw = error.code, error.read()
    assert actual == status, (path, actual, raw[:300])
    result = json.loads(raw) if raw else None
    if path in ("play", "load") and actual == 200:
        sessions.append(result["id"])
    return result


def check(value, label):
    global checks
    assert value, label
    checks += 1
    print("PASS", label)


def step(session, **command):
    return request(session["id"] + "/step", {"paused": True, "aim": {"x": 20, "z": 20}, **command})


def checkpoint_at(session, x, z):
    save = request(session["id"] + "/save", {})
    save["state"]["player"] = {"x": x, "z": z}
    return request("load", save)


try:
    project = request("template")
    check(request("validate", project)["valid"], "template validates")
    bad = copy.deepcopy(project)
    bad["objects"] = [o for o in bad["objects"] if o["kind"] != "well"]
    check(request("validate", bad)["playIssues"], "unfinished map remains exportable with readiness issue")
    request("play", bad, 400)
    check(True, "missing assigned quest object prevents play")
    blank = request("new", {"name": "Author test", "width": 64, "depth": 48, "ground": "sand"})
    check(not blank["objects"] and blank["width"] == 64 and len(blank["terrain"]) == 64 * 48, "new map has requested dimensions ground and no mandatory objects")
    empty = request("play", blank)
    saved = request(empty["id"] + "/save", {})
    check(request("load", saved)["project"]["name"] == "Author test", "empty authored map plays saves and loads")
    project["spawn"] = {"x": 11, "z": 9}
    game = request("play", project)
    game = step(game, action="quest", targetId="elder")
    check(game["state"]["quest"] == "accepted", "quest accepted in C# session")
    game = step(game, action="well", targetId="well")
    check(game["state"]["quest"] == "accepted", "remote interaction rejected")
    game = checkpoint_at(game, 18, 10)
    game = step(game, action="well", targetId="well")
    check(game["state"]["quest"] == "found", "loaded checkpoint finds sword")
    game = checkpoint_at(game, 11, 9)
    game = step(game, action="quest", targetId="elder")
    game = step(game, action="quest", targetId="elder")
    check(game["state"]["quest"] == "completed" and game["state"]["gold"] == 50, "reward exactly once across save/load")
    game = checkpoint_at(game, 35, 24)
    game = step(game, action="mine", targetId="mine")
    check(game["state"]["ore"] == 1 and game["state"]["mineRemaining"] == 11, "mining updates inventory and deposit")
    saved = request(game["id"] + "/save", {})
    saved["state"]["gold"] = -1
    request("load", saved, 400)
    check(True, "corrupt player state rejected")
    game = checkpoint_at(game, 11, 19)
    game = step(game, action="buy", targetId="smith")
    check(game["state"]["gold"] == 45 and game["state"]["potions"] == 2, "shop updates persisted state")
    weapon = next(w for w in request("weapons") if w["id"] == "iron_sword")
    saved = request(game["id"] + "/save", {})
    saved["state"]["gold"] = 300
    saved["state"]["ore"] = 3
    game = request("load", saved)
    game = step(game, action="buyWeapon", targetId="smith", itemId="iron_sword")
    check(game["state"]["gold"] == 300 - weapon["buyPrice"] and game["state"]["equippedWeaponId"] == "training_sword" and game["state"]["bag"] == [{"itemId": "iron_sword", "quantity": 1}], "weapon purchase places item in bag without equipping")
    game = step(game, action="forge", targetId="smith")
    check(game["state"]["ore"] == 0 and game["state"]["bag"][0]["quantity"] == 2 and game["state"]["equippedWeaponId"] == "training_sword", "crafting adds second sword without changing equipped item")
    game = step(game, action="equip", itemId="iron_sword")
    check(game["state"]["equippedWeaponId"] == "iron_sword" and {e["itemId"]: e["quantity"] for e in game["state"]["bag"]} == {"iron_sword": 1, "training_sword": 1}, "manual equip swaps exactly one owned item")
    game = request("load", request(game["id"] + "/save", {}))
    check(game["state"]["equippedWeaponId"] == "iron_sword" and len(game["state"]["bag"]) == 2, "bag and equipped item survive HTTP checkpoint reload")
    before = game["state"]["player"]
    game = step(game, x=1, z=1)
    check(game["state"]["player"] == before, "paused step does not move hero")
    game = step(game, action="moveTo", destination={"x": 12.2, "z": 20.1})
    for _ in range(6):
        time.sleep(.1)
        game = request(game["id"] + "/step", {"paused": False, "aim": {"x": 20, "z": 20}})
    check(math.hypot(game["state"]["player"]["x"] - 12.2, game["state"]["player"]["z"] - 20.1) < .01 and game["state"]["orderKind"] == "idle", "mouse movement executes on server clock across HTTP steps")
    game = step(game, action="toggleCombat")
    check(game["state"]["mode"] == "combat", "combat toggle accepted over HTTP")
    game = step(game, action="attackTarget", targetId="enemy-1")
    check(game["state"]["orderKind"] == "attack" and game["state"]["orderTargetId"] == "enemy-1", "enemy command creates persistent attack order")
    game = step(game, action="cancelOrder")
    check(game["state"]["orderKind"] == "idle", "new cancellation clears persistent order")
    game = step(game, action="toggleCombat")
    game = step(game, action="interact", targetId="smith")
    for _ in range(6):
        time.sleep(.1)
        game = request(game["id"] + "/step", {"paused": False, "aim": {"x": 20, "z": 20}})
    check(game["state"]["interactionSerial"] == 1 and game["state"]["interactionObjectId"] == "smith", "approach produces one interaction event for UI")
    game = checkpoint_at(game, 23, 19)
    game = step(game, action="arena", targetId="guard", enemyCount=3, difficulty=2)
    check(game["state"]["arenaActive"] and len([e for e in game["state"]["enemies"] if e["arena"]]) == 3, "guard starts selected fight")
    request(game["id"] + "/save", {}, 400)
    check(True, "active fight cannot be exported as safe checkpoint")
    check(game["project"] == project, "gameplay preserves authored project")
    print(f"{checks} village HTTP checks passed")
finally:
    for session_id in sessions:
        request(session_id + "/close", {})
