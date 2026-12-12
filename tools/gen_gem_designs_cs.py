# -*- coding: utf-8 -*-
"""把 designs.json 的 20 种切工原样生成 C# 平面表（只读数据源，不执行 app.js）。

输出：Assets/Pixelart/Editor/GemAtelierDesigns.cs（CutDef + 前 10 种 + 切工表入口）与
      GemAtelierDesigns.Part2.cs（后 10 种），两文件是同一个 partial 静态类。
      Part2 的 .meta 由 Unity 首次导入时生成，不入本脚本。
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


SPLIT_AFTER = "barion"  # 主文件装到这一种为止；其余进 Part2，切工顺序不变

BANNER = [
    "// 由 tools/gen_gem_designs_cs.py 从 external/宝石小工匠_files/data/designs.json 生成。",
    "// 20 种切工全量移植；数值 = 原作 designs 表的原值（未改）。",
    "using UnityEngine;",
    "",
    "namespace CheckersBrawl.EditorTools",
    "{",
]
CUTDEF = [
    "        public struct CutDef",
    "        {",
    "            public string name;",
    "            public Vector4 axes;",
    "            /// <summary>(sourceScale, centerX, centerY, centerZ)</summary>",
    "            public Vector4 source;",
    "            public Vector4[] planes;",
    "        }",
    "",
]
TAIL = ["    }", "}", ""]


def emit(path, summary, body):
    lines = BANNER + [
        "    /// <summary>%s</summary>" % summary,
        "    public static partial class GemAtelierDesigns",
        "    {",
    ] + body + TAIL
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as fp:
        fp.write("\n".join(lines))
    print("wrote", path, len(lines) - 1, "lines")


def cut_block(key, d):
    """一种切工的三个静态字段（末尾带空行）。"""
    name = pascal(key)
    sc = d.get("sourceScale", 1.0)
    scx, scy, scz = d.get("sourceCenter", [0, 0, 0])
    axes = d["axes"]
    block = [
        "        public static readonly Vector4 %sAxes = new Vector4(%s, %s, %s, 0f);"
        % (name, f(axes[0]), f(axes[1]), f(axes[2])),
        "        public static readonly Vector4 %sSource = new Vector4(%s, %s, %s, %s);"
        % (name, f(sc), f(scx), f(scy), f(scz)),
        "        public static readonly Vector4[] %sPlanes =" % name,
        "        {",
    ]
    for p in d["planes"]:
        block.append("            new Vector4(%s, %s, %s, %s),"
                     % (f(p[0]), f(p[1]), f(p[2]), f(p[3])))
    block += ["        };", ""]
    return block


order = list(designs.keys())
assert order[len(order) // 2 - 1] == SPLIT_AFTER, "切工顺序变了：改 SPLIT_AFTER，并同步已拆出的两个文件"
split = order.index(SPLIT_AFTER) + 1

table = [
    "        /// <summary>全部切工（顺序 = designs.json 原顺序）。</summary>",
    "        public static readonly CutDef[] All =",
    "        {",
]
for key in order:
    d = designs[key]
    table.append("            new CutDef { name = \"%s\", axes = %sAxes, source = %sSource, planes = %sPlanes },"
                 % (key, pascal(key), pascal(key), pascal(key)))
table += ["        };"]

main_body = CUTDEF[:]
for key in order[:split]:
    main_body += cut_block(key, designs[key])
emit(out, "原版切工平面表（只读，20 种）。", main_body + table)

part2_body = []
for key in order[split:]:
    part2_body += cut_block(key, designs[key])
emit(out.replace(".cs", ".Part2.cs"),
     "原版切工平面表（只读，20 种）的后半：第 11–20 种；前半与切工表入口见 <see cref=\"GemAtelierDesigns\"/>。",
     part2_body)

print(len(order), "cuts,", sum(len(designs[k]["planes"]) for k in order), "planes total")
