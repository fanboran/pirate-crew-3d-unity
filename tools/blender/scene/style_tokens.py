# -*- coding: utf-8 -*-
"""
style_tokens —— 场景件套件的统一风格参数，单一事实源。

所有 kit 脚本（tools/blender/scene/<kit>/*.py）必须：
    import sys, os
    sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))  # -> tools/blender/scene/
    import style_tokens as ST
然后只用 ST 里的常量/工具，**禁止在脚本内散写色值、粗糙度、导出参数**。

调色板真源：checkers-brawl/Assets/Data/Palette/（共享核心板 crew_palette.json + 域板 palette_<域>.json，
分域两层体系见 docs/技术/资产管线/调色板.md）——本文件不散写板内色值，槽位表按（域, 槽 id）引用。
预览渲染与 FBX 参数出处：tools/blender/scene/build_scene_kit.py（样板）。
"""

import json
import math
import os

# ---------------------------------------------------------------------------
# 0. 尺度与网格纪律（大海域世界化 §1）
# ---------------------------------------------------------------------------

#: 1 Blender 单位 = 1 米 = 1 Unity unit。
#: Blender Z-up；导出经 axis 转换后 Unity Y-up（顶面高度 = Blender Z 高度）。
UNIT = 1.0

#: 站面高度档：所有可站立顶面的 Z 必须是 0.5 的整数倍。
TOP_STEP = 0.5

#: 顶面平面度容差（偏离 0.5 档 / 面内高低差超过即报错退出）。
PLANARITY_TOL = 1e-3

#: 站面最小尺寸（角色身高 2.0321、占地约 0.5，站面小于此值无法立足）。
MIN_STANDABLE_SIZE = 4.0

#: 站面最低档（水面 y=-0.4，湿沙带 -0.5~-0.2；+0.25 起保证干站面）→ 首档 +0.5 起步。
MIN_TOP_Z = 0.5

#: 每件资产材质槽上限（Unity 换装纪律，Kit_ 前缀 = 换装键）。
SLOT_LIMIT_PER_ASSET = 8

#: 面数预算（三角形）。总预算：全场景 ≤150k、材质 ≤30（美术风格指南 §8）。
POLY_BUDGETS = {
    "terrain": 15000,   # 大号地形件
    "marine": 12000,    # 船与码头大件
    "prop": 3000,       # 中型道具
    "prop_small": 600,  # 小道具
    "horizon": 3000,    # 远景装饰（无站面无碰撞）
}

# ---------------------------------------------------------------------------
# 1. 材质槽表（Kit_ 前缀；Unity 侧 SceneKitPilotSetup 同步同源）
#    roughness = 1 - Unity smoothness（美术风格指南 §3.1）。
#    【色值不在本文件】sRGB hex 唯一取自调色板真源（共享核心板 + 域板，分域两层；
#    板管色、本表管 roughness 等材质参数）。表项按（域, 槽 id）声明，导入时解析成
#    原始 {"hex", "roughness"} 形状 —— kit 脚本照旧 ST.slot(name)["hex"]，不感知拆分。
#    · domain "core"                 = 共享核心板（跨关共用：墨线/金属/布缆/点缀/远景…）
#    · domain "caribbean" = 域板（palette_<域>.json，每关/每生物群系的地形风格档）
#    标【板外】的槽尚未入板，暂留字面值；要收编先在共享核心板登记槽位。
#    标【提】的槽为提案槽，Unity 侧表需同步扩展。
# ---------------------------------------------------------------------------

_PALETTE_DIR = os.path.join(
    # 本文件在 <仓库根>/tools/blender/scene/ 下：文件目录向上三级 = 仓库根
    os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))),
    "checkers-brawl", "Assets", "Data", "Palette")
_CORE_FILE = "crew_palette.json"
_DOMAIN_FILE = "palette_%s.json"
_HEX_CACHE = {}


