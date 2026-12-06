# -*- coding: utf-8 -*-
"""把 designs.json 的 20 种切工原样生成 C# 平面表（只读数据源，不执行 app.js）。

输出：Assets/Pixelart/Editor/GemAtelierDesigns.cs
每个切工带：axes（原石椭球轴）、sourceScale/sourceCenter（原作取景变换）、planes（切面平面）。
"""
import json
import os
import sys

src, out = sys.argv[1], sys.argv[2]
designs = json.load(open(src, encoding="utf-8"))


def f(v):
    """float32 够用的短写法；C# 后缀 f。"""
    s = "%.7g" % float(v)
    if s == "-0":
        s = "0"
    if "e" in s or "E" in s:
        s = repr(float(v))
    return s + "f"


def pascal(key):
    parts = key.replace("-", "_").split("_")
    return "".join(p[:1].upper() + p[1:] for p in parts)


order = list(designs.keys())
lines = []
lines.append("// 由 tools/gen_gem_designs_cs.py 从 external/宝石小工匠_files/data/designs.json 生成。")
lines.append("// 20 种切工全量移植；数值 = 原作 designs 表的原值（未改）。")
lines.append("using UnityEngine;")
lines.append("")
lines.append("namespace CheckersBrawl.EditorTools")
lines.append("{")
lines.append("    /// <summary>原版切工平面表（只读，20 种）。</summary>")
lines.append("    public static class GemAtelierDesigns")
lines.append("    {")
lines.append("        public struct CutDef")
lines.append("        {")
lines.append("            public string name;")
lines.append("            public Vector4 axes;")
lines.append("            /// <summary>(sourceScale, centerX, centerY, centerZ)</summary>")
lines.append("            public Vector4 source;")
lines.append("            public Vector4[] planes;")
lines.append("        }")
lines.append("")

# named arrays
for key in order:
    d = designs[key]
    name = pascal(key)
    sc = d.get("sourceScale", 1.0)
    scx, scy, scz = d.get("sourceCenter", [0, 0, 0])
    axes = d["axes"]
    lines.append("        public static readonly Vector4 %sAxes = new Vector4(%s, %s, %s, 0f);"
                 % (name, f(axes[0]), f(axes[1]), f(axes[2])))
    lines.append("        public static readonly Vector4 %sSource = new Vector4(%s, %s, %s, %s);"
                 % (name, f(sc), f(scx), f(scy), f(scz)))
    lines.append("        public static readonly Vector4[] %sPlanes =" % name)
    lines.append("        {")
    for p in d["planes"]:
        lines.append("            new Vector4(%s, %s, %s, %s),"
                     % (f(p[0]), f(p[1]), f(p[2]), f(p[3])))
    lines.append("        };")
    lines.append("")

lines.append("        /// <summary>全部切工（顺序 = designs.json 原顺序）。</summary>")
lines.append("        public static readonly CutDef[] All =")
lines.append("        {")
for key in order:
    d = designs[key]
    name = pascal(key)
    lines.append("            new CutDef { name = \"%s\", axes = %sAxes, source = %sSource, planes = %sPlanes },"
                 % (key, name, name, name))
lines.append("        };")
lines.append("    }")
lines.append("}")
lines.append("")

os.makedirs(os.path.dirname(out), exist_ok=True)
with open(out, "w", encoding="utf-8", newline="\n") as fp:
    fp.write("\n".join(lines))
print("wrote", out, len(lines), "lines,", len(order), "cuts,", sum(len(designs[k]["planes"]) for k in order), "planes total")
