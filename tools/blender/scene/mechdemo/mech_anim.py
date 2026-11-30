# -*- coding: utf-8 -*-
"""mech_anim.py —— `PixelartMechAnim` 展示场：红警建筑式“本体常规循环动作”的笨重机关。

创始人 2026-11-29 口径：要的是冲压机那种笨重地一压一停一抬、碉堡开盖→升起→停一会→收回→关盖
这类“场景物体本来的常规行为”；形体必须有参考图那种经典机械 Chamfer——厚板、宽 45° 切角、
黑槽夹层、内凹面板、四角沉头螺栓孔，机械要有厚重感。

件（都是建筑体量，6～12 m 宽、6～10 m 高）：
  冲压线（辊道步进送料 → 滑块加速砸下 → 停留 → 抬起 → 出料）
  开合碉堡（双开门翻起 → 炮塔从黑井升起 → 左右扫射 → 缩回 → 关门）
  战车工厂（分段卷帘门往上卷 → 运兵车开出 → 门关 → 升降台整车沉入甲板）
  精炼厂（翻斗车沿陡轨上升 → 料斗上方翻倒卸矿 → 下降；炉筒持续回转）
  雷达塔（厚碟面扫描 + 顶灯闪烁）
  冷却塔（六叶风扇 + 周期蒸汽）

配色体系（创始人 2026-11-30：方案可以有好几种，但不许每件一个特例）：
  - 色板封闭：5 个烤漆主色（信号红 / 出租车黄 / 钴蓝 / 翡翠绿 / 工业橙）+ 冷银骨架 + 黑槽
    + 奶油面板 + 青蓝自发光。同类材质永远同色（切角 = 银、夹层 = 黑、盖板 = 奶油、警示 = 黄黑）。
  - 红蓝留给阵营：场景大件不拿它们做主体，只做按钮 / 灯 / 阵营标这类小点缀。
  - 方案 = 功能类：重工业（黄）/ 热工（橙）/ 军电（绿）。颜色跟件的功能走，不跟地图走。
  - 每件约 60% 中性（银切角 + 深灰结构 + 奶油盖板 + 黑槽）/ 30% 方案主体漆 / 10% 点缀。

形体：一个壳体 = 一个轮廓（`housing`）。底切角 / 直壁 / 黑夹层 / 盖 / 顶切角是同一个壳的段，
共用一套角切平面（角部 45° 斜面上下贯通）；只有主体边有宽切角（0.2～0.45），细节（门框、
机组、护角、垫块、警示条）一律锐边（≤0.02）；颜色长在壳的面上，不另贴盒子。
【索引】chamfer_rect 的 8 点是角点、边点交替，直侧面 = (1,3,5,7)，四角斜面 = (0,2,4,6)。

每个可动件是独立节点、原点 = 转轴 / 枢轴；静态件导出时烘变换，`Anim_*` 不烘。
"""

import math

import bpy
from mathutils import Matrix, Vector

import kit_common as K
import mech_kit as MK
from mech_kit import bevel_box, hazard_plate_oriented

TAU = math.pi * 2.0
BODY, BEVEL, DARK, BLACK, LID = ("ME_SilverDark", "ME_Silver", "ME_Gunmetal",
                                 "ME_Groove", "ME_Cream")
# 配色方案（功能类）：主体漆色
INDUSTRY, THERMAL, DEFENSE = "ME_Yellow", "ME_Orange", "ME_Green"
# 循环周期（秒）。四条时间线的最小公倍周期 41.6 s = scene_qa 扫掠审计的采样范围。
PRESS_PERIOD, BUNKER_PERIOD, FACTORY_PERIOD, REFINERY_PERIOD = 5.2, 10.4, 16.0, 8.0
STEAM_PERIOD = 3.2


# ---------------------------------------------------------------------------
# 0. 壳体构件（一体化 Chamfer：一个壳一个轮廓）
# ---------------------------------------------------------------------------
def _obj(m, name, at, yaw=0.0):
    obj = m.to_object(name)
    K.finish(obj, weld=True, smooth_all=False)
    obj.location = at
    obj.rotation_euler = (0, 0, yaw)
    return obj


def _ring(hx, hy, corner, inset, z):
    """壳体在高度 z 的 8 点环：inset = 相对轮廓的内缩（负 = 外挑），角切随内缩等量缩放。"""
    hx_i, hy_i = hx - inset, hy - inset
    c = max(0.02, min(corner - inset, hx_i * 0.9, hy_i * 0.9))
    return [(x, y, z) for x, y in MK.chamfer_rect(hx_i, hy_i, c)]


def _st(z, inset, mat, corner=None, sides=None):
    """壳体环站：z / 内缩 / 该站以上直侧面材质 / 角面材质 / 单面覆盖 {面号: 材质}。"""
    return (z, inset, mat, mat if corner is None else corner, dict(sides or {}))


def _add_groups(m, verts, groups, at=(0, 0, 0), rz=0.0):
    """共享顶点的多材质网格并入累加器：整块是一个连通网格，材质按面分组。

    【为什么要共享顶点】`to_object` 会按连通块重算法线朝外；一条材质带单独 add 一次就是一个
    孤立面片，开放壳的孤立面会被重算翻掉（门板顶面翻成朝下、井壁翻成朝外；Unity 的 toon 对
    背面给背光色，看着就是发灰不是黑）。封闭壳 + 单一连通块，重算才可靠。"""
    base = None
    for mat, faces in groups.items():
        if base is None:
            base = m.add(verts, faces, at=at, rz=rz, mat=mat, smooth=False)
            continue
        m._slot(mat)
        for f in faces:
            m.faces.append(tuple(base + i for i in f))
            m.face_mat.append(mat)
            m.face_smooth.append(False)
    return base


def housing(m, hx, hy, corner, stations, at=(0, 0, 0), top_mat=None,
            well=None, bottom_mat=None, skip=()):
    """一体化壳体（封闭）：一组环站自下而上扫出整个侧面 + 顶面 + 底面，可选顶面开井。

    - 全壳共用一套角切平面：各层（墙 / 黑夹层 / 盖）按同一 inset 缩放，角部 45° 斜面上下贯通；
    - 相邻站内缩不变 = 直带；内缩随 z 等量变化 = 45° 切角带；相邻站 z 相同 = 水平台阶面
      （内缩变大 = 朝上的台肩，变小 = 朝下的挑檐底）；**站的材质给的是它上面那段**；
    - 直侧面号 +X=1、+Y=3、−X=5、−Y=7，角面号 0/2/4/6；`sides` 可单独漆某一面；
    - well = (半宽, 半深, 井底 z, 井材质)：顶面开矩形井，井壁朝井内、井底朝上，井穿过壳底；
    - skip = ((环段号, 面号), ...)：这些面不生成——给壳体开真门洞（门后放 `cup` 做内舱）。
    at = 底面中心（z 以此为 0）。相邻站不能同 z 同内缩（零面积面会让 to_object 报错）。"""
    rings = [_ring(hx, hy, corner, st[1], st[0]) for st in stations]
    verts = [p for ring in rings for p in ring]

    def v(ring_i, k):
        return ring_i * 8 + (k % 8)

    groups = {}

    def put(mat, face):
        groups.setdefault(mat, []).append(face)

    for i in range(len(stations) - 1):
        _, _, mat, corner_mat, sides = stations[i]
        for k in range(8):
            if (i, k) in skip:
                continue
            face = (v(i, k), v(i, k + 1), v(i + 1, k + 1), v(i + 1, k))
            put(corner_mat if k % 2 == 0 else sides.get(k, mat), face)
    last, first = len(stations) - 1, 0
    top_mat = stations[-1][2] if top_mat is None else top_mat
    bottom_mat = stations[0][2] if bottom_mat is None else bottom_mat
    if well is None:
        put(top_mat, tuple(v(last, k) for k in range(8)))
        put(bottom_mat, tuple(v(first, k) for k in reversed(range(8))))
    else:
        hx_i, hy_i, z_floor, well_mat = well
        inner = MK.chamfer_rect(hx_i, hy_i, 0.02)
        z_top, z_bot = stations[-1][0], stations[0][0]
        verts += ([(x, y, z_top) for x, y in inner] + [(x, y, z_floor) for x, y in inner]
                  + [(x, y, z_bot) for x, y in inner])
        it, ib, io = last + 1, last + 2, last + 3          # v() 吃的是环号，不是顶点号
        for k in range(8):
            put(top_mat, (v(last, k), v(last, k + 1), v(it, k + 1), v(it, k)))      # 顶面环，朝上
            put(well_mat, (v(it, k), v(it, k + 1), v(ib, k + 1), v(ib, k)))        # 井壁，朝井内
            put(well_mat, (v(io, k), v(io, k + 1), v(first, k + 1), v(first, k)))   # 底面环，朝下
        put(well_mat, tuple(v(ib, k) for k in range(8)))                            # 井底，朝上
    return _add_groups(m, verts, groups, at=at)