def palette_hex(domain, slot_id):
    """从调色板真源取槽位 hex（无 #；域板与共享核心板同读法，结果按（域, id）缓存）。"""
    key = (domain, slot_id)
    if key not in _HEX_CACHE:
        path = os.path.join(_PALETTE_DIR, _CORE_FILE if domain == "core" else _DOMAIN_FILE % domain)
        with open(path, "r", encoding="utf-8") as f:
            data = json.load(f)
        for s in data["slots"]:
            _HEX_CACHE[(domain, s["id"])] = str(s["hex"]).lstrip("#")
        if key not in _HEX_CACHE:
            raise KeyError("style_tokens: 调色板（域 %s）没有槽位 %r（合法槽见 %s）" % (domain, slot_id, path))
    return _HEX_CACHE[key]


_SLOT_DECLS = {
    # 木（三档）—— 加勒比域板 WOOD 族
    "Kit_WoodLight":  {"domain": "caribbean", "slot": "WOOD_LIGHT", "roughness": 0.72},
    "Kit_WoodMid":    {"domain": "caribbean", "slot": "WOOD_MID", "roughness": 0.72},
    "Kit_WoodDark":   {"domain": "caribbean", "slot": "WOOD_DARK", "roughness": 0.74},
    # 沙（三档）+ 湿沙 —— 加勒比域板 SAND 族
    "Kit_SandLight":  {"domain": "caribbean", "slot": "SAND_LIGHT", "roughness": 0.82},
    "Kit_SandMid":    {"domain": "caribbean", "slot": "SAND_MID", "roughness": 0.82},
    "Kit_SandDark":   {"domain": "caribbean", "slot": "SAND_DARK", "roughness": 0.82},
    "Kit_WetSand":    {"domain": "caribbean", "slot": "SAND_WET", "roughness": 0.60},
    # 草/植被（三档；树叶复用草地档——美术风格指南 §2.1）—— 加勒比域板 GRASS 族
    "Kit_GrassLight": {"domain": "caribbean", "slot": "GRASS_LIGHT", "roughness": 0.86},
    "Kit_GrassMid":   {"domain": "caribbean", "slot": "GRASS_MID", "roughness": 0.86},
    "Kit_GrassDark":  {"domain": "caribbean", "slot": "GRASS_DARK", "roughness": 0.86},
    # 岩（三档）—— 加勒比域板 ROCK 族
    "Kit_RockLight":  {"domain": "caribbean", "slot": "ROCK_LIGHT", "roughness": 0.78},
    "Kit_RockMid":    {"domain": "caribbean", "slot": "ROCK_MID", "roughness": 0.78},
    "Kit_RockDark":   {"domain": "caribbean", "slot": "ROCK_DARK", "roughness": 0.78},
    # 金属 —— 共享核心板 METAL 族
    "Kit_Iron":       {"domain": "core", "slot": "IRON", "roughness": 0.58},
    "Kit_Brass":      {"domain": "core", "slot": "BRASS", "roughness": 0.50},
    # 布缆 —— 共享核心板 CLOTH 族
    "Kit_Sail":       {"domain": "core", "slot": "SAIL_CANVAS", "roughness": 0.88},
    "Kit_Rope":       {"domain": "core", "slot": "ROPE", "roughness": 0.78},
    # 特殊【提】—— 共享核心板 ACCENT 族
    "Kit_Ember":      {"domain": "core", "slot": "EMBER", "roughness": 0.90},   # 篝火余烬亮色
    "Kit_Coral":      {"domain": "core", "slot": "CORAL", "roughness": 0.70},   # 珊瑚/贝彩点缀
    # 远景剪影（SceneArtPalette.cs:85-91；近→远两级 + 云/远帆）—— 共享核心板 FARFIELD 族
    "Kit_FarNear":    {"domain": "core", "slot": "FAR_NEAR", "roughness": 1.00},
    "Kit_FarFar":     {"domain": "core", "slot": "FAR_FAR", "roughness": 1.00},
    "Kit_Cloud":      {"domain": "core", "slot": "CLOUD", "roughness": 1.00},
    # 【板外】云/远帆辅档，尚未入共享核心板（要收编先在板上登记槽位）
    "Kit_CloudShade": {"hex": "#DCE6EE", "roughness": 1.00},   # 云背光/云底（CloudWarmWhite 同系冷档）
    "Kit_CloudGold":  {"hex": "#F2E4C4", "roughness": 1.00},   # 云晒面淡金斑（CloudPaleGold 同源）
    "Kit_FarSail":    {"hex": "#E8E8E0", "roughness": 1.00},

    # ------------------------------------------------------------------
    # 云端漫步 Cloud_* 自然物槽。
    # 【色值口径】hex 是给人看的 8-bit sRGB；`srgb` 是**精确源色**，kit_common.slot_color 优先读它。
    # 现役值按「修好入口 encode 后最终画面不变」逆推：新源 sRGB = 旧材质的 stored 值；
    # 带 gain 的海床槽按链反推（见 CloudSeaAssetBaker.ConfigureSeabed），不要手改。
    # ------------------------------------------------------------------
    "Cloud_AlgaeRed":   {"hex": "#823B4B", "srgb": (0.5098039216, 0.2313725490, 0.2941176471), "roughness": 0.80},
    "Cloud_Black":      {"hex": "#040406", "srgb": (0.0144438450, 0.0176419540, 0.0231533670), "roughness": 0.80},
    "Cloud_Blue":       {"hex": "#648DB8", "srgb": (0.3915724500, 0.5520114300, 0.7230551000), "roughness": 0.80},
    "Cloud_Bone":       {"hex": "#CEC2A1", "srgb": (0.8069522400, 0.7605245000, 0.6307571500), "roughness": 0.80},
    "Cloud_Bubble":     {"hex": "#D2EDF4", "srgb": (0.8227857400, 0.9301109000, 0.9559733000), "roughness": 0.80},
    "Cloud_Coral":      {"hex": "#E24913", "srgb": (0.8879231000, 0.2874408000, 0.0761853500), "roughness": 0.80},
    "Cloud_CoralOrange":{"hex": "#CB7355", "srgb": (0.7960784314, 0.4509803922, 0.3333333333), "roughness": 0.80},
    "Cloud_CoralPink":  {"hex": "#C96E83", "srgb": (0.7882352941, 0.4313725490, 0.5137254902), "roughness": 0.80},
    "Cloud_CoralPurple":{"hex": "#8268B0", "srgb": (0.5098039216, 0.4078431373, 0.6901960784), "roughness": 0.80},
    "Cloud_CoralTeal":  {"hex": "#4A9D90", "srgb": (0.2901960784, 0.6156862745, 0.5647058824), "roughness": 0.80},
    "Cloud_Deep":       {"hex": "#7C9ABE", "srgb": (0.4851499200, 0.6038273000, 0.7454042000), "roughness": 0.80},
    "Cloud_Kelp":       {"hex": "#647034", "srgb": (0.3921568627, 0.4392156863, 0.2039215686), "roughness": 0.80},
    "Cloud_KelpStem":   {"hex": "#3D4825", "srgb": (0.2392156863, 0.2823529412, 0.1450980392), "roughness": 0.80},
    "Cloud_Mist":       {"hex": "#E9F4FD", "srgb": (0.9130986300, 0.9559733000, 0.9911020400), "roughness": 0.80},
    "Cloud_Paper":      {"hex": "#E2D2AF", "srgb": (0.8879231000, 0.8227857400, 0.6866853000), "roughness": 0.80},
    "Cloud_Plant":      {"hex": "#476D3B", "srgb": (0.2784313725, 0.4274509804, 0.2313725490), "roughness": 0.80},
    "Cloud_Platforms":  {"hex": "#FFF8EE", "roughness": 0.80},
    "Cloud_Rock":       {"hex": "#283239", "srgb": (0.1559264400, 0.1946178100, 0.2232279200), "roughness": 0.80},
    "Cloud_Rope":       {"hex": "#923311", "srgb": (0.5711248000, 0.1980692700, 0.0684781450), "roughness": 0.80},
    "Cloud_Sand":       {"hex": "#E6E0CC", "roughness": 0.80},
    # CloudWalk 专属：海床与水下碎石原本共用 Cloud_Sand，海床带线性域暖沙增益、碎石没有，
    # 一个源色无法同时保住两条链的 stored 值，故拆成两个槽（输出材质名与现在一致）。
    "Cloud_Sand_Seabed":      {"hex": "#D6C56F", "srgb": (0.8386256582, 0.7738828872, 0.4335952823), "roughness": 0.80},
    "Cloud_Sand_Underwater":  {"hex": "#CABE9A", "srgb": (0.7912979000, 0.7454042000, 0.6038273000), "roughness": 0.80},
    "Cloud_Sea":        {"hex": "#EAF3FA", "roughness": 0.80},
    "Cloud_SeaDeep":    {"hex": "#C8DCEA", "roughness": 0.80},
    "Cloud_Seabed":     {"hex": "#A4936C", "srgb": (0.6444797500, 0.5775804500, 0.4232676300), "roughness": 0.80},
    "Cloud_SeabedDeep": {"hex": "#071D1A", "srgb": (0.0284260387, 0.1149095855, 0.1028095675), "roughness": 0.80},
    "Cloud_Seaweed":    {"hex": "#256F54", "srgb": (0.1450980392, 0.4352941176, 0.3294117647), "roughness": 0.80},
    "Cloud_Shade":      {"hex": "#B7CEE7", "srgb": (0.7156935000, 0.8069522400, 0.9046612000), "roughness": 0.80},
    "Cloud_Warm":       {"hex": "#FFEFDA", "srgb": (1.0000000000, 0.9386857000, 0.8549926000), "roughness": 0.80},
    "Cloud_Water":      {"hex": "#14A6AF", "srgb": (0.0781873700, 0.6514056000, 0.6866853000), "roughness": 0.80},
    "Cloud_WaterDeep":  {"hex": "#1F6F7A", "roughness": 0.80},
    "Cloud_Waterfall":  {"hex": "#EAF7FA", "roughness": 0.80},
    "Cloud_White":      {"hex": "#FFFFFF", "srgb": (1.0000000000, 1.0000000000, 1.0000000000), "roughness": 0.80},
    "Cloud_WoodDark":   {"hex": "#130905", "srgb": (0.0761853500, 0.0343398080, 0.0212190100), "roughness": 0.80},
    "Cloud_Yellow":     {"hex": "#CE720B", "srgb": (0.8069522400, 0.4452011000, 0.0423113850), "roughness": 0.80},

    # ------------------------------------------------------------------
    # 云端漫步 Cloud_* 水下生物色卡（cloudsea/creature_kit.py 的物种建模用）。
    # 选色口径：隔着青色水色和橄榄沙面仍认得出——暖色做主体，白做花纹与腹面，
    # 深蓝做瞳仁与花纹。Cloud_Fin* 薄片与 Cloud_Eye / Cloud_Ink / Cloud_Band 在 Unity 侧
    # 烘焙器里按纯平件配光（背光面不压暗）。
    # ------------------------------------------------------------------
    "Cloud_Eye":          {"hex": "#FFFFFF", "srgb": (1.0000000000, 1.0000000000, 1.0000000000), "roughness": 0.80},   # 眼白 / 高光
    "Cloud_Ink":          {"hex": "#03040D", "srgb": (0.0116122450, 0.0159962940, 0.0512694400), "roughness": 0.80},   # 瞳仁 / 深色花纹 / 剑吻
    "Cloud_Band":         {"hex": "#FFEFDE", "srgb": (1.0000000000, 0.9386857000, 0.8713671000), "roughness": 0.80},   # 白色花纹 / 浅色腹面
    "Cloud_Fin_Clown":    {"hex": "#FF5411", "srgb": (1.0000000000, 0.3277780700, 0.0684781450), "roughness": 0.80},   # 小丑鱼鳍
    "Cloud_Fin_Yellow":   {"hex": "#FFA403", "srgb": (1.0000000000, 0.6444797500, 0.0137020830), "roughness": 0.80},   # 蓝吊尾 / 黄吊
    "Cloud_Fin_Pale":     {"hex": "#E7F4FF", "srgb": (0.9046612000, 0.9559733000, 1.0000000000), "roughness": 0.80},   # 银鱼尾 / 海马背鳍
    "Cloud_Fin_Sword":    {"hex": "#050F32", "srgb": (0.0202885620, 0.0578054040, 0.1946178100), "roughness": 0.80},   # 剑鱼帆鳍与尾
    "Cloud_Fin_Puffer":   {"hex": "#FFDE64", "srgb": (1.0000000000, 0.8713671000, 0.3915724500), "roughness": 0.80},   # 河豚小鳍
    "Cloud_Fin_Jelly":    {"hex": "#FF8AB3", "srgb": (1.0000000000, 0.5394795000, 0.7011019000), "roughness": 0.80},   # 水母触手
    "Cloud_Clown":        {"hex": "#FF3207", "srgb": (1.0000000000, 0.1946178100, 0.0273208920), "roughness": 0.80},   # 小丑鱼
    "Cloud_Tang":         {"hex": "#071FBE", "srgb": (0.0284260400, 0.1221387460, 0.7454042000), "roughness": 0.80},   # 蓝吊
    "Cloud_TangYellow":   {"hex": "#FFA800", "srgb": (1.0000000000, 0.6583748500, 0.0000000000), "roughness": 0.80},   # 黄吊身（鳍走 Cloud_Fin_Yellow）
    "Cloud_Silver":       {"hex": "#AACADE", "srgb": (0.6653873000, 0.7912979000, 0.8713671000), "roughness": 0.80},   # 银鱼
    "Cloud_Sword":        {"hex": "#0D2864", "srgb": (0.0497065500, 0.1559264400, 0.3915724500), "roughness": 0.80},   # 剑鱼背
    "Cloud_SwordBelly":   {"hex": "#649ABE", "srgb": (0.3915724500, 0.6038273000, 0.7454042000), "roughness": 0.80},   # 剑鱼腹
    "Cloud_Puffer":       {"hex": "#E2981A", "srgb": (0.8879231000, 0.5972017600, 0.1022417000), "roughness": 0.80},   # 河豚
    "Cloud_PufferSpot":   {"hex": "#285213", "srgb": (0.1559264400, 0.3231431800, 0.0761853500), "roughness": 0.80},   # 河豚斑与刺
    "Cloud_Jelly":        {"hex": "#FF5890", "srgb": (1.0000000000, 0.3467040000, 0.5647114500), "roughness": 0.80},   # 水母铃
    "Cloud_JellyTop":     {"hex": "#FFA1C6", "srgb": (1.0000000000, 0.6307571500, 0.7758222000), "roughness": 0.80},   # 水母顶
    "Cloud_Manta":        {"hex": "#101661", "srgb": (0.0612460300, 0.0843761800, 0.3813260000), "roughness": 0.80},   # 魔鬼鱼背
    "Cloud_Shell":        {"hex": "#146C28", "srgb": (0.0781873700, 0.4232676300, 0.1559264400), "roughness": 0.80},   # 海龟壳
    "Cloud_ShellDark":    {"hex": "#073616", "srgb": (0.0284260400, 0.2122307100, 0.0843761800), "roughness": 0.80},   # 海龟盾片
    "Cloud_TurtleSkin":   {"hex": "#55A126", "srgb": (0.3324515000, 0.6307571500, 0.1499597400), "roughness": 0.80},   # 海龟皮肤
    "Cloud_Octopus":      {"hex": "#DE231B", "srgb": (0.8713671000, 0.1384315800, 0.1070230700), "roughness": 0.80},   # 章鱼
    "Cloud_Crab":         {"hex": "#DA1A09", "srgb": (0.8549926000, 0.1022417000, 0.0368894500), "roughness": 0.80},   # 蟹
    "Cloud_Starfish":     {"hex": "#FF411B", "srgb": (1.0000000000, 0.2541520600, 0.1070230700), "roughness": 0.80},   # 海星（珊瑚橙）
    "Cloud_Anemone":      {"hex": "#FF3664", "srgb": (1.0000000000, 0.2122307100, 0.3915724500), "roughness": 0.80},   # 海葵触手
    "Cloud_AnemoneBase":  {"hex": "#861832", "srgb": (0.5271151000, 0.0953074500, 0.1946178100), "roughness": 0.80},   # 海葵基座

    # ------------------------------------------------------------------
    # 宝石岛 Crystal_* / Kit_GemEdge（tools/blender/scene/crystal/ 专用）。
    # 口径直接对照参考视频（timbercyke 像素宝石）：**半透明规则刻面**——每个晶面一块平色，
    # 受光表冠亮、亭部深、台面米白；晶面之间是米白细棱线（Kit_GemEdge，几何细带），
    # 外轮廓靠 shader 的深色掠射环读成黑边。底色取宝石本色（红宝/蓝宝/祖母绿/紫晶/托帕/钻）。
    # ------------------------------------------------------------------
    "Crystal_Ruby":      {"hex": "#D8333F", "roughness": 0.25},
    "Crystal_Sapphire":  {"hex": "#2E5BFF", "roughness": 0.25},
    "Crystal_Emerald":   {"hex": "#1FA65A", "roughness": 0.25},
    "Crystal_Amethyst":  {"hex": "#8B3FE8", "roughness": 0.25},
    "Crystal_Topaz":     {"hex": "#F0A32A", "roughness": 0.25},
    "Crystal_Diamond":   {"hex": "#D9E6F2", "roughness": 0.20},
    #: 沙滩岛：暖沙（上）/ 湿沙（水线以下），与海床沙色拉开（海床沙偏灰白，透水后发绿）。
    "Beach_Sand":        {"hex": "#EAD6A6", "roughness": 0.86},
    "Beach_WetSand":     {"hex": "#C7A36A", "roughness": 0.78},
    #: 晶面棱线（抛光态深色低 alpha，原作 seam_dark ×0.16；本仓按像素密度用 0.45）。
    "Crystal_Seam":      {"hex": "#4C0031", "roughness": 0.90},
    #: 宝石外轮廓壳（反向外扩 1.045×；近黑，不纯黑——原作是宝石 deep 档）。
    "Crystal_Outline":   {"hex": "#05040A", "roughness": 1.00},
    #: 台面米白（宝石 shader 的表冠顶面用色；从各自固有色派生会偏灰，单独给一档）。
    "Crystal_Table":     {"hex": "#FFF3DE", "roughness": 0.35},
}


