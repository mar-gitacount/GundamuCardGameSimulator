import json
import pathlib
import re

cards = json.loads(pathlib.Path(r"d:\game\My project\Temp_scrape_cards.json").read_text(encoding="utf-8"))
root = pathlib.Path(r"d:\game\My project\Assets\Resources\Data\Cards")
assets = {}
for p in root.glob("*.asset"):
    t = p.read_text(encoding="utf-8", errors="replace")
    m = re.search(r"gcgOfficialId: ([^\r\n]+)", t)
    if not m:
        continue
    oid = m.group(1).strip().strip('"')
    nu = "notUsedOnline: 1" in t
    assets[oid] = (str(p), nu)

remain = []
for c in cards:
    info = assets.get(c["id"])
    if info is None:
        remain.append({"card": c, "path": None})
    elif info[1]:
        remain.append({"card": c, "path": info[0]})

out = pathlib.Path(r"d:\game\My project\Temp_remain.json")
out.write_text(json.dumps(remain, ensure_ascii=False, indent=2), encoding="utf-8")
print("REMAIN", len(remain))
for item in remain:
    c = item["card"]
    print("====")
    print(c["id"], c["type"], c["name"])
    print(c["effect"])