def heavy_box(m, size, at=(0, 0, 0), corner=0.35, top=0.26, bottom=0.12,
              body=BODY, bevel=BEVEL, face_mat=None, corner_mat=None, rz=0.0):
    """厚板盒（底板 / 基座 / 小件用）：八边形平面（四角 45° 切角）+ 上下宽 45° 切角。at = 底面中心。

    直侧面 body、上下切角面 bevel、顶面 face_mat（默认同 body）、四角斜面 corner_mat
    （默认同 bevel）。大件主体用 `housing`，别拿几个 heavy_box 叠成一个壳。"""
    sx, sy, sz = size
    hx, hy = sx / 2.0, sy / 2.0
    b = max(0.01, min(bottom, sz * 0.45, hx * 0.45, hy * 0.45))
    t = max(0.01, min(top, sz * 0.45, hx * 0.45, hy * 0.45))
    c = max(0.02, min(corner, hx * 0.9, hy * 0.9))
    face_mat = body if face_mat is None else face_mat
    corner_mat = bevel if corner_mat is None else corner_mat
    housing(m, hx, hy, c, [_st(0.0, b, bevel), _st(b, 0.0, body, corner_mat),
                           _st(sz - t, 0.0, bevel, corner_mat), _st(sz, t, bevel)],
            at=at, top_mat=face_mat, bottom_mat=body)


def heavy_frame(m, w, d, bar, h, at=(0, 0, 0), top=0.24, bottom=0.06,
                body=BODY, bevel=BEVEL, face_mat=None):
    """带内凹井的厚框：两根横梁通长（两端成八角）+ 两根纵梁夹在中间（短 2 cm 防共面）。
    外沿 = 宽切角，内沿 = 锐边；井口 = (w - 2 bar) × (d - 2 bar)。"""
    face_mat = body if face_mat is None else face_mat
    heavy_box(m, (w, bar, h), (at[0], at[1] - d / 2 + bar / 2, at[2]),
              bar * 0.45, top, bottom, body, bevel, face_mat)
    heavy_box(m, (w, bar, h), (at[0], at[1] + d / 2 - bar / 2, at[2]),
              bar * 0.45, top, bottom, body, bevel, face_mat)
    for s in (-1, 1):
        heavy_box(m, (bar, d - 2 * bar - 0.02, h),
                  (at[0] + s * (w / 2 - bar / 2), at[1], at[2]),
                  0.04, top, bottom, body, bevel, face_mat)


def corner_bolt(m, at, r=0.24, ring=BEVEL):
    """沉头大螺栓孔：黑盘 + 亮环，贴在面上（抬高 1 cm 防共面）。"""
    m.lathe([(0.0, 0.0), (r, 0.0), (r, 0.03), (0.0, 0.03)], seg=14, mat=BLACK,
            at=(at[0], at[1], at[2] + 0.01))
    m.torus(r * 0.72, r * 0.2, seg=14, sides=5, mat=ring,
            at=(at[0], at[1], at[2] + 0.05))


def _wheel_x(m, x0, x1, y, z, r, tyre="ME_Rubber", hub=BEVEL):
    """沿 X 轴的轮子（胎 + 轮毂）。"""
    m.tube([(x0, y, z), (x1, y, z)], r, seg=12, mat=tyre, smooth=True)
    m.tube([(x0 - 0.02, y, z), (x1 + 0.02, y, z)], r * 0.5, seg=10, mat=hub,
           smooth=True)


# ---------------------------------------------------------------------------
# 1. 冲压线（重工业方案：黄漆 + 黑警示 + 冷银结构）
#
# 机构净空（Blender 局部坐标，原点 = 底板中心）：
#   料箱 1.3×0.9×0.36，底面走辊道：辊子顶 1.59 → 料箱底 1.60；
#   进料 = 架空料仓（真开口朝下），料箱从仓口掉到辊道上；出料 = 真井口框，料箱落进井里（井底在 30°
#   视线以下）再消失；滑块压到“压扁后的料箱顶”上方 8 mm 就停，料箱压缩量跟随滑块底面。
# ---------------------------------------------------------------------------
PRESS_MIRROR = -1.0        # 摆位用：进料端朝 +X（精炼厂），出料端朝 -X（工厂）
PRESS_STATIONS = ((-4.1, 0.0, 1.60), (-2.6, 0.0, 1.60), (0.0, 0.0, 1.60),
                  (2.3, 0.0, 1.60), (4.1, 0.0, 1.60))      # 料箱五站位的机器局部坐标
BILLET_SIZE = (1.3, 0.9, 0.36)
BILLET_SQUASH_Z = 0.45                                           # 压扁后高度系数
PRESS_RAM_DROP = 1.87                                            # 滑块行程
PRESS_RAM_BOTTOM = -0.96                                         # 滑块底面（相对滑块原点）
PRESS_HOPPER_RISE = 0.65         # 新料箱从料仓口落到辊道的高度
PRESS_WELL_DROP = 1.04           # 料箱落进出料井的深度（井底在 30° 视线以下）


def press_stations():
    return [Vector((PRESS_MIRROR * x, y, z)) for x, y, z in PRESS_STATIONS]


def mirror_x(objs, origin):
    """整件沿 X 镜像（网格翻面 + 节点绕机关原点反射）：摆位时让进料端 / 出料端对调，不改建模代码。
    网格顶点是机关局部坐标，直接取反；节点位置是世界坐标，要绕 x = origin.x 这张面反射。"""
    import bmesh
    for o in objs:
        bm = bmesh.new()
        bm.from_mesh(o.data)
        for v in bm.verts:
            v.co.x = -v.co.x
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
        bm.to_mesh(o.data)
        bm.free()
        o.location.x = 2.0 * origin[0] - o.location.x


def cup(m, hx, hy, h, wall, depth, at, opening="down", body=BODY, bevel=BEVEL,
        lid=LID, inner=BLACK, corner=0.12):
    """带真开口的空腔件（料仓 / 装矿漏斗 / 厂房内舱）：封闭壳体，顶面开井，整体翻转后开口朝下
    （或朝 -Y / ±X）。腔壁朝腔内、腔底朝开口，法线靠“单一连通封闭壳”保证不被重算翻掉。
    返回的几何在局部坐标里：at = 封闭端（背面）的中心，轴向沿 opening 方向伸出 h。"""
    local = K.Surf()
    wx, wy = wall if isinstance(wall, (tuple, list)) else (wall, wall)
    ix, iy = hx - wx, hy - wy
    ch = min(0.1, h * 0.1)
    housing(local, hx, hy, corner, [_st(0.0, ch, bevel), _st(ch, 0.0, body), _st(h, 0.0, lid)],
            top_mat=lid, well=(ix, iy, h - depth, inner))
    rots = {"down": (math.pi, "X"), "-Y": (math.pi / 2, "X"),
            "+X": (math.pi / 2, "Y"), "-X": (-math.pi / 2, "Y")}
    angle, axis = rots[opening]
    K.append_mesh(m, local, Matrix.Translation(Vector(at)) @ Matrix.Rotation(angle, 4, axis))
    return (ix, iy)


