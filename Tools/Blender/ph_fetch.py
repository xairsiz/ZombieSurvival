# Downloads CC0 assets from Poly Haven's public API (no login) into a source folder, one folder per asset.
# Models come as glTF with their textures; textures as jpg/png maps. Files are data: nothing here runs them.
# Usage: python -I ph_fetch.py <out_dir> <res> model:<id> [model:<id> ...] tex:<id> [...]
import json, os, sys, urllib.request

out, res = sys.argv[1], sys.argv[2]
UA = {"User-Agent": "DeadValley-asset-fetch/1.0"}


def get(url):
    with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=120) as r:
        return r.read()


def save(url, path):
    if os.path.exists(path) and os.path.getsize(path) > 0:
        return 0
    os.makedirs(os.path.dirname(path), exist_ok=True)
    data = get(url)
    with open(path, "wb") as f:
        f.write(data)
    return len(data)


total = 0
for spec in sys.argv[3:]:
    kind, aid = spec.split(":", 1)
    files = json.loads(get(f"https://api.polyhaven.com/files/{aid}"))
    info = json.loads(get(f"https://api.polyhaven.com/info/{aid}"))
    d = os.path.join(out, aid)
    os.makedirs(d, exist_ok=True)
    with open(os.path.join(d, "info.json"), "w", encoding="utf-8") as f:
        json.dump({"id": aid, "name": info.get("name"), "authors": info.get("authors"), "licence": "CC0",
                   "page": f"https://polyhaven.com/a/{aid}"}, f, indent=1)
    if kind == "model":
        r = res if res in files["gltf"] else sorted(files["gltf"].keys())[0]
        g = files["gltf"][r]["gltf"]
        total += save(g["url"], os.path.join(d, os.path.basename(g["url"])))
        for rel, inc in g.get("include", {}).items():
            total += save(inc["url"], os.path.join(d, rel))
    else:
        for m in ("Diffuse", "nor_gl", "Rough", "arm", "AO", "Metal", "Displacement"):
            if m in files and res in files[m]:
                fmt = "jpg" if "jpg" in files[m][res] else "png"
                u = files[m][res][fmt]["url"]
                total += save(u, os.path.join(d, os.path.basename(u)))
    print(f"{spec}: ok ({total / 1e6:.1f} MB so far)", flush=True)
print(f"TOTAL {total / 1e6:.1f} MB")
