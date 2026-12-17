"""Vytvoří sadu požadavků JSON (jeden na řádek) z referenčních projektů verze 1.6.0
pro porovnání nativní knihovny kjcore s řízenou implementací.
Použití: python make_requests.py <výstup.jsonl>"""
import gzip, json, pathlib, sys

root = pathlib.Path(__file__).resolve().parents[1] / "Kj.Tests"
reqs = []
for name in ("ref", "draw"):
    for i, p in enumerate(json.load(gzip.open(root / f"{name}-1.6.0.json.gz", "rt", encoding="utf-8"))):
        p = {k: v for k, v in p.items() if k not in ("ac", "dc")}
        p["id"] = f"P{name}{i}"
        for j, it in enumerate(p.get("items", [])):
            it.setdefault("id", f"I{i}_{j}")        # pevná id kvůli porovnatelnosti výstupu
        reqs.append({"cmd": "evaluate", "project": p})
        for page in ("AC", "DC"):
            reqs.append({"cmd": "schematic", "project": p, "page": page})
        reqs.append({"cmd": "bom_csv", "project": p})
        reqs.append({"cmd": "properties", "project": p, "item_id": p["items"][0]["id"]} if p.get("items") else {"cmd": "properties", "project": p})
for q in ("LTE", "A2C", "PRO ECO", "jistič 16", ""):
    reqs.append({"cmd": "portal_search", "query": q, "limit": 50})
reqs += [{"cmd": "definitions"}, {"cmd": "portal_manufacturers"}, {"cmd": "icon", "sym": "motor"}, {"cmd": "colors", "dark": True}]
with open(sys.argv[1], "w", encoding="utf-8", newline="\n") as f:
    for r in reqs:
        f.write(json.dumps(r, ensure_ascii=False) + "\n")
print(f"požadavků: {len(reqs)}")