def part_press(name="Anim_Press", at=(0, 0, 0)):
    """龙门柱沿 Y 两侧（间距 ±2.6 保证 45° 镜头看进去滑块完整）+ 一体化三明治横梁 + 液压缸；
    辊道贯穿龙门：左辊道伸到架空料仓底下，右辊道接到出料井框。"""
    m = K.Surf()
    heavy_box(m, (10.5, 7.0, 0.5), (0.125, 0, 0), 0.5, 0.08, 0.12, DARK, BODY, DARK)
    # 砧座 = 一个壳（底切角 / 直壁 / 顶切角）；模具、警示是贴在面上的平板
    housing(m, 1.8, 1.1, 0.3, [_st(0.5, 0.10, BEVEL), _st(0.60, 0.0, DARK),
                               _st(1.32, 0.0, BEVEL), _st(1.50, 0.18, DARK)],
            top_mat=BODY)
    bevel_box(m, (1.8, 1.3, 0.07), (0, 0, 1.5), 0.02, BLACK)
    hazard_plate_oriented(m, 2.4, 0.34, (0, -1.11, 0.72), (0, -1, 0), stripe=0.3)
    # 龙门柱 = 黄漆壳，顶上直接扎进横梁（没有自己的切角环）；柱脚黄黑警示条；内侧黑导轨 + 亮轨条
    for s in (-1, 1):
        housing(m, 0.75, 0.7, 0.4, [_st(0.5, 0.12, BEVEL), _st(0.62, 0.0, INDUSTRY),
                                    _st(5.5, 0.0, INDUSTRY)], at=(0, s * 2.6, 0))
        hazard_plate_oriented(m, 0.7, 0.9, (0, s * 3.31, 1.25), (0, s, 0), stripe=0.3)
        bevel_box(m, (0.56, 0.08, 4.2), (0, s * 1.89, 0.8), 0.02, BLACK)
        for sx in (-1, 1):
            bevel_box(m, (0.1, 0.16, 4.2), (sx * 0.42, s * 1.86, 0.8), 0.02, BEVEL)
    # 横梁 = 一个壳：梁（底切角）→ 黑夹层 → 盖 → 顶切角；四角螺栓 + 液压缸
    housing(m, 1.2, 3.9, 0.5, [
        _st(5.5, 0.12, BEVEL), _st(5.62, 0.0, BODY),
        _st(6.50, 0.0, BODY), _st(6.50, 0.12, BLACK),
        _st(6.72, 0.12, BLACK), _st(6.72, 0.0, BODY),
        _st(7.08, 0.0, BEVEL), _st(7.30, 0.22, BEVEL),
    ], top_mat=LID)
    for sx in (-1, 1):
        for sy in (-1, 1):
            corner_bolt(m, (sx * 0.7, sy * 3.5, 7.3), 0.2)
    m.lathe([(0.0, 0.0), (0.82, 0.0), (0.82, 0.12), (0.7, 0.2), (0.7, 0.95),
             (0.0, 1.0)], seg=18, mat=BEVEL, smooth=True, at=(0, 0, 7.3))
    m.torus(0.74, 0.09, seg=18, sides=6, mat=THERMAL, at=(0, 0, 7.56))
    m.lathe([(0.0, 0.0), (0.52, 0.0), (0.5, 0.18), (0.3, 0.32), (0.0, 0.36)],
            seg=16, mat="ME_Red", smooth=True, at=(0, 0, 8.3))
    # 辊道：左段从料仓底下一直接到砧座，右段从砧座伸到出料井框的边框上（不伸进井口）。辊子顶 1.59，料箱底 1.60
    for x0, length in ((-3.35, 3.2), (2.375, 1.25)):
        heavy_box(m, (length, 1.5, 1.0), (x0, 0, 0.5), 0.12, 0.06, 0.04, BODY, BEVEL, BODY)
        bevel_box(m, (length - 0.2, 1.1, 0.06), (x0, 0, 1.5), 0.02, BLACK)
        count = int(length / 0.32) + 1
        for k in range(count):
            x = x0 - length / 2 + 0.16 + k * (length - 0.32) / (count - 1)
            m.tube([(x, -0.56, 1.5), (x, 0.56, 1.5)], 0.09, seg=8, mat=BEVEL, smooth=True)
    # 进料：架空料仓（开口朝下，腔 1.5×1.1，仓口 z=2.2），四条腿落在底板上，横梁托住仓沿
    cup(m, 0.85, 0.75, 1.2, 0.10, 1.0, (-4.1, 0.0, 3.4))
    hazard_plate_oriented(m, 1.3, 0.24, (-4.1, -0.76, 2.6), (0, -1, 0), stripe=0.2)
    for sx in (-1, 1):
        bevel_box(m, (0.14, 2.0, 0.14), (-4.1 + sx * 0.83, 0, 2.12), 0.02, DARK)
        for sy in (-1, 1):
            m.tube([(-4.1 + sx * 0.83, sy * 0.93, 0.5), (-4.1 + sx * 0.83, sy * 0.93, 2.26)],
                   0.09, seg=8, mat=DARK, smooth=True)
    # 出料：真井口框（井 2.0×1.4，压扁后的料箱 1.69 四边各留 1 cm 以上）+ 黑井底；料箱落进井里
    heavy_frame(m, 2.4, 2.0, 0.3, 1.0, (4.1, 0, 0.5), 0.08, 0.04, BODY, BEVEL, BODY)
    bevel_box(m, (1.8, 1.4, 0.05), (4.1, 0, 0.5), 0.02, BLACK)
    base = _obj(m, name + "_Base", at)

    # 滑块：原点 = 顶面中心（液压杆从原点向上伸进横梁）。一个壳：橙色底切角 → 下板 → 黑夹层 →
    # 上板 → 顶切角
    ram = K.Surf()
    housing(ram, 0.8, 1.5, 0.14, [
        _st(-0.96, 0.10, THERMAL), _st(-0.86, 0.0, DARK),
        _st(-0.60, 0.0, DARK), _st(-0.60, 0.05, BLACK),
        _st(-0.40, 0.05, BLACK), _st(-0.40, 0.0, BODY),
        _st(-0.12, 0.0, BEVEL), _st(0.0, 0.12, BEVEL),
    ], top_mat=LID)
    ram.tube([(0, 0, 0.0), (0, 0, 3.2)], 0.27, seg=12, mat=BEVEL, smooth=True)
    ram.torus(0.3, 0.06, seg=12, sides=5, mat=THERMAL, at=(0, 0, 0.25))
    hazard_plate_oriented(ram, 1.2, 0.2, (0, -1.51, -0.82), (0, -1, 0), stripe=0.22)
    parts = [base, _obj(ram, name + "_Ram", (at[0], at[1], at[2] + 4.6))]

    for i in range(4):
        bm = K.Surf()
        heavy_box(bm, BILLET_SIZE, (0, 0, 0), 0.12, 0.07, 0.05, THERMAL, INDUSTRY, "ME_Red")
        x, y, z = PRESS_STATIONS[i]
        parts.append(_obj(bm, name + "_Billet_%d" % i, (at[0] + x, at[1] + y, at[2] + z)))

    for i, (x, y, z) in enumerate(((0.0, -1.3, 1.95), (1.45, 0.5, 1.95))):
        sm = K.Surf()
        sm.sphere(0.42, at=(0, 0, 0), seg=14, rings=8, mat=LID, smooth=True)
        parts.append(_obj(sm, name + "_Steam_%d" % i, (at[0] + x, at[1] + y, at[2] + z)))
    return parts


# ---------------------------------------------------------------------------
# 2. 开合碉堡（军电方案：翡翠绿 + 冷银 + 黑井；外形 = 参考图：两块黑面板就是前后两扇盖）
#
# 机构净空（Blender 局部坐标）：
#   井 3.8×3.8（半宽 / 半深 1.9）；炮塔轴心偏 +Y 0.20、车体 1.9×1.2：扫射 ±32° 再后坐 0.15 时车体后角
#   到 y 1.31，离竖起的盖板前脸（y 1.39）还有 0.08；炮口离井前壁 0.25；
#   盖板四边离井壁 0.03～0.09；铰链轴在井沿内缘的顶棱 (y 1.9, z 2.1)，离后扇自己的后缘顶棱 0.21；
#   开盖后两扇竖在炮塔背后；闪光原点在炮口正前方 0.1 m。
# ---------------------------------------------------------------------------
BUNKER_DOOR_OPEN = 90.0                          # 开盖：两扇一起绕后铰链向后掀到竖直
BUNKER_DOOR_FOLD = 180.0                          # 开盖：前扇先对折叠到后扇上的角度
# 铰链 = 井沿内缘的顶棱（基座上有一根黑铰链轴）。面板内凹（顶面 1.91），铰链若放在面板自己的棱上，
# 叠起来 0.33 m 厚的门板一竖起来后上角就会落进井沿的盖板里；放在盖板顶面高度、掀到竖直，
# 叠层底边正好搁在盖板顶面上。
BUNKER_HINGE_BACK = (0.0, 1.9, 2.1)
BUNKER_HINGE_FOLD = (0.0, 0.0, 1.92)              # 折页 = 中缝处、后扇顶面上 1 cm（防共面，小于 1 艺术像素）
BUNKER_SWEEP = 32.0
BUNKER_TURRET_AT = (0.0, 0.20, -0.7)               # 炮塔缩回位（相对机关原点）
BUNKER_RISE = 2.0
BUNKER_FLASH_AT = (0.0, -2.25, 1.25)                 # 闪光原点（相对炮塔原点）


