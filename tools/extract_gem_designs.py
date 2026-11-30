# -*- coding: utf-8 -*-
"""从宝石小工匠 app.js 抽出 designs（切面平面模型）与 gems（宝石目录）。只读文本。"""
import json
import os
import sys

src_path = sys.argv[1]
out_dir = sys.argv[2]
s = open(src_path, encoding="utf-8", errors="replace").read()


def slice_js(start):
    depth = 0
    in_string = False
    escape = False
    quote = ""
    for i in range(start, len(s)):
        c = s[i]
        if in_string:
            if escape:
                escape = False
            elif c == "\\":
                escape = True
            elif c == quote:
                in_string = False
        else:
            if c in "\"'":
                in_string = True
                quote = c
            elif c in "{[":
                depth += 1
            elif c in "}]":
                depth -= 1
                if depth == 0:
                    return s[start:i + 1]
    raise ValueError("unterminated at %d" % start)


def extract(marker, opener):
    start = s.index(marker) + len(marker)
    if s[start] != opener:
        raise ValueError("unexpected token after %s: %r" % (marker, s[start:start + 20]))
    return json.loads(slice_js(start))


os.makedirs(out_dir, exist_ok=True)
designs = extract("designs=", "{")
gems = extract("gems=", "[")
with open(os.path.join(out_dir, "designs.json"), "w", encoding="utf-8") as f:
    json.dump(designs, f, ensure_ascii=False, indent=1)
with open(os.path.join(out_dir, "gems.json"), "w", encoding="utf-8") as f:
    json.dump(gems, f, ensure_ascii=False, indent=1)

print("designs:", len(designs))
for name, design in designs.items():
    planes = design.get("planes", [])
    print("  %-22s planes=%3d  %s" % (name, len(planes), design.get("name", "")))
print("gems:", len(gems))
families = {}
for gem in gems:
    families.setdefault(gem.get("family", "?"), []).append(gem)
for family, items in families.items():
    print("  %-12s %d  e.g. %s / %s" % (family, len(items), items[0].get("id"), items[0].get("name")))