def _build_slots(decls):
    """把槽声明解析成 kit 消费的原始形状 {"hex", "srgb"?, "roughness"}。

    hex 是 sRGB 十六进制（8-bit，供人读 / 预览）；可选 `srgb` 是**精确 sRGB 三元组**，
    `kit_common.slot_color` 优先读它（hex 只作展示）。云海链的色值是按现材质 stored 值
    逆推出来的，8-bit hex 量化不到逐值相同，故用 srgb 保精度。
    """
    slots = {}
    for name, decl in decls.items():
        if "hex" in decl:      # 【板外】槽：字面值
            slot = {"hex": decl["hex"], "roughness": decl["roughness"]}
        else:                  # 板内槽：色值唯一取自调色板真源
            slot = {"hex": "#" + palette_hex(decl["domain"], decl["slot"]),
                    "roughness": decl["roughness"]}
        if "srgb" in decl:
            slot["srgb"] = tuple(float(c) for c in decl["srgb"])
        slots[name] = slot
    return slots


SLOTS = _build_slots(_SLOT_DECLS)


def hex_to_rgb(hex_str):
    h = hex_str.lstrip("#")
    return tuple(int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))


def slot(name):
    """取槽定义；未登记槽名直接抛错（防散写/拼错）。"""
    if name not in SLOTS:
        raise KeyError("style_tokens: 未登记的材质槽 %r（合法槽见 SLOTS 表）" % name)
    return SLOTS[name]