def part_bunker(name="Anim_Bunker", at=(0, 0, 0)):
    m = K.Surf()
    heavy_box(m, (6.0, 6.0, 0.3), (0, 0, 0), 0.5, 0.08, 0.06, DARK, BODY, DARK)
    # 一个壳：下板（底切角 + 直壁）→ 黑夹层 → 绿厚框 → 顶切角。角切平面全程共用。
    # 井（炮塔藏在这里）与壳体同一个网格；盖关上就是参考图的内凹黑面板。
    housing(m, 2.9, 2.9, 0.8, [
        _st(0.3, 0.14, BEVEL), _st(0.44, 0.0, DARK),
        _st(0.9, 0.0, DARK), _st(0.9, 0.2, BLACK),
        _st(1.2, 0.2, BLACK), _st(1.2, 0.0, DEFENSE),
        _st(1.78, 0.0, BEVEL), _st(2.1, 0.32, BEVEL),
    ], top_mat=DEFENSE, well=(1.9, 1.9, -1.6, BLACK))
    # 井底举升柱：顶面离缩回的炮塔底 2 cm
    m.lathe([(0.0, 0.0), (0.5, 0.0), (0.5, 0.86), (0.0, 0.86)], seg=16, mat=BLACK,
            smooth=True, at=(0, BUNKER_TURRET_AT[1], -1.58))
    for sx in (-1, 1):
        for sy in (-1, 1):
            corner_bolt(m, (sx * 2.22, sy * 1.2, 2.1), 0.2)
    # 正面：警示条 + 卡扣；两端：提手槽
    hazard_plate_oriented(m, 1.6, 0.3, (0.0, -2.91, 0.5), (0, -1, 0), stripe=0.3)
    bevel_box(m, (1.0, 0.12, 0.34), (0.0, -2.93, 1.3), 0.02, BLACK)
    for s in (-1, 1):
        bevel_box(m, (0.12, 1.4, 0.34), (s * 3.01, 0, 1.35), 0.02, BLACK)

    # 铰链轴：横在井沿内缘顶棱上的黑圆杆，后扇就绕它掀
    m.tube([(-1.9, BUNKER_HINGE_BACK[1], BUNKER_HINGE_BACK[2]),
            (1.9, BUNKER_HINGE_BACK[1], BUNKER_HINGE_BACK[2])], 0.08, seg=8, mat=BLACK,
           smooth=True)
    base = _obj(m, name + "_Base", at)

    # 双开盖（前后两扇，向后掀）：关上 = 参考图的内凹黑面板（面板顶面离井口 0.19，两扇齐平）。
    # 后扇原点 = 铰链轴（井沿内缘顶棱，在它自己后缘顶棱的后上 0.21）；前扇原点 = 中缝处的折页
    # （叠起来正好搁在后扇顶面上）。打开：前扇先对折 180° 叠到后扇上，两扇一起绕铰链向后掀到竖直，
    # 站在炮塔背后——镜头在 -Y/+X 侧，门板不挡炮塔。
    # 面板上不放螺栓：对折后两面相贴，凸起的螺栓头会顶进对面。
    parts = [base]
    for tag, hinge in (("B", BUNKER_HINGE_BACK), ("F", BUNKER_HINGE_FOLD)):
        dm = K.Surf()
        back = tag == "B"
        heavy_box(dm, (3.74, 1.81, 0.32),
                  (0.0, -0.995 if back else -0.905, -0.51 if back else -0.32), 0.3, 0.12, 0.12,
                  DEFENSE, BEVEL, BLACK)
        parts.append(_obj(dm, name + "_Door_" + tag,
                          (at[0] + hinge[0], at[1] + hinge[1], at[2] + hinge[2])))

    # 炮塔：原点 = 底座中心；车体 1.9×1.2（扫射时后角不碰竖起的盖板），缩回时炮管整根在井里
    tm = K.Surf()
    tm.lathe([(0.0, 0.0), (0.9, 0.0), (0.9, 0.7), (0.8, 0.8), (0.0, 0.8)], seg=16,
             mat=BEVEL, smooth=True)
    tm.torus(0.9, 0.08, seg=16, sides=5, mat=BLACK, at=(0, 0, 0.72))
    heavy_box(tm, (1.9, 1.2, 0.9), (0, 0.05, 0.8), 0.3, 0.16, 0.1, DEFENSE, BEVEL, LID)
    bevel_box(tm, (1.7, 1.0, 0.2), (0, 0.05, 1.06), 0.02, BLACK)
    for sx in (-1, 1):
        tm.tube([(sx * 0.42, -0.7, 1.25), (sx * 0.42, -1.7, 1.25)], 0.13, seg=10,
                mat=BEVEL, smooth=True)
        tm.tube([(sx * 0.42, -1.7, 1.25), (sx * 0.42, -1.85, 1.25)], 0.19, seg=10,
                mat=DARK, smooth=True)
    turret_at = (at[0] + BUNKER_TURRET_AT[0], at[1] + BUNKER_TURRET_AT[1],
                 at[2] + BUNKER_TURRET_AT[2])
    parts.append(_obj(tm, name + "_Turret", turret_at))

    # 炮口闪光：原点在两口正前方 0.1 m（不在炮塔轴上），缩放时长在原地，不会缩回井里
    fm = K.Surf()
    for sx in (-1, 1):
        fm.sphere(0.3, at=(sx * 0.42, 0.0, 0.0), seg=12, rings=7, mat="ME_Glow", smooth=True)
    parts.append(_obj(fm, name + "_Flash",
                      (turret_at[0] + BUNKER_FLASH_AT[0], turret_at[1] + BUNKER_FLASH_AT[1],
                       turret_at[2] + BUNKER_FLASH_AT[2])))

    bm = K.Surf()
    bm.lathe([(0.0, 0.0), (0.26, 0.0), (0.26, 0.1), (0.18, 0.12), (0.0, 0.12)], seg=12,
             mat=DARK, smooth=True)
    bm.lathe([(0.0, 0.0), (0.18, 0.0), (0.18, 0.08), (0.12, 0.16), (0.0, 0.2)], seg=12,
             mat="ME_Glow", smooth=True, at=(0, 0, 0.12))
    parts.append(_obj(bm, name + "_Beacon", (at[0] - 2.25, at[1], at[2] + 2.1)))
    return parts


# ---------------------------------------------------------------------------
# 3. 战车工厂（重工业方案：黄漆 + 奶油顶 + 黑护角；卷帘门 + 运兵车 + 升降台）
#
# 机构净空（Blender 局部坐标）：
#   门洞是真开口（壳体 -Y 面门洞范围不生成面，门柱 / 门楣补墙），门后是黑色内舱（cup，腔 x±2.9、
#   y -2.98~2.68、z 0.27~4.76）；运兵车轮底 0.29，内舱地面 0.27，升降台面 0.25；
#   卷帘门 8 段在 y=-3.08 的平面里上升（门柱 / 门楣在它两侧和上方，不相交）；门楣上是卷帘箱
#   （真空腔，开口朝下，腔 x±1.85、y -3.25~-2.91、z 4.25~4.83）。每段底到箱口后边升边压扁
#   （顶边停在箱口，像被吞进去），再在箱内升到自己的槽位（先卷入的在上）。
# ---------------------------------------------------------------------------
FACTORY_SLATS = 8
FACTORY_SLAT_PITCH = 0.5          # 门段节距（闭合时）
FACTORY_SLAT_Z0 = 0.25            # 最下一段闭合时的节点高度
FACTORY_SLAT_MOUTH = 3.81         # 段底到达卷帘箱口时的节点高度
FACTORY_SLAT_WIND = 0.42          # 进箱口后边升边压扁的行程
FACTORY_SLAT_CHAIN = FACTORY_SLAT_MOUTH - FACTORY_SLAT_Z0    # 门帘整体上升行程（最下一段到箱口）
FACTORY_SLAT_WINDOW = 0.11        # 每段“压扁 + 卷入”在开门进度里占的窗口
FACTORY_SLAT_SLOT0 = 4.30         # 卷入后的槽位（最下一段最低）
FACTORY_SLAT_SLOT_PITCH = 0.06
FACTORY_SLAT_H = 0.46             # 门段高度
FACTORY_CARRIER_Z = 0.29          # 运兵车轮底（相对机关原点）
FACTORY_CARRIER_Y = -0.6
FACTORY_LIFT_AT = (0.0, -5.6, 0.25)
FACTORY_LIFT_DROP = 4.4
FACTORY_LAMP_AT = (2.0, -3.70, 4.6)


def slat_pose(i, p):
    """卷帘门第 i 段在开门进度 p 下的 (节点抬高量, 高度缩放)。MechDemoMotion 用同一组常量算同一件事。"""
    z0 = FACTORY_SLAT_Z0 + FACTORY_SLAT_PITCH * i
    reach = (1.0 - FACTORY_SLAT_WINDOW) * (FACTORY_SLAT_MOUTH - z0) / FACTORY_SLAT_CHAIN
    flat = 1.0 - FACTORY_SLAT_WIND / FACTORY_SLAT_H
    chain = FACTORY_SLAT_CHAIN * min(p, reach) / (1.0 - FACTORY_SLAT_WINDOW)
    q = (p - reach) / FACTORY_SLAT_WINDOW
    if q <= 0.0:
        return chain, 1.0
    if q >= 1.0:
        return FACTORY_SLAT_SLOT0 + FACTORY_SLAT_SLOT_PITCH * i - z0, flat
    if q < 0.6:
        e = FACTORY_SLAT_WIND * q / 0.6
        return chain + e, 1.0 - e / FACTORY_SLAT_H
    slot = FACTORY_SLAT_SLOT0 + FACTORY_SLAT_SLOT_PITCH * i
    return (chain + FACTORY_SLAT_WIND + (slot - FACTORY_SLAT_MOUTH - FACTORY_SLAT_WIND)
            * (q - 0.6) / 0.4), flat


def part_carrier(name, at):
    """重型运兵车（工厂产品）：冷银壳体 + 奶油顶盖 + 黄炮塔 + 阵营标，车头朝 -Y。"""
    vm = K.Surf()
    for sx in (-1, 1):
        for sy in (-1, 1):
            _wheel_x(vm, sx * 0.95, sx * 1.2, sy * 1.15, 0.36, 0.36)
    housing(vm, 1.0, 1.8, 0.35, [
        _st(0.36, 0.12, BEVEL), _st(0.48, 0.0, BODY),
        _st(1.16, 0.0, BODY), _st(1.16, 0.08, BLACK),
        _st(1.32, 0.08, BLACK), _st(1.32, 0.0, BODY),
        _st(1.56, 0.0, BEVEL), _st(1.70, 0.14, BEVEL),
    ], top_mat=LID)
    # 阵营标（蓝）：贴在 +X 面的平板
    bevel_box(vm, (0.04, 0.7, 0.5), (1.02, 0.2, 0.62), 0.02, "ME_Blue")
    vm.lathe([(0.0, 0.0), (0.6, 0.0), (0.6, 0.3), (0.0, 0.36)], seg=14, mat=DARK,
             smooth=True, at=(0, 0.5, 1.7))
    heavy_box(vm, (1.1, 1.2, 0.45), (0, 0.5, 2.04), 0.2, 0.1, 0.06, INDUSTRY, BEVEL, LID)
    vm.tube([(0, -0.1, 2.3), (0, -1.6, 2.3)], 0.1, seg=8, mat=BEVEL, smooth=True)
    for sx in (-1, 1):
        bevel_box(vm, (0.32, 0.08, 0.18), (sx * 0.6, -1.82, 0.7), 0.02, "ME_Glow")
    hazard_plate_oriented(vm, 1.2, 0.2, (0, -1.81, 1.0), (0, -1, 0), stripe=0.2)
    return _obj(vm, name, at)


