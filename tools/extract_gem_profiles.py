# -*- coding: utf-8 -*-
"""从宝石小工匠 app.js 抽出 PROFILES。只读文本，不执行页面脚本。"""
import json
import os
import sys

src_path = sys.argv[1]
out_path = sys.argv[2]
s = open(src_path, encoding="utf-8", errors="replace").read()
marker = "PROFILES="
start = s.index(marker + "{") + len(marker)
depth = 0
in_string = False
escape = False
end = None
for i in range(start, len(s)):
    c = s[i]
    if in_string:
        if escape:
            escape = False
        elif c == "\\":
            escape = True
        elif c == '"':
            in_string = False
    else:
        if c == '"':
            in_string = True
        elif c == "{":
            depth += 1
        elif c == "}":
            depth -= 1
            if depth == 0:
                end = i + 1
                break

profiles = json.loads(s[start:end])
os.makedirs(os.path.dirname(out_path), exist_ok=True)
with open(out_path, "w", encoding="utf-8") as f:
    json.dump(profiles, f, ensure_ascii=False, indent=1)
print("profiles:", len(profiles))
print(json.dumps(profiles["diamond"], ensure_ascii=False, indent=1))