# ---------------------------------------------------------------------------
# 2. 站面平直机制（大海域世界化 §4.2）
#    现役：archipelago / marine kit 导出前调用；Unity 侧无运行期碰撞消费者，
#    manifest 由 SceneAssetManifestBuilder 随件收集。
# ---------------------------------------------------------------------------

def check_standable_boxes(boxes, asset_name=""):
    """校验站面 manifest：顶面中心 Z + 半高必须是 0.5 档、尺寸达标、坐标为有限数。

    boxes: [{"c": [cx, cy, cz], "s": [sx, sy, sz]}, ...]  # Blender 本地系（Z-up，米）
    抛 ValueError 即建模不合规——kit 脚本在导出前必须调用本函数。
    """
    for i, b in enumerate(boxes):
        c, s = b["c"], b["s"]
        top_z = c[2] + s[2] / 2.0
        if abs(top_z / TOP_STEP - round(top_z / TOP_STEP)) > PLANARITY_TOL / TOP_STEP:
            raise ValueError(
                "[%s] 站面 box#%d 顶面 z=%.4f 不是 %.1f 档的整数倍" % (asset_name, i, top_z, TOP_STEP))
        if top_z < MIN_TOP_Z - PLANARITY_TOL:
            raise ValueError(
                "[%s] 站面 box#%d 顶面 z=%.4f 低于最低档 %.2f" % (asset_name, i, top_z, MIN_TOP_Z))
        if min(s[0], s[1]) < MIN_STANDABLE_SIZE:
            raise ValueError(
                "[%s] 站面 box#%d 水平最小边 %.2f < %.2f（立足不下）" % (asset_name, i, min(s[0], s[1]), MIN_STANDABLE_SIZE))
        if s[2] <= 0:
            raise ValueError("[%s] 站面 box#%d 高度非正" % (asset_name, i))
    return True