def part_factory(name="Anim_Factory", at=(0, 0, 0)):
    m = K.Surf()
    heavy_box(m, (9.2, 7.2, 0.25), (0, 0, 0), 0.5, 0.06, 0.08, DARK, BODY, DARK)
    # 厂房 = 一个壳：黄墙（底切角）→ 黑夹层 → 奶油顶盖（外挑）→ 顶切角。
    # -Y 面门洞范围（底切角环段 0 + 墙面环段 1 的 -Y 面）不生成，下面用门柱 / 门楣补墙
    housing(m, 4.0, 3.0, 0.6, [
        _st(0.25, 0.16, BEVEL), _st(0.41, 0.0, INDUSTRY),
        _st(4.85, 0.0, INDUSTRY), _st(4.85, 0.2, BLACK),
        _st(5.15, 0.2, BLACK), _st(5.15, -0.15, LID),
        _st(5.57, -0.15, BEVEL), _st(5.85, 0.15, BEVEL),
    ], top_mat=LID, skip=((0, 7), (1, 7)))
    # 门洞两侧门柱 + 门楣（与墙同面、向壳体内厚 0.1）：洞口 x±1.85、顶 4.25
    for sx in (-1, 1):
        bevel_box(m, (1.55, 0.1, 4.6), (sx * 2.625, -2.95, 0.25), 0.02, INDUSTRY)
    bevel_box(m, (3.7, 0.1, 0.6), (0, -2.95, 4.25), 0.02, INDUSTRY)
    # 内舱：黑色空腔（开口朝 -Y），舱口在门洞后 2 cm，藏在门柱 / 门楣背后
    cup(m, 3.0, 2.315, 5.76, 0.1, 5.66, (0.0, 2.78, 2.485), opening="-Y",
        body=BLACK, bevel=BLACK, lid=BLACK, inner=BLACK)
    # 四角黑护角：方柱贴着墙角（外挑 0.1），上端藏在顶盖外挑之下、下端落在底板上
    for sx in (-1, 1):
        for sy in (-1, 1):
            housing(m, 0.5, 0.5, 0.2, [_st(0.25, 0.0, "ME_Black"), _st(5.13, 0.0, "ME_Black")],
                    at=(sx * 3.6, sy * 2.6, 0))
            corner_bolt(m, (sx * 3.1, sy * 2.3, 5.85), 0.22)
    # 屋顶设备：锐边银盒 + 奶油面板（细节不做自己的切角环）+ 烟囱
    bevel_box(m, (1.5, 1.0, 0.7), (-1.6, 0.9, 5.85), 0.02, BODY)
    bevel_box(m, (1.3, 0.8, 0.03), (-1.6, 0.9, 6.55), 0.02, LID)
    bevel_box(m, (1.1, 1.6, 0.5), (-1.9, -1.2, 5.85), 0.02, BODY)
    bevel_box(m, (0.9, 1.4, 0.03), (-1.9, -1.2, 6.35), 0.02, DARK)
    m.lathe([(0.0, 0.0), (0.46, 0.0), (0.46, 1.5), (0.0, 1.5)], seg=14, mat=DARK,
            smooth=True, at=(2.9, 1.6, 5.85))
    m.torus(0.48, 0.09, seg=14, sides=5, mat=THERMAL, at=(2.9, 1.6, 7.32))
    # 门洞两侧奶油门框（门段在它们之间升降，净空 0.1）
    for sx in (-1, 1):
        bevel_box(m, (0.55, 0.34, 4.0), (sx * 2.17, -3.02, 0.25), 0.02, LID)
    # 卷帘箱：门楣上的外挑箱体，真空腔开口朝下，正面前缘挂警示条
    cup(m, 2.1, 0.30, 0.70, (0.25, 0.13), 0.58, (0.0, -3.08, 4.95), opening="down",
        body=LID, bevel=BEVEL, lid=LID, inner=BLACK, corner=0.08)
    hazard_plate_oriented(m, 3.6, 0.26, (0.0, -3.39, 4.33), (0, -1, 0), stripe=0.3)
    # 信号灯：固定灯座（支架 + 黑盘 + 亮环）在箱体正面，发光球是独立节点、长在环里
    lx, ly, lz = FACTORY_LAMP_AT
    bevel_box(m, (0.36, 0.12, 0.36), (lx, -3.39, lz - 0.18), 0.02, BLACK)
    m.tube([(lx, -3.45, lz), (lx, -3.49, lz)], 0.3, seg=16, mat=BLACK, smooth=True)
    m.torus(0.26, 0.05, seg=16, sides=6, mat=BEVEL, at=(lx, -3.60, lz), axis="Y")
    # +X 面侧窗（离两端护角柱各 0.3）+ 背面格栅 + 管束
    for y in (-1.3, 0.0, 1.3):
        bevel_box(m, (0.08, 0.9, 0.8), (4.02, y, 2.6), 0.02, "ME_Glass")
        bevel_box(m, (0.1, 1.06, 0.1), (4.0, y, 3.42), 0.02, BEVEL)
    MK.vent_panel(m, 1.2, 0.9, (-2.0, 3.0, 2.2), normal=(0, 1, 0), slats=4)
    MK.pipe_run(m, [(1.0, 3.08, 0.4), (1.0, 3.08, 4.4), (2.6, 3.08, 4.4)], r=0.16,
                mat=BEVEL, flanges=True)
    # 门外轨条（贴在底板上，通往升降台）
    bevel_box(m, (3.6, 0.4, 0.03), (0, -3.42, 0.25), 0.02, BLACK)
    base = _obj(m, name + "_Base", at)
    parts = [base]

    # 卷帘门：8 段独立节点，原点 = 该段底边；闭合时从下往上排
    for i in range(FACTORY_SLATS):
        dm = K.Surf()
        if i == 0:
            heavy_box(dm, (3.6, 0.14, FACTORY_SLAT_H), (0, 0, 0.02), 0.02, 0.01, 0.01,
                      INDUSTRY, INDUSTRY, INDUSTRY)
            bevel_box(dm, (3.4, 0.04, 0.16), (0, -0.07, 0.17), 0.005, BLACK)
        else:
            heavy_box(dm, (3.6, 0.14, FACTORY_SLAT_H), (0, 0, 0.02), 0.02, 0.01, 0.01,
                      LID if i % 2 else BODY, BEVEL, LID if i % 2 else BODY)
        parts.append(_obj(dm, name + "_Door_%d" % i,
                          (at[0], at[1] - 3.08,
                           at[2] + FACTORY_SLAT_Z0 + FACTORY_SLAT_PITCH * i)))

    # 升降台：一个壳（底切角 → 直壁 → 顶切角，顶面银）+ 沉头面板（顶面下沉 1 cm）；原点 = 顶面中心
    lm = K.Surf()
    housing(lm, 1.8, 1.8, 0.4, [_st(-0.55, 0.10, BEVEL), _st(-0.45, 0.0, BODY),
                                _st(-0.18, 0.0, BEVEL), _st(0.0, 0.18, BEVEL)],
            top_mat=BEVEL, well=(1.2, 1.2, -0.06, BLACK))
    for sx in (-1, 1):
        for sy in (-1, 1):
            corner_bolt(lm, (sx * 1.5, sy * 1.5, 0.0), 0.16)
    parts.append(_obj(lm, name + "_Lift", (at[0] + FACTORY_LIFT_AT[0],
                                           at[1] + FACTORY_LIFT_AT[1],
                                           at[2] + FACTORY_LIFT_AT[2])))

    parts.append(part_carrier(name + "_Carrier", (at[0], at[1] + FACTORY_CARRIER_Y,
                                                   at[2] + FACTORY_CARRIER_Z)))

    for i in range(2):
        sm = K.Surf()
        sm.sphere(0.4, at=(0, 0, 0), seg=14, rings=8, mat=LID, smooth=True)
        parts.append(_obj(sm, name + "_Smoke_%d" % i, (at[0] + 2.9, at[1] + 1.6,
                                                         at[2] + 7.6)))
    lm2 = K.Surf()
    lm2.sphere(0.2, at=(0, 0, 0), seg=12, rings=7, mat="ME_Glow", smooth=True)
    parts.append(_obj(lm2, name + "_Lamp", (at[0] + lx, at[1] + ly, at[2] + lz)))
    return parts


