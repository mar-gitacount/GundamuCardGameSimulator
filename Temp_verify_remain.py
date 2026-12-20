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
    assets[oid] = p

bad = []
for c in cards:
    p = assets.get(c["id"])
    if p is None:
        continue
    t = p.read_text(encoding="utf-8")
    if "notUsedOnline: 1" in t:
        bad.append((c["id"], "notUsedOnline"))
        continue
    # card-level features then pilotIds
    if not re.search(r"(?m)^  features:(?: \[\]\n| \n(?:  - \{fileID:.*\n)+)  pilotIds:", t):
        # also features:\n  - guid
        if not re.search(r"(?m)^  features:\n(?:  - \{fileID:.*\n)+  pilotIds:", t) and "features: []\n  pilotIds:" not in t:
            bad.append((c["id"], "features/pilotIds"))
    if re.search(r"(?m)^  features: \[\]\n      featureIds:", t):
        bad.append((c["id"], "garbage features"))
print("bad", len(bad))
for x in bad[:30]:
    print(x)
