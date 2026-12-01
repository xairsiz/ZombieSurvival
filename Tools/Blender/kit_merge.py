# Merges a street-kit output folder made by a partial run (street_kit.py <other_dir> only=...) into the main kit:
# copies each prop's folder and its kit.json entry; drops names given after --drop.
# Usage: python -I kit_merge.py <main_dir> <other_dir> [--drop Name ...]
import json, os, shutil, sys
main, other = sys.argv[1], sys.argv[2]
drop = sys.argv[sys.argv.index("--drop") + 1:] if "--drop" in sys.argv else []
def load(d):
    p = os.path.join(d, "kit.json")
    return {e["name"]: e for e in json.load(open(p, encoding="utf-8"))["props"]} if os.path.exists(p) else {}
m, o = load(main), load(other)
for name, e in o.items():
    src = os.path.join(other, name)
    dst = os.path.join(main, name)
    if os.path.isdir(dst):
        shutil.rmtree(dst)
    shutil.copytree(src, dst)
    m[name] = e
for name in drop:
    m.pop(name, None)
    if os.path.isdir(os.path.join(main, name)):
        shutil.rmtree(os.path.join(main, name))
with open(os.path.join(main, "kit.json"), "w", encoding="utf-8") as f:
    json.dump({"props": [m[k] for k in sorted(m)]}, f, indent=1)
print(f"merged {len(o)} props, dropped {len(drop)}; {len(m)} in the kit")