# ---------------------------------------------------------------------------
# 4. 精炼厂（热工方案：工业橙 + 奶油 + 冷银箍 + 青蓝自发光）
#
# 机构净空（Blender 局部坐标）：
#   翻斗车节点 = 车底板中心。装车位在轨道前端的水平段上（y=-5.0, z=1.8），装矿仓悬在它正上方；装完先平移
#   1.8 m 到坡底（y=-3.2）再沿陡轨升到顶站位（y=-0.7, z=8.2）——装矿仓在上升路线之外，车不会顶着仓走。
#   轨道在车体后下方 x=±1.05，轮子（r 0.16）切在轨面外侧 1 cm，车架离轨面 0.13；
#   顶站位在漏斗口正前方：车尾离漏斗口前缘 0.7；卸矿 = 绕车头一侧的前下棱翻 90°，车体变成一条
#   水平斜槽（槽底 8.2，漏斗口沿 8.1），矿块沿槽平移出去再落进漏斗；漏斗是真空心（外壁奶油 / 内壁黑）。
# ---------------------------------------------------------------------------
REFINERY_SKIP_BOTTOM = Vector((0.0, -3.2, 1.2))     # 底站位 = 装车位 = 翻斗车节点的静止位
REFINERY_SKIP_TOP = Vector((0.0, -0.7, 8.2))
REFINERY_SKIP_PIVOT = Vector((0.0, 0.7, 0.0))      # 翻转枢轴（相对翻斗车节点）
REFINERY_TIP = 90.0
REFINERY_ORE = ((-0.40, -0.20, 0.33), (0.40, -0.20, 0.33), (0.0, 0.20, 0.33))   # 相对翻斗车节点
REFINERY_ORE_R = 0.26
REFINERY_DUMP_SLIDE = (0.0, 1.2, 0.0)             # 卸矿：沿槽平移出去
REFINERY_DUMP_FALL = (0.0, 0.05, -1.6)            # 卸矿：离开槽口后落进漏斗（三块同速，不互相追上）
# 装矿溜槽：料仓开口朝 -X，溜槽从仓口斜向下伸到车帮外侧上方；矿块沿槽滑出、越过车帮、落进车里
REFINERY_CHUTE_FROM = Vector((2.5, -3.2, 3.55))    # 矿块在溜槽上端（料仓口内）的中心
REFINERY_CHUTE_TO = Vector((1.35, -3.2, 2.65))     # 溜槽口的中心（车帮外 0.45、车帮顶上 0.45）
REFINERY_RELOAD_HEIGHT = 1.35                     # 越过车帮时矿块中心高出车底的高度（车帮高 1.0）
REFINERY_RAIL_X = 1.05                            # 轨道在车体两侧（轮子正下方）
REFINERY_RAIL_OFF = Vector((0.0, 0.95, -0.35))    # 站位处的轨线相对翻斗车节点：车尾一侧、车底以下
FUNNEL_AT = (0.0, 1.8)
# 漏斗闭合剖面 (r, z)：外壁上去 → 口沿 → 内壁下来 → 底环封口
FUNNEL_PROFILE = ((0.50, 5.40), (0.50, 6.30), (1.10, 8.00), (1.10, 8.10),
                  (0.98, 8.10), (0.38, 6.30), (0.38, 5.40))
FUNNEL_INNER_SEGS = (4, 5, 6)                     # 这几段是内壁 / 底环，材质黑
DRUM_AT = (3.3, -0.4, 1.95)                       # 炉筒轴心（相对机关原点），轴向 X


def funnel(m, profile, at, seg=20, outer=LID, rim=BODY, inner=BLACK):
    """真空心漏斗：闭合剖面绕轴放样（环面拓扑，上下都开口），外壁 / 口沿 / 内壁分材质。"""
    rings = [[(r * math.cos(TAU * k / seg), at[1] + r * math.sin(TAU * k / seg), z)
              for k in range(seg)] for r, z in profile]
    rings.append(rings[0])
    n0 = len(m.faces)
    m.loft(rings, mat=outer, smooth=True, closed=True)
    for k in range(len(profile)):
        if k in FUNNEL_INNER_SEGS:
            mat = inner
        elif k == 3:
            mat = rim
        else:
            continue
        for f in range(n0 + k * seg, n0 + (k + 1) * seg):
            m.face_mat[f] = mat
            m._slot(mat)


def part_refinery(name="Anim_Refinery", at=(0, 0, 0)):
    m = K.Surf()
    heavy_box(m, (7.5, 8.0, 0.4), (1.75, -0.6, 0), 0.5, 0.08, 0.1, DARK, BODY, DARK)
    # 塔 = 一个壳：橙墙（底切角）→ 黑夹层 → 奶油顶盖 → 顶切角
    housing(m, 1.6, 1.2, 0.5, [
        _st(0.4, 0.12, BEVEL), _st(0.52, 0.0, THERMAL),
        _st(4.7, 0.0, THERMAL), _st(4.7, 0.08, BLACK),
        _st(5.0, 0.08, BLACK), _st(5.0, 0.0, LID),
        _st(6.15, 0.0, BEVEL), _st(6.45, 0.3, BEVEL),
    ], at=(0, 1.6, 0), top_mat=LID)
    for sx in (-1, 1):
        for sy in (-1, 1):
            corner_bolt(m, (sx * 1.1, 1.6 + sy * 0.75, 6.45), 0.18)
    # 青蓝发光条（贴在塔正面）
    bevel_box(m, (1.3, 0.08, 0.5), (0, 0.37, 3.9), 0.02, "ME_Glow")
    MK.ladder(m, (-1.64, 1.6, 0.4), h=5.6, w=0.6, yaw=math.radians(90))
    # 漏斗：下段竖管插进塔身，上段喇叭口；口沿一圈亮环
    funnel(m, FUNNEL_PROFILE, FUNNEL_AT)
    m.torus(1.10, 0.05, seg=20, sides=6, mat=THERMAL,
            at=(FUNNEL_AT[0], FUNNEL_AT[1], 8.05))
    bevel_box(m, (1.0, 0.5, 0.5), (0, 0.3, 5.3), 0.02, BLACK)
    # 塔 → 炉筒的进料管：从塔侧出来，在炉筒正上方收口（离筒身 0.4）
    dx, dy, _ = DRUM_AT
    MK.pipe_run(m, [(1.6, 1.6, 3.9), (dx, 1.6, 3.9), (dx, dy, 3.9), (dx, dy, 3.55)],
                r=0.28, mat=BEVEL, flanges=True)
    # 炉筒托座：托住轴颈（轴颈底离托座顶 1 cm），离筒身端面 / 发光环 5 cm
    for sx in (-1, 1):
        x = dx + sx * 1.86
        bevel_box(m, (0.3, 1.2, 1.30), (x, dy, 0.4), 0.03, BODY)
        bevel_box(m, (0.28, 1.4, 0.06), (x, dy, 1.70), 0.015, BEVEL)
    # 轨道：一条陡轨从底板斜上到顶站位，翻斗车全程骑在陡轨上（装矿、卸矿都在这条轨上）。
    # 轨在车体后下方 x=±1.05。陡轨背后是轨床（深主体 + 亮切角长边）。
    # 【局部朝向】d.to_track_quat("Z","Y") 下局部 +Y 朝镜头，轨床放局部 -Y 才不会挡住翻斗车。
    p0, p1 = REFINERY_SKIP_BOTTOM, REFINERY_SKIP_TOP
    d = p1 - p0
    L = d.length
    dh = d.normalized()
    n = Vector((0.0, -dh.z, dh.y))                  # 陡轨的法向（朝镜头侧上方）
    off = REFINERY_RAIL_OFF
    for sx in (-1, 1):
        x = Vector((sx * REFINERY_RAIL_X, 0.0, 0.0))
        # 轨底端伸到站位下方 0.35：轨皮刚好坐在底板上（轨底 = 板顶 0.4）
        m.tube([p0 + off + x - dh * 0.35, p1 + off + x + dh * 0.1], 0.12, seg=8,
               mat=BEVEL, smooth=True)
    brace = p1 + off + dh * 0.1
    m.tube([(-REFINERY_RAIL_X, brace.y, brace.z), (REFINERY_RAIL_X, brace.y, brace.z)],
           0.07, seg=8, mat=DARK, smooth=True)
    rail_local_y = off.dot(n)                                        # 轨线在轨床局部坐标里的 y
    loc = K.Surf()
    heavy_box(loc, (2.6, 0.26, L + 0.2), (0, rail_local_y - 0.27, -0.1), 0.1, 0.2, 0.06,
              DARK, BEVEL, DARK)
    bevel_box(loc, (1.2, 0.05, L - 0.6), (0, rail_local_y - 0.135, 0.3), 0.01, BLACK)
    M = Matrix.Translation(p0) @ d.to_track_quat("Z", "Y").to_matrix().to_4x4()
    K.append_mesh(m, loc, M)
    # 轨床落脚：底端下面垫一块，落在底板上
    foot = p0 + n * (rail_local_y - 0.27)
    bevel_box(m, (2.6, 0.5, foot.z - 0.4 + 0.06), (0.0, foot.y, 0.4), 0.03, DARK)
    # 底站位挡车块（车头前方 0.1）
    heavy_box(m, (2.2, 0.25, 0.4), (0, p0.y - 0.925, 0.4), 0.12, 0.08, 0.05,
              "ME_Black", INDUSTRY, "ME_Black")
    # 装矿料仓（+X 侧）：真空腔开口朝 -X，正对底站位；仓口接一条敞口溜槽斜向下伸到车帮外侧上方。
    # 矿块沿槽滑出、越过车帮、落进车里——车不动，轨道也就不需要一段水平装车位。
    cf, ct = REFINERY_CHUTE_FROM, REFINERY_CHUTE_TO
    cd = ct - cf
    cn = Vector((cd.z, 0.0, -cd.x))
    if cn.z < 0.0:
        cn = -cn
    cn.normalize()                                   # 溜槽法向（朝上）
    cup(m, 0.9, 0.75, 1.2, 0.12, 1.0, (3.6, p0.y, 3.5), opening="-X",
        body=BODY, bevel=BEVEL, lid=LID, inner=BLACK)
    for px in (2.6, 3.5):
        for sy in (-1, 1):
            m.tube([(px, p0.y + sy * 0.5, 0.4), (px, p0.y + sy * 0.5, 2.72)], 0.10, seg=8,
                   mat=DARK, smooth=True)
    # 槽面 = 矿块中心线往下 (半径 + 2 cm)：多边形球的弦面比真球面低约 1 cm，留够余量才算“贴着滑”不穿
    floor_drop = REFINERY_ORE_R + 0.02
    floor_mid = (cf + ct) * 0.5 - cn * floor_drop
    tr = K.Surf()
    bevel_box(tr, (cd.length + 0.2, 0.68, 0.06), (0, 0, -0.03), 0.01, DARK)
    for sy in (-1, 1):
        bevel_box(tr, (cd.length + 0.2, 0.06, 0.34), (0, sy * 0.31, 0.17), 0.01, BODY)
    K.append_mesh(m, tr, Matrix.Translation(floor_mid)
                  @ Matrix.Rotation(math.atan2(cn.x, cn.z), 4, "Y"))
    # 溜槽中段立柱：从底板顶伸进槽底板 3 cm（槽面是斜的，切点相对矿块中心偏向 +X，按切点算柱顶）
    post_x = 1.9
    post_f = (cf.x - cn.x * floor_drop - post_x) / (cf.x - ct.x)
    post_z = cf.z + (ct.z - cf.z) * post_f - cn.z * floor_drop - 0.03
    m.tube([(post_x, p0.y, 0.4), (post_x, p0.y, post_z)], 0.10, seg=8, mat=DARK, smooth=True)
    base = _obj(m, name + "_Base", at)
    parts = [base]

    # 翻斗车：原点 = 底板中心（骑在轨线上）；橙框 + 亮切角；四只轮子在车架外侧骑陡轨
    sm = K.Surf()
    heavy_frame(sm, 1.8, 1.4, 0.22, 1.0, (0, 0, 0), 0.12, 0.06, THERMAL, BEVEL, THERMAL)
    bevel_box(sm, (1.36, 0.96, 0.1), (0, 0, 0.0), 0.02, BLACK)
    for sx in (-1, 1):
        for s in (0.32, -0.32):
            c = off + dh * s + n * 0.30                  # 轮缘离轨面 2 cm（多边形弦高 ≈ 1.5 cm）
            sm.tube([(sx * 0.97, c.y, c.z), (sx * 1.13, c.y, c.z)], 0.16, seg=12, mat=BLACK,
                    smooth=True)
            bevel_box(sm, (0.16, 0.12, 0.12), (sx * 0.93, c.y, c.z), 0.02, BEVEL)
    hazard_plate_oriented(sm, 1.0, 0.22, (0, -0.71, 0.3), (0, -1, 0), stripe=0.22)
    skip_at = (at[0] + p0.x, at[1] + p0.y, at[2] + p0.z)
    parts.append(_obj(sm, name + "_Skip", skip_at))

    for i, (ox, oy, oz) in enumerate(REFINERY_ORE):
        om = K.Surf()
        om.sphere(REFINERY_ORE_R, at=(0, 0, 0), seg=12, rings=8,
                  mat=(THERMAL, INDUSTRY, "ME_Red")[i], smooth=True)
        parts.append(_obj(om, name + "_Ore_%d" % i,
                          (skip_at[0] + ox, skip_at[1] + oy, skip_at[2] + oz)))

    # 炉筒：原点 = 轴心，轴向 X；轴颈从两端伸出去架在托座上；回转靠周向橙箍 + 径向拨板读出来
    dm = K.Surf()
    shell = K.Surf()
    shell.lathe([(0.0, -1.5), (1.18, -1.5), (1.25, -1.35), (1.25, 1.35),
                 (1.18, 1.5), (0.0, 1.5)], seg=20, mat=BODY, smooth=True)
    K.append_mesh(dm, shell, Matrix.Rotation(math.pi / 2, 4, "Y"))
    dm.tube([(-2.0, 0, 0), (2.0, 0, 0)], 0.18, seg=10, mat=DARK, smooth=True)
    for x in (-0.8, 0.8):
        dm.torus(1.28, 0.1, seg=20, sides=6, mat=THERMAL, at=(x, 0, 0), axis="X")
    for k in range(8):
        a = TAU * k / 8
        pad = K.Surf()
        for x in (-0.35, 0.35):
            bevel_box(pad, (0.5, 0.22, 0.22), (x, 0, 1.3), 0.02, BEVEL)
        K.append_mesh(dm, pad, Matrix.Rotation(a, 4, "X"))
    dm.tube([(1.5, 0, 0), (1.58, 0, 0)], 0.9, seg=20, mat="ME_Red", smooth=True)
    dm.torus(1.0, 0.07, seg=20, sides=5, mat="ME_Glow", at=(1.58, 0, 0), axis="X")
    parts.append(_obj(dm, name + "_Drum", (at[0] + DRUM_AT[0], at[1] + DRUM_AT[1],
                                           at[2] + DRUM_AT[2])))
    return parts


