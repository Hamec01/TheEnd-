import json
d = json.load(open(r"C:\theend\apps\backend\data\theend_content.local.json", encoding="utf-8"))
def walk(x, path=""):
    if isinstance(x, dict):
        if x.get("id") == "loc_school_of_life_aurelia_garden" or (
            any(k in str(x.get("name", "")).lower() for k in ("школа", "академ", "башня", "сад аурел", "храм", "цитадель"))
            and any(k in (str(x.get("name", "")) + " " + str(x.get("description", ""))).lower() for k in ("тел", "пустын", "оазис", "маг", "знан", "бездн", "огн", "песк"))
        ):
            print(f"=== {x.get('id')} | {x.get('name')} ({path}) ===")
            print((x.get("description") or "")[:700])
            print()
        for k, v in x.items():
            walk(v, f"{path}.{k}")
    elif isinstance(x, list):
        for i, v in enumerate(x):
            walk(v, f"{path}[{i}]")
walk(d)