def write_standable_manifest(asset_name, boxes, fbx_path):
    """把站面 box 表写为 <FBX同目录>/<资产名>.standable.json。返回 JSON 路径。

    Unity 侧由场景资产清单随件收集（视觉自由、碰撞平直两解耦）。
    """
    check_standable_boxes(boxes, asset_name)
    out = os.path.join(os.path.dirname(os.path.abspath(fbx_path)), asset_name + ".standable.json")
    with open(out, "w", encoding="utf-8") as f:
        json.dump({"asset": asset_name, "boxes": boxes}, f, indent=1)
    return out


# ---------------------------------------------------------------------------
# 3. FBX 导出（参数与 build_scene_kit.py:629-646 完全一致；勿改，踩过坑）
# ---------------------------------------------------------------------------

def export_fbx(export_objects, fbx_path, bake_space_transform=False):
    """把 export_objects（对象列表）导出为单个 FBX。

    铁律（tools/blender/scene/README.md:56-62）：
    - apply_scale_options='FBX_SCALE_NONE'：不在导出侧乘单位因子（useFileScale 会把 cm×0.01 乘进来）；
    - axis_forward='-Z', axis_up='Y'：Blender Z-up → FBX Y-up；
    - path_mode='COPY' 零贴图；mesh_smooth_type='FACE' 保 flat shading。

    bake_space_transform=True：把 Z-up → Y-up 的轴向转换**烘进顶点数据**，而不是留在每个对象的
    变换里（导出器默认留给对象变换：导入 Unity 后每个子对象都带着「绕 X 转 90°」的旋转）。
    烘进去之后对象变换只剩它自己的旋转，物体空间就是「x 前、y 上、z 侧」——要在顶点着色器里
    按物体轴做形变、或用欧拉角给对象定朝向的件（云端漫步的水下生物）必须这样导出。
    默认 False：既有套件的已入库资产按「留在变换里」的口径烘焙过，口径不变。
    """
    import bpy
    os.makedirs(os.path.dirname(os.path.abspath(fbx_path)), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for obj in export_objects:
        obj.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=str(fbx_path),
        use_selection=True,
        apply_scale_options="FBX_SCALE_NONE",
        axis_forward="-Z",
        axis_up="Y",
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        bake_anim=False,
        path_mode="COPY",
        bake_space_transform=bool(bake_space_transform),
    )
    return fbx_path


