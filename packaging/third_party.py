#!/usr/bin/env python3
"""Seznam knihoven třetích stran (název, verze, licence) přeložených do aplikace kj-app pro zadaný cíl."""
import json, subprocess, sys

target = sys.argv[1] if len(sys.argv) > 1 else None
cmd = ["cargo", "metadata", "--format-version", "1", "--locked"]
if target:
    cmd += ["--filter-platform", target]
m = json.loads(subprocess.check_output(cmd))
pk = {p["id"]: p for p in m["packages"]}
nodes = {n["id"]: n for n in m["resolve"]["nodes"]}
root = next(p["id"] for p in m["packages"] if p["name"] == "kj-app")
seen, stack = set(), [root]
while stack:
    i = stack.pop()
    if i in seen:
        continue
    seen.add(i)
    for d in nodes[i]["deps"]:
        if any(k["kind"] in (None, "normal") for k in d["dep_kinds"]):
            stack.append(d["pkg"])
rows = sorted((pk[i]["name"], pk[i]["version"], pk[i].get("license") or "viz balík") for i in seen if pk[i]["source"])
print("Konfigurátor jištění a kabeláže – knihovny třetích stran")
print("========================================================")
print("Ikony: Lucide (ISC), viz LICENSE-lucide.txt.")
print("WebView2Loader.dll: Microsoft Edge WebView2 SDK (redistribuovatelná část), dodávaná balíkem webview2-com-sys.")
print("Zobrazení zajišťuje Microsoft Edge WebView2 Runtime nainstalovaný ve Windows.\n")
print(f"{'Balík':32} {'Verze':14} Licence")
for n, v, l in rows:
    print(f"{n:32} {v:14} {l}")