# ---------------------------------------------------------------------------
# 5. 雷达塔（军电方案：翡翠绿 + 玻璃带 + 奶油驾驶舱 + 冷银顶）
# ---------------------------------------------------------------------------
def ring_solid(m, r_out, r_in, z0, z1, at=(0.0, 0.0), mat=BLACK, seg=20):
    """扁圆环（闭合剖面绕轴放样）：转座 / 灯球下面的承环，中间留真孔给动件。"""
    def ring(r, z):
        return [(at[0] + r * math.cos(TAU * k / seg), at[1] + r * math.sin(TAU * k / seg), z)
                for k in range(seg)]
    rings = [ring(r_out, z0), ring(r_out, z1), ring(r_in, z1), ring(r_in, z0), ring(r_out, z0)]
    m.loft(rings, mat=mat, smooth=True, closed=True)


def part_radar(name="Anim_Radar", at=(0, 0, 0)):
    m = K.Surf()
    heavy_box(m, (4.8, 4.8, 0.4), (0, 0, 0), 0.5, 0.08, 0.08, DARK, BODY, DARK)
    # 塔 = 一个壳：冷银基座 → 绿机房 → 玻璃带 → 绿机房 → 奶油台肩 → 奶油驾驶舱（绿角）
    #   → 顶盖外挑底（黑）→ 冷银顶盖 → 顶切角。各段共用一套角切平面。
    housing(m, 1.9, 1.9, 0.45, [
        _st(0.4, 0.12, BEVEL), _st(0.52, 0.0, BODY),
        _st(2.0, 0.0, BODY), _st(2.0, 0.4, BODY),
        _st(2.0, 0.4, DEFENSE), _st(2.9, 0.4, DEFENSE),
        _st(2.9, 0.4, "ME_Glass", corner=DEFENSE), _st(3.7, 0.4, "ME_Glass", corner=DEFENSE),
        _st(3.7, 0.4, DEFENSE), _st(4.6, 0.4, DEFENSE),
        _st(4.6, 0.4, LID), _st(4.6, 0.1, LID),
        _st(4.6, 0.1, LID, corner=DEFENSE), _st(5.7, 0.1, LID, corner=DEFENSE),
        _st(5.7, 0.1, BLACK), _st(5.7, -0.05, BODY),
        _st(5.86, -0.05, BEVEL), _st(6.0, 0.09, BEVEL),
    ], top_mat=LID)
    for sx in (-1, 1):
        for sy in (-1, 1):
            corner_bolt(m, (sx * 1.55, sy * 1.55, 6.0), 0.2)
    # 驾驶舱窗（贴在面上的黑平板）
    for k in range(3):
        for (x, y, sx, sy) in ((-1.1 + 1.1 * k, -1.81, 0.8, 0.08),
                               (1.81, -1.1 + 1.1 * k, 0.08, 0.8)):
            bevel_box(m, (sx, sy, 0.42), (x, y, 5.0), 0.02, BLACK)
    # 转座承环：中间留真孔（内径 0.73），碟面的转座（r 0.7）坐在孔里，四周 3 cm 净空
    ring_solid(m, 0.9, 0.73, 6.0, 6.2)
    m.torus(0.9, 0.07, seg=20, sides=5, mat=BEVEL, at=(0, 0, 6.2))
    base = _obj(m, name + "_Base", at)
    parts = [base]

    # 碟面组件：原点 = 转座中心；碟面朝 -Y（镜头侧）仰 30°。只绕竖轴扫描——俯仰会让转座底面
    # 扎进承环，所以不做
    dm = K.Surf()
    dm.lathe([(0.0, 0.0), (0.7, 0.0), (0.7, 0.45), (0.5, 0.5), (0.0, 0.5)], seg=16,
             mat=BEVEL, smooth=True)
    for sx in (-1, 1):
        heavy_box(dm, (0.35, 0.4, 1.8), (sx * 0.75, 0, 0.5), 0.08, 0.05, 0.04)
    dm.tube([(-0.95, 0, 2.0), (0.95, 0, 2.0)], 0.18, seg=10, mat=BEVEL, smooth=True)
    dish = K.Surf()
    dish.lathe([(0.0, -0.5), (0.5, -0.42), (1.0, -0.22), (1.4, 0.08), (1.5, 0.14)],
               seg=24, mat=BODY, smooth=True, caps=False)
    dish.lathe([(1.5, 0.14), (1.4, 0.1), (1.0, -0.16), (0.5, -0.34), (0.0, -0.42)],
               seg=24, mat=LID, smooth=True, caps=False)
    dish.torus(1.5, 0.08, seg=24, sides=6, mat=BLACK, at=(0, 0, 0.14))
    dish.lathe([(0.0, -0.42), (0.34, -0.4), (0.26, -0.05), (0.0, 0.02)], seg=14,
               mat=THERMAL, smooth=True)
    for k in range(4):
        rib = K.Surf()
        bevel_box(rib, (0.2, 1.3, 0.14), (0, 0.75, -0.5), 0.02, DARK)
        K.append_mesh(dish, rib, Matrix.Rotation(TAU * k / 4, 4, "Z"))
    dish.tube([(0, 0, 0.0), (0, 0, 1.2)], 0.07, seg=8, mat=BEVEL, smooth=True)
    dish.sphere(0.16, at=(0, 0, 1.26), seg=10, rings=6, mat="ME_Red", smooth=True)
    K.append_mesh(dm, dish, Matrix.Translation(Vector((0, 0, 2.0)))
                  @ Matrix.Rotation(math.radians(60), 4, "X"))
    parts.append(_obj(dm, name + "_Dish", (at[0], at[1], at[2] + 6.0)))

    # 顶灯：黑灯座 + 发光球，原点 = 灯座底面中心（坐在顶面上，缩放闪烁时底面不离面）
    bm = K.Surf()
    bm.lathe([(0.0, 0.0), (0.22, 0.0), (0.22, 0.1), (0.15, 0.12), (0.0, 0.12)], seg=12,
             mat=DARK, smooth=True)
    bm.sphere(0.24, at=(0, 0, 0.34), seg=12, rings=7, mat="ME_Glow", smooth=True)
    parts.append(_obj(bm, name + "_Beacon", (at[0], at[1] - 1.45, at[2] + 6.0)))
    return parts