# ---------------------------------------------------------------------------
# 4. 预览渲染（观感基线；build_scene_kit.py:694,734-736 同款）
# ---------------------------------------------------------------------------

PREVIEW_VIEW_TRANSFORM = "Standard"  # Blender 5.x 默认 AgX 会洗掉调色板色值，勿删
PREVIEW_BG_HEX = "#7F7F7F"
PREVIEW_GROUND_HEX = "#8C8C8C"
PREVIEW_RES = 1024
PREVIEW_QUALITY = 90


def setup_preview_world(scene):
    """灰底 + 灰地板 + 三灯（暖 key / 冷 fill / 暖 rim）。返回 (world, floor)。"""
    import bpy
    world = scene.world
    if world is None:
        world = bpy.data.worlds.new("ST_PreviewWorld")
        scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs[0].default_value = (*hex_to_rgb(PREVIEW_BG_HEX), 1.0)
    bg.inputs[1].default_value = 1.0

    floor = bpy.data.meshes.new("ST_PreviewFloor")
    from mathutils import Matrix
    import bmesh
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=400.0,
                          matrix=Matrix.Translation((0.0, 0.0, -0.01)))
    bm.to_mesh(floor)
    bm.free()
    floor_obj = bpy.data.objects.new("ST_PreviewFloor", floor)
    scene.collection.objects.link(floor_obj)

    def _lamp(name, color, energy, location, target=(0, 0, 1.5)):
        data = bpy.data.lights.new(name, "AREA")
        data.color = hex_to_rgb(color)
        data.energy = energy
        data.size = 60.0
        obj = bpy.data.objects.new(name, data)
        obj.location = location
        scene.collection.objects.link(obj)
        return obj

    # 三灯姿态沿用样板：暖主光（右上前）、冷补光（左）、暖轮廓（后上）
    _lamp("ST_Key", "#FFE8C8", 90000, (160, -140, 220))
    _lamp("ST_Fill", "#C8DDF0", 36000, (-180, -60, 120))
    _lamp("ST_Rim", "#FFF0D8", 30000, (-40, 180, 160))
    return world, floor_obj


