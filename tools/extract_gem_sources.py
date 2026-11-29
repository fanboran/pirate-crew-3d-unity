# -*- coding: utf-8 -*-
"""从宝石小工匠 app.js 抽出 SOURCES 里的 GLSL，逐段落盘。只读文本，不执行页面脚本。"""
import json
import os
import sys

src_path = sys.argv[1]
out_dir = sys.argv[2]
s = open(src_path, encoding="utf-8", errors="replace").read()

marker = "const SOURCES="
start = s.index(marker) + len(marker)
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

data = json.loads(s[start:end])
os.makedirs(out_dir, exist_ok=True)
for name, shader in data.items():
    path = os.path.join(out_dir, name + ".glsl")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(shader)
    print("%-12s %6d chars %4d lines" % (name, len(shader), shader.count("\n")))