# ---------------------------------------------------------------------------
# 6. 冷却塔（热工方案：工业橙塔身 + 冷银箍 + 奶油顶环）
# ---------------------------------------------------------------------------
def part_cooling(name="Anim_Cooling", at=(0, 0, 0)):
    """紧凑型冷却塔：橙色塔身 + 冷银箍 + 奶油顶环 + 六叶风扇 + 周期蒸汽。"""
    m = K.Surf()
    m.lathe([(0.0, 0.0), (2.0, 0.0), (2.0, 0.22), (1.9, 0.3), (0.0, 0.3)], seg=20,
            mat=DARK, smooth=True)
    m.torus(1.96, 0.08, seg=20, sides=5, mat=BODY, at=(0, 0, 0.22))
    m.lathe([(0.0, 0.3), (1.6, 0.3), (1.64, 1.1), (1.56, 2.3), (1.5, 3.4),
             (1.5, 3.6), (0.0, 3.6)], seg=20, mat=THERMAL, smooth=True)
    for z, R in ((1.1, 1.65), (2.3, 1.57)):
        m.torus(R, 0.09, seg=20, sides=6, mat=BODY, at=(0, 0, z))
    for k in range(8):
        a = TAU * k / 8
        bevel_box(m, (0.2, 0.12, 2.2), (math.cos(a) * 1.6, math.sin(a) * 1.6, 1.3),
                  0.02, BLACK, rz=a)
    # 顶环（奶油）+ 黑风道 + 亮环
    m.lathe([(1.5, 3.6), (1.85, 3.6), (1.9, 3.95), (1.75, 4.4), (1.35, 4.4),
             (1.3, 4.1), (1.3, 3.75)], seg=20, mat=LID, smooth=True, caps=False)
    m.lathe([(1.3, 3.75), (1.3, 4.25), (0.8, 4.25), (0.8, 3.75)], seg=20, mat=BLACK,
            smooth=True, caps=False)
    m.lathe([(0.0, 3.75), (1.3, 3.75), (1.3, 3.79), (0.0, 3.79)], seg=20, mat=BLACK)
    m.torus(1.8, 0.08, seg=20, sides=5, mat=BEVEL, at=(0, 0, 4.4))
    base = _obj(m, name + "_Base", at)
    parts = [base]

    # 风扇：原点 = 轮毂底
    fm = K.Surf()
    fm.lathe([(0.0, 0.0), (0.4, 0.0), (0.44, 0.18), (0.32, 0.42), (0.0, 0.46)], seg=14,
             mat=DARK, smooth=True)
    fm.sphere(0.16, at=(0, 0, 0.42), seg=12, rings=6, mat="ME_Red", smooth=True)
    for k in range(6):
        blade = K.Surf()
        heavy_box(blade, (0.86, 0.34, 0.08), (0.26, -0.17, 0.08), 0.1, 0.025, 0.025,
                  LID, BEVEL, LID)
        K.append_mesh(fm, blade, Matrix.Rotation(TAU * k / 6 + 0.35, 4, "Z"))
    parts.append(_obj(fm, name + "_Fan", (at[0], at[1], at[2] + 4.05)))

    for i in range(4):
        sm = K.Surf()
        sm.sphere(0.4, at=(0, 0, 0), seg=14, rings=8, mat=LID, smooth=True)
        parts.append(_obj(sm, name + "_Steam_%d" % i, (at[0], at[1], at[2] + 4.7)))
    return parts


# ---------------------------------------------------------------------------
# 7. 摆位（32×24 甲板；-Y 面朝镜头、受光）
#
# 按功能分区排，每一条都写进 scene_qa 的通路表（CLEAR_ZONES）/ 道具归属表（PROP_RULES）当硬约束：
#   后排 = 生产线，物流从右往左：精炼厂 → 冲压线进料端（+X）→ 冲压 → 出料端（-X）→ 战车工厂；
#   冲压线 / 精炼厂前脸对齐 y=3.0，工厂比它们靠前 1.4 m（左后角是全场屏幕上最高的位置，
#   再靠后烟囱顶就出了游戏镜头的上沿）；工厂门朝镜头，运兵车开出来就上门口的升降台竖井。
#   前排 = 防御 + 公用设施：碉堡在冲压线正前方、炮口朝外（射界清空）；冷却塔在精炼厂正前方
#     （管子直接连过去）；油罐在右前角；雷达塔在左前角（屏幕上独占一列，不挡升降台）。
#   左前 = 物流堆场（货柜叠放）；沿后排前脸靠墙放货箱；冲压砧座正前方铺步道砖当操作位；
#   中间留一条主通道。
# 屏幕遮挡规则（俯角 30°）：近处的东西在屏幕上偏下、远处偏高，同一屏幕列里只要
# “近处不高、远处不矮”就互不挡——所以前排只放矮的（碉堡 / 货柜 / 货箱），高的全在后排或独占一列。
# ---------------------------------------------------------------------------
LAYOUT = {
    "factory": (-10.6, 5.2),
    "press": (0.5, 6.5),
    "refinery": (10.0, 7.6),
    "bunker": (0.5, -4.5),
    "cooling": (13.0, -3.0),
    "radar": (-12.0, -8.6),
}
# 战车工厂升降台竖井 x0, x1, y0, y1：井离前缘 11 m，井壁在甲板以下被甲板自己挡住；
# 井深 5.1 m，运兵车沉到底时车顶也在 30° 视线以下（井口中心可视为 1.63 m 深）
LIFT_PIT = (LAYOUT["factory"][0] - 2.0, LAYOUT["factory"][0] + 2.0,
            LAYOUT["factory"][1] - 7.6, LAYOUT["factory"][1] - 3.6)
# 道具摆位：名称 → (位置, 朝向, 配色)。分区依据见 scene_qa.PROP_RULES。
PROP_LAYOUT = {
    "Prop_FuelTank": ((13.6, -9.3, 0.0), 0.0, None),
    "Prop_PipeRack": ((-14.8, -2.5, 0.0), math.radians(90), None),
    "Prop_Container_A": ((-8.0, -9.0, 0.0), math.radians(90), "ME_Blue"),
    "Prop_Container_B": ((-8.0, -9.0, 1.82), math.radians(90), "ME_Orange"),
    "Prop_Container_C": ((-6.1, -9.0, 0.0), math.radians(90), "ME_Green"),
    "Prop_Container_D": ((9.8, -9.8, 0.0), 0.0, "ME_Blue"),
    "Prop_Crate_A": ((-3.6, 1.8, 0.0), 0.1, "ME_Cream"),
    "Prop_Crate_B": ((2.6, 1.8, 0.0), -0.1, "ME_Yellow"),
    "Prop_Crate_C": ((5.4, -9.2, 0.0), 0.0, "ME_Red"),
    "Prop_Crate_D": ((7.1, -9.2, 0.0), 0.0, "ME_Blue"),
    "Prop_Lamp_A": ((-7.5, -2.3, 0.0), 0.0, None),
    "Prop_Lamp_B": ((7.5, -2.3, 0.0), math.radians(180), None),
    "Prop_Tile_0": ((-1.6, 1.6, 0.0), 0.0, None),
    "Prop_Tile_1": ((0.4, 1.6, 0.0), 0.0, None),
}


def build_showcase_props():
    objs = []
    objs += part_factory("Anim_Factory", (LAYOUT["factory"][0], LAYOUT["factory"][1], 0.0))
    objs += part_bunker("Anim_Bunker", (LAYOUT["bunker"][0], LAYOUT["bunker"][1], 0.0))
    press = part_press("Anim_Press", (LAYOUT["press"][0], LAYOUT["press"][1], 0.0))
    if PRESS_MIRROR < 0:
        mirror_x(press, (LAYOUT["press"][0], LAYOUT["press"][1], 0.0))
    objs += press
    objs += part_radar("Anim_Radar", (LAYOUT["radar"][0], LAYOUT["radar"][1], 0.0))
    objs += part_refinery("Anim_Refinery", (LAYOUT["refinery"][0], LAYOUT["refinery"][1], 0.0))
    objs += part_cooling("Anim_Cooling", (LAYOUT["cooling"][0], LAYOUT["cooling"][1], 0.0))
    return objs