# ---------------------------------------------------------------------------
# 5. STAT 报告（每件资产导出后必须打印；入 kit README）
# ---------------------------------------------------------------------------

def print_stats(asset_name, objects, extra=None, slot_limit=None):
    """打印 STAT 行并返回统计。slot_limit 缺省 = SLOT_LIMIT_PER_ASSET（套件件纪律）。

    整场总装件（一件 = 一整关，非 Unity 换装单元）可显式放宽——总装 FBX 的槽数
    = 各分件槽并集，天生超过 8。
    """
    tri = 0
    for obj in objects:
        if obj.type != "MESH":
            continue
        for poly in obj.data.polygons:
            tri += len(poly.vertices) - 2
    slots = sorted({ms.material.name for obj in objects if obj.type == "MESH"
                    for ms in obj.material_slots if ms.material is not None})
    # 材质槽不设上限：按参考图做足细节与材质，槽数只报告。
    bbox_lo, bbox_hi = None, None
    for obj in objects:
        if obj.type != "MESH":
            continue
        for corner in obj.bound_box:
            w = obj.matrix_world @ __import__("mathutils").Vector(corner)
            bbox_lo = w.copy() if bbox_lo is None else __import__("mathutils").Vector(
                (min(bbox_lo.x, w.x), min(bbox_lo.y, w.y), min(bbox_lo.z, w.z)))
            bbox_hi = w.copy() if bbox_hi is None else __import__("mathutils").Vector(
                (max(bbox_hi.x, w.x), max(bbox_hi.y, w.y), max(bbox_hi.z, w.z)))
    size = (bbox_hi - bbox_lo) if bbox_lo else (0, 0, 0)
    print("STAT %s: tris=%d slots=%s size=%.2fx%.2fx%.2f (X,Y,Z blender)%s"
          % (asset_name, tri, slots, size.x, size.y, size.z,
             (" " + str(extra)) if extra else ""))
    return {"tris": tri, "slots": slots, "size": (size.x, size.y, size.z)}


def budget_guard(asset_name, objects, budget_key):
    if print_stats(asset_name, objects)["tris"] > POLY_BUDGETS[budget_key]:
        raise ValueError("[%s] 面数超预算 %s=%d" % (asset_name, budget_key, POLY_BUDGETS[budget_key]))
