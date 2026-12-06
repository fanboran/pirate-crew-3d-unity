#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""仓库静态门禁：不启动 Unity 也能复现的那部分判据。

【为什么有这个脚本】CI 的 Unity job 要 license、要几十分钟、还依赖 game-ci 的镜像；
而"版本号是否单一真源""发行场景集是否漏场景""Unity 资产是否漏 .meta"这三类问题
**纯文本就能判**，且判错了代价最高（前两类会静默出错到玩家手里，第三类会让人 clone 下来打不开工程）。
把它们放进一个不需要 Unity 的 job，让反馈在最便宜的地方发生。

用法（在仓库根执行）：
    python3 .github/scripts/repo_gates.py all       # 全部三项
    python3 .github/scripts/repo_gates.py version
    python3 .github/scripts/repo_gates.py scenes
    python3 .github/scripts/repo_gates.py hygiene

退出码：0 = 全过（可能有警告）；1 = 有失败项。
"""

import os
import re
import subprocess
import sys

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
PROJECT = os.path.join(REPO_ROOT, "checkers-brawl")

BUILD_VERSION_CS = "checkers-brawl/Assets/Editor/Build/BuildVersion.cs"
BUILD_SCENES_CS = "checkers-brawl/Assets/Editor/Build/BuildScenes.cs"
SCENE_NAMES_CS = "checkers-brawl/Assets/Scripts/Core/SceneNames.cs"
UI_STRINGS_CS = "checkers-brawl/Assets/Scripts/UI/UiStrings.cs"
PROJECT_SETTINGS = "checkers-brawl/ProjectSettings/ProjectSettings.asset"

FAILURES = []
WARNINGS = []


def repo_path(relative):
    return os.path.join(REPO_ROOT, relative.replace("/", os.sep))


def read(relative):
    with open(repo_path(relative), "r", encoding="utf-8", errors="replace") as handle:
        return handle.read()


def fail(message):
    FAILURES.append(message)


def warn(message):
    WARNINGS.append(message)


def git(*args):
    out = subprocess.run(
        ["git"] + list(args), cwd=REPO_ROOT, capture_output=True, text=True, check=True
    )
    return out.stdout


def git_paths(*args):
    """`git ls-files` 的路径清单。

    用 -z 而不是按行切：路径含非 ASCII（本仓库大量中文名资产）或空格时，按行切的输出会被
    git 加上引号并转义成 \\344 之类的字节序列，拿它去比对 `path + ".meta"` 会全部对不上
    ——门禁会把「有 meta」误判成「缺 meta」（本脚本第一版就踩了这个，报出 186 个假失败）。
    """
    out = subprocess.run(
        ["git"] + list(args) + ["-z"], cwd=REPO_ROOT, capture_output=True, check=True
    )
    raw = out.stdout.decode("utf-8", errors="replace")
    return [item for item in raw.split("\0") if item]


# ---------------------------------------------------------------------------
# 门禁 1：版本号单一真源
# ---------------------------------------------------------------------------
def check_version():
    src = read(BUILD_VERSION_CS)
    match = re.search(r'public\s+const\s+string\s+Current\s*=\s*"([^"]+)"', src)
    if not match:
        fail("无法从 %s 解析出 BuildVersion.Current —— 门禁本身失效了，先修门禁。" % BUILD_VERSION_CS)
        return

    version = match.group(1)
    print("  版本号真源 BuildVersion.Current = %s" % version)

    # (a) ProjectSettings.bundleVersion 必须等于真源
    settings = read(PROJECT_SETTINGS)
    bundle = re.search(r"^\s*bundleVersion:\s*(\S+)\s*$", settings, re.MULTILINE)
    if not bundle:
        fail("无法从 %s 解析 bundleVersion。" % PROJECT_SETTINGS)
    elif bundle.group(1) != version:
        fail(
            "bundleVersion 漂移：ProjectSettings.asset 是 %s，真源是 %s。"
            "手改 YAML 对齐（bundleVersion 是唯一允许手改的 PlayerSettings 字段），"
            "或跑 CheckersBrawl/Build/写入 PlayerSettings。"
            % (bundle.group(1), version)
        )
    else:
        print("  OK  ProjectSettings.bundleVersion = %s" % bundle.group(1))

    # (b) 其它 C# 源不许再把 bundleVersion 写成字面量：赋给 PlayerSettings.bundleVersion 的
    #     必须是真源或它的派生值。零容忍——写了字面量就是第二处真源。
    literal = re.compile(r'bundleVersion\s*=\s*"(\d+\.\d+\.\d+)"')
    literals = 0
    for path in git_paths("ls-files", "checkers-brawl/Assets"):
        if not path.endswith(".cs"):
            continue
        for value in literal.findall(read(path)):
            literals += 1
            if value == version:
                print("  OK  %s 的 bundleVersion 字面量 = %s" % (path, value))
            else:
                fail(
                    "发现第二处版本号真源：%s 把 bundleVersion 写成了 \"%s\"（真源是 %s）。"
                    "版本号只能有一处，改用 BuildVersion.Current。" % (path, value, version)
                )
    if not literals:
        print("  OK  没有任何 C# 源把 bundleVersion 写成字面量")

    # (c) README 与版本号是否脱节。**只警告**：README 的版本号指向「已发行的 release」，
    #     与「下一个要构建的版本」本来就可以不同（两者是不同概念）。
    readme = read("README.md")
    if ("v" + version) not in readme:
        warn(
            "README.md 里找不到 \"v%s\"。若 README 有意只写『已发行的 release 版本』，忽略本条；"
            "否则请同步 README 的版本徽章与下载链。" % version
        )
    else:
        print("  OK  README.md 提到了 v%s" % version)

    # (d) 玩家可见文案不许写死版本数字（界面上的版本号运行时取 Application.version）：**只警告**。
    #     写死了就会与真源漂移——「界面上写着 1.0、包里其实是 0.1.0」。
    shown = re.findall(r'"\d+\.\d+\.\d+"', read(UI_STRINGS_CS))
    if shown:
        warn("%s 里写死了版本号 %s；界面版本号应在运行时取 Application.version。" % (UI_STRINGS_CS, ", ".join(shown)))
    else:
        print("  OK  %s 没有写死的版本号" % UI_STRINGS_CS)


# ---------------------------------------------------------------------------
# 门禁 2：发行场景集与运行时场景常量的交叉校验
# ---------------------------------------------------------------------------
def _scene_names_consts():
    """SceneNames.cs 里的 public const string 值集合（只收场景名，不含目录常量）。

    场景名登记约定是「不含路径与扩展名」（SceneNames 类注释）；以 `Assets/` 开头的是
    目录常量（`GameFolder` / `PixelartFolder`），不是场景名，排除。
    """
    src = read(SCENE_NAMES_CS)
    values = re.findall(r'public\s+const\s+string\s+\w+\s*=\s*"([^"]+)"', src)
    return [v for v in values if not v.startswith("Assets/")]


def _scene_array(field):
    """BuildScenes.cs 里名为 `field` 的 `static readonly string[]` 数组内容（只认 `SceneNames.X` 一种写法）。

    认不出来一律返回 None（门禁自报失效），**不猜**——猜错的代价是把「漏了场景」
    静默判成通过，而这是本门禁唯一值钱的断言。
    """
    src = read(BUILD_SCENES_CS)
    match = re.search(
        r"static\s+readonly\s+string\[\]\s+%s\s*=\s*\{(.*?)\};" % re.escape(field), src, re.DOTALL
    )
    if not match:
        return None

    body = re.sub(r"//[^\n]*", "", match.group(1))
    items = []
    for raw in body.split(","):
        token = raw.strip()
        if not token:
            continue
        ref = re.match(r"(?:[\w.]+\.)?SceneNames\.(\w+)$", token)
        if not ref:
            return None
        items.append(ref.group(1))  # 值是常量名，由调用方统一映射成场景名
    return items


def check_scenes():
    const_names = re.findall(
        r'public\s+const\s+string\s+(\w+)\s*=\s*"([^"]+)"', read(SCENE_NAMES_CS)
    )
    by_const = {name: value for name, value in const_names}
    # declared 只收场景名（目录常量 GameFolder/PixelartFolder 不是场景，见 _scene_names_consts）
    declared = set(_scene_names_consts())

    items = _scene_array("_releaseSceneNames")
    if items is None or not items:
        fail("无法从 %s 解析发行场景集 —— 门禁本身失效了，先修门禁。" % BUILD_SCENES_CS)
        return

    release = [by_const.get(item, item) for item in items]
    print("  发行场景集（%d 个）: %s" % (len(release), ", ".join(release)))

    editor_only_items = _scene_array("_editorOnlyDeclaredSceneNames")
    if editor_only_items is None:
        fail("无法从 %s 解析仅在编辑器打开的登记场景表 —— 门禁本身失效了，先修门禁。" % BUILD_SCENES_CS)
        return
    editor_only = set(by_const.get(item, item) for item in editor_only_items)

    # (a) [0] 必须是 Bootstrapper：播放器启动场景
    if release[0] != "Bootstrapper":
        fail("发行场景集第 0 项是 %s，必须是 Bootstrapper（播放器启动场景）。" % release[0])

    # (b) 运行时声明过的场景必须都在发行集里，否则打包后 LoadScene 失败。
    #     例外是「登记在 SceneNames、但只在编辑器里打开」的场景（BuildScenes._editorOnlyDeclaredSceneNames）：
    #     运行时没有入口切过去，按定义不进发行包。与 BuildScenes.Validate 的口径一致。
    missing = sorted((declared - editor_only) - set(release))
    if missing:
        fail(
            "SceneNames 声明了但不在发行场景集里: %s —— 打包后 SceneLoader.ChangeScene 会失败。"
            "若它确实只在编辑器里打开，登记进 BuildScenes._editorOnlyDeclaredSceneNames。"
            % ", ".join(missing)
        )
    else:
        print("  OK  SceneNames 的 %d 个常量里，运行时场景全部在发行集内（%d 个只在编辑器打开）"
              % (len(declared), len(declared & editor_only)))

    # 仅在编辑器打开的名单必须真的是 SceneNames 声明过的场景（写错名字等于悄悄豁免了一个不存在的场景）
    unknown = sorted(editor_only - declared)
    if unknown:
        fail("BuildScenes._editorOnlyDeclaredSceneNames 里有 SceneNames 未声明的场景名: %s。" % ", ".join(unknown))

    # (c) 发行集不该有 SceneNames 之外的名字（拼错或多打了一个场景）
    extra = sorted(set(release) - declared)
    if extra:
        fail("发行场景集里有 SceneNames 未声明的场景名: %s。" % ", ".join(extra))

    # (d) 仅开发场景不许混进发行集
    if "PixelartPilot" in release:
        fail("PixelartPilot 是像素化路径试点场景（开发/测试专用），不许进发行包。")
    leaked = sorted(editor_only & set(release))
    if leaked:
        fail("只在编辑器打开的场景进了发行集: %s —— 它们属于 Build Settings 的开发集。" % ", ".join(leaked))

    # (e) 与 Build Settings 对账：发行集必须是 Build Settings 的子集
    #     （Build Settings 是超集才正常：它还要含 Pixelart 试点场景供播放器出图）
    build_settings = read("checkers-brawl/ProjectSettings/EditorBuildSettings.asset")
    # 场景分布在 Assets/Scenes/ 及其子目录（Game/、Pixelart/），允许任意一层子目录
    registered = set(re.findall(r"path:\s*Assets/Scenes/(?:\w+/)*(\w+)\.unity", build_settings))
    not_registered = sorted(set(release) - registered)
    if not_registered:
        warn(
            "发行集里的场景不在 Build Settings: %s —— 出包不受影响（构建显式传 scenes），"
            "但编辑器里按 Play / 播放器出图会缺这些场景。" % ", ".join(not_registered)
        )
    else:
        print("  OK  Build Settings 含全部发行场景（另有 %d 个开发场景）" % (len(registered - set(release))))


# ---------------------------------------------------------------------------
# 门禁 3：仓库卫生
# ---------------------------------------------------------------------------
REQUIRED_ATTRIBUTES = ["*.meta", "*.unity", "*.prefab", "*.asset", "*.mat", "*.controller"]


def check_hygiene():
    # (a) .gitattributes 必须为 Unity 序列化资产钉住 LF
    attributes = read(".gitattributes")
    for pattern in REQUIRED_ATTRIBUTES:
        if not re.search(r"^\s*%s\s+text\s+eol=lf\s*$" % re.escape(pattern), attributes, re.MULTILINE):
            fail(".gitattributes 缺少 `%s text eol=lf`（Unity 写的 YAML 必须固定 LF，否则整文件行尾噪音）。" % pattern)
    if not FAILURES:
        print("  OK  .gitattributes 为 %d 类 Unity 资产钉了 LF" % len(REQUIRED_ATTRIBUTES))

    # (b) 索引里不许有 CRLF：eol=lf 属性的意义就在这儿
    eol = git("ls-files", "--eol")
    crlf = [line.split("\t")[-1] for line in eol.splitlines() if line.startswith("i/crlf")]
    if crlf:
        fail(
            "索引里有 %d 个 CRLF 文件（首例 %s）。跑 `git add --renormalize .` 修。"
            % (len(crlf), crlf[0])
        )
    else:
        print("  OK  索引里 0 个 CRLF 文件")

    # (c) Unity 资产必须有 .meta；.meta 必须有对应目标
    tracked = git_paths("ls-files", "checkers-brawl/Assets")
    tracked_set = set(tracked)

    missing_meta = []
    for path in tracked:
        if path.endswith(".meta"):
            continue
        if os.path.basename(path).startswith("."):
            continue
        if (path + ".meta") not in tracked_set:
            missing_meta.append(path)
    if missing_meta:
        fail(
            "有 %d 个 Unity 资产缺 .meta（首例 %s）。缺 meta 会让协作者 clone 后引用全断。"
            % (len(missing_meta), missing_meta[0])
        )
    else:
        print("  OK  Assets/ 下 %d 个资产都有配对 .meta" % len([p for p in tracked if not p.endswith(".meta")]))

    orphan_meta = []
    for path in tracked:
        if not path.endswith(".meta"):
            continue
        target = path[: -len(".meta")]
        if target in tracked_set or os.path.isdir(repo_path(target)):
            continue
        orphan_meta.append(path)
    if orphan_meta:
        warn(
            "有 %d 个 .meta 找不到对应资产/目录（首例 %s）—— 多为重命名后漏删的孤儿 meta。"
            % (len(orphan_meta), orphan_meta[0])
        )
    else:
        print("  OK  无孤儿 .meta")

    # (d) IDE 生成文件不许入库（checkers-brawl/.gitignore 已忽略，这里是兜底）。
    #     只查 Unity 工程目录：tools/ 下的 .csproj 是 dotnet 工具的工程文件，要入库。
    junk = [p for p in git_paths("ls-files", "checkers-brawl") if p.endswith((".csproj", ".sln", ".user"))]
    if junk:
        fail("IDE 生成文件被入库了（首例 %s）。它们应由 checkers-brawl/.gitignore 排除。" % junk[0])
    else:
        print("  OK  checkers-brawl/ 下没有入库的 *.csproj / *.sln / *.user")


GATES = {"version": check_version, "scenes": check_scenes, "hygiene": check_hygiene}


def main(argv):
    if len(argv) < 2 or (argv[1] != "all" and argv[1] not in GATES):
        print(__doc__)
        return 1

    names = list(GATES) if argv[1] == "all" else [argv[1]]
    for name in names:
        print("[repo-gates] %s" % name)
        GATES[name]()

    print("")
    for message in WARNINGS:
        print("  警告: %s" % message)
    for message in FAILURES:
        print("  失败: %s" % message)

    if FAILURES:
        print("\n[repo-gates] 未通过：%d 项失败 / %d 项警告" % (len(FAILURES), len(WARNINGS)))
        return 1

    print("[repo-gates] 全部通过（%d 项警告）" % len(WARNINGS))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
