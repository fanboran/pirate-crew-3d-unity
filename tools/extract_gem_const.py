# -*- coding: utf-8 -*-
"""从 app.js 抽出指定 const 名称的 GLSL 字符串。只读。"""
import json
import os
import sys

src_path, name, out_path = sys.argv[1], sys.argv[2], sys.argv[3]
s = open(src_path, encoding="utf-8", errors="replace").read()
marker = "const %s=" % name
i = s.index(marker) + len(marker)
if s[i] != '"':
    raise SystemExit("not a string at %d" % i)
j = i + 1
out = []
escape = False
while j < len(s):
    c = s[j]
    if escape:
        out.append("\\" + c)
        escape = False
    elif c == "\\":
        escape = True
    elif c == '"':
        break
    else:
        out.append(c)
    j += 1
shader = json.loads('"' + "".join(out) + '"')
os.makedirs(os.path.dirname(out_path), exist_ok=True)
with open(out_path, "w", encoding="utf-8", newline="\n") as f:
    f.write(shader)
print(name, len(shader), "chars", shader.count("\n"), "lines")
