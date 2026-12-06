# -*- coding: utf-8 -*-
"""scene_qa.py —— 机关展示场的自动审计门禁：穿模 / 浮空 / 足迹重叠 / 通路被占。

为什么要它：靠看渲染图查穿模和乱摆永远查不全（创始人 2026-11-30 否掉两轮后定）。
这里把“允许接触、不允许穿插”写成可执行的检查，挂在构建脚本里：不过就构建失败、不导出。

检查项
  1. 静态相交：任意两个对象的网格面相交（BVH 三角形级）→ 报出来；只有白名单里**写明理由**的
     故意接触可以放行。整个包含在另一个实体里的件（藏在厂房里的运兵车、藏在井里的炮塔）面不相交，
     天然通过——但一旦伸出来就会被抓到。
  2. 扫掠相交：把 `MechDemoMotion` 的时间线移植过来（见 `pose_parts`），按固定步长采样整条循环，
     每一帧对全部可动件做 1. 的检查。隐藏件（缩放 < 0.01）跳过。
  3. 落地：静态道具 / 基座最低点必须贴着甲板或别的件的顶面。
  4. 布局：六件机关的足迹两两不重叠、间距 ≥ MIN_GAP；全部落在甲板红线内；每件的“通路 /
     操作空间”矩形（`CLEAR_ZONES`）里不许有别的机关足迹或道具；道具之间不重叠、离机关 ≥ PROP_GAP。
     通路表就是摆位的依据：每条写明是干什么用的。

接触与穿透（“允许接触、不允许穿插”的可执行定义）：两个对象的三角形面相交时算交线段，
交线段落在两个面的**内部**（离边 > 2 mm）才是穿透；只碰到边或点的是贴合——零件坐在基座上、
货柜叠放、步道砖拼接都是贴合，放行。白名单只登记机构上必然的嵌套（液压杆伸进液压缸），写明理由。

用法（Blender 无头）：
  blender -b --factory-startup -P tools/blender/scene/mechdemo/build_anim.py -- --qa-only   # 只审计
  blender -b --factory-startup -P tools/blender/scene/mechdemo/build_anim.py                # 审计→渲染→导出
构建末尾调用 `run_qa(objs, strict=True)` 当门禁：审计不过就停、不导出 FBX。
不查的（已知边界）：同一对象内部的自交（细节件“贴在面上”本来就嵌进壳体 1～3 cm）；
整个包在另一个实体体积里、面不相交的件（藏在厂房里的运兵车、藏在井里的炮塔是设计）。
"""

import json
import math
import os

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

import mech_anim as MA

HIDDEN = 0.001          # 隐藏件缩放系数（与 Unity 侧 MechDemoTimeline.Hidden 同值）；缩放不大于它的件不参与相交检查
STEP = 0.05            # 扫掠采样步长（秒）
CYCLE = 41.6           # 四条时间线的最小公倍周期：冲压 5.2 / 碉堡 10.4 / 工厂 16 / 精炼 8
MIN_GAP = 1.0          # 机关足迹之间最小净距（m）
PROP_GAP = 0.3         # 道具离机关足迹最小净距（m）
EDGE_MARGIN = 0.5      # 一切物体离甲板红线的最小距离（m）
FOOTPRINT_Z = 2.0      # 占地只算这个高度以下的落地部分（m）
DECK_HALF = (16.0, 12.0)

UP = Vector((0.0, 0.0, 1.0))       # Blender z = Unity 父坐标 y
FWD = Vector((0.0, 1.0, 0.0))      # Blender y = Unity 父坐标 z（炮管 / 翻斗车“前”）

# 故意接触白名单：(对象 A, 对象 B, 理由)。没写理由的不许加。
# 机构上必然的嵌套才登记；能用净空解决的（轮子骑轨、矿块坐在车里、闪光套在炮口上）一律用净空。
WHITELIST = {
    ("Anim_Press_Ram", "Anim_Press_Base"): "液压杆从滑块原点向上伸进横梁里的液压缸",
}
# 这些对象不参与相交检查（支撑面 / 远景）
SKIP_NAMES = {"Demo_Sea", "Anim_Stage"}
# 特效粒子（名字带这些标签）：粒子之间不互查；同机关的粒子 × 实体不查，见 fx_owner_rule
FX_TAGS = ("_Steam_", "_Smoke_", "_Flash")


def _zones():
    """通路 / 操作空间（Blender xy 矩形 x0, y0, x1, y1, 用途）：里面不许有别的机关足迹或道具。
    从 mech_anim.LAYOUT 推出来，摆位和约束不会各说各话。这张表就是摆位依据的一部分。"""
    fx, fy = MA.LAYOUT["factory"]
    px, py = MA.LAYOUT["press"]
    rx, ry = MA.LAYOUT["refinery"]
    bx, by = MA.LAYOUT["bunker"]
    x0, x1, y0, y1 = MA.LIFT_PIT
    return {
        "factory_vehicle_route": (x0, y0, x1, y1, "运兵车出厂门驶上升降台：门前的车道 + 竖井"),
        "press_output": (fx + 4.6 + 0.05, fy - 3.6, px - 5.4 - 0.05, py + 3.5,
                         "冲压出料端 → 工厂 的物料通道（两机之间）"),
        "press_feed": (px + 5.15 + 0.05, ry - 6.3 + 0.05, rx - 2.0 - 0.05, py + 3.5,
                       "精炼厂 → 冲压进料端 的物料通道（两机之间）"),
        "bunker_front": (bx - 3.2, by - 6.2, bx + 3.2, by - 3.1, "碉堡正面射界（炮塔升起后左右扫射）"),
        "main_aisle": (x1, -1.4, MA.LAYOUT["cooling"][0] - 2.1, 0.5, "主通道：沿后排前脸横穿全场"),
    }


CLEAR_ZONES = _zones()
ZONE_OWNER = {"factory_vehicle_route": "Anim_Factory_Base"}

# 道具归属（摆位依据的另一部分）：道具名 → (区域说明, 理由)。没登记的道具 → 布局检查失败。
PROP_RULES = {
    "Prop_FuelTank": ("右前角公用设施区", "存精炼厂出的油，和冷却塔作伴，贴边"),
    "Prop_PipeRack": ("左缘中段", "管路上岸的入口，贴左缘"),
    "Prop_Container_A": ("左前物流堆场", "物资货柜，贴前缘"),
    "Prop_Container_B": ("左前物流堆场", "物资货柜，叠在 A 上"),
    "Prop_Container_C": ("左前物流堆场", "物资货柜，贴前缘"),
    "Prop_Container_D": ("右前角", "油罐边的物资柜"),
    "Prop_Crate_A": ("冲压线前脸靠墙（出料端）", "出料斗前的散货箱，不进主通道"),
    "Prop_Crate_B": ("冲压线前脸靠墙", "散货箱"),
    "Prop_Crate_C": ("右前物流区", "物资货箱，和油罐 / 货柜作伴，贴前缘"),
    "Prop_Crate_D": ("右前物流区", "物资货箱，贴前缘"),
    "Prop_Lamp_A": ("主通道边", "主通道照明"),
    "Prop_Lamp_B": ("主通道边", "主通道照明"),
    "Prop_Pipe": ("精炼厂→冷却塔", "冷却水管，两端接机器"),
    "Prop_Tile_0": ("冲压砧座正前方", "操作位步道砖"),
    "Prop_Tile_1": ("冲压砧座正前方", "操作位步道砖"),
}


# ---------------------------------------------------------------------------
# 时间线移植（源：checkers-brawl/Assets/Scripts/CheckersBrawl/Rendering/Pixelart/MechDemoMotion.cs）
# 机构常量（站位 / 行程 / 枢轴 / 门段参数）直接取自 mech_anim，C# 那边用的是从 mech_anim 导出的
# 同一组常量（MechDemoRig.cs）；这里只移植时间点与曲线。改任何一边的时间点，另一边必须同步——
# 两边的整条循环有契约测试逐帧比对（MechDemoTimelineTests）。
# 坐标：Unity 父坐标 (x, y, z) → Blender (x, z, y)；绕 Unity y 轴的 yaw → Blender 绕 z 轴 −θ；
# 绕 Unity z 轴 → Blender 绕 y 轴 −θ；绕 Unity x 轴 → Blender 绕 x 轴 −θ。
# ---------------------------------------------------------------------------
PRESS_PERIOD, BUNKER_PERIOD = MA.PRESS_PERIOD, MA.BUNKER_PERIOD
FACTORY_PERIOD, REFINERY_PERIOD = MA.FACTORY_PERIOD, MA.REFINERY_PERIOD
STEAM_PERIOD = MA.STEAM_PERIOD


def _tween(t, t0, t1):
    return min(1.0, max(0.0, (t - t0) / (t1 - t0))) if t1 > t0 else (1.0 if t >= t1 else 0.0)


def _ease(u):
    return u * u * (3.0 - 2.0 * u)


def _ease_in(u):
    return u * u


def _lerp(a, b, u):
    return a + (b - a) * u


def pose_parts(rest, t):
    """返回 {对象名: (位置, 旋转矩阵 3x3, 缩放)}；rest = {对象名: (位置, 旋转矩阵, 缩放)} 的静止变换。"""
    out = {}

    def put(name, pos=None, rot=None, scale=None):
        p, r, s = out.get(name, rest[name])
        out[name] = (pos if pos is not None else p, rot if rot is not None else r,
                     scale if scale is not None else s)

    def rot_x(deg):
        return Matrix.Rotation(math.radians(-deg), 3, "X")

    def rot_z(deg):
        return Matrix.Rotation(math.radians(-deg), 3, "Z")

    def hidden(name):
        put(name, scale=Vector((HIDDEN, HIDDEN, HIDDEN)))

    # 冲压线 5.2 s：0～0.5 步进 → 0.45～0.75 新料箱从料仓落到进料站（上一块走开之后）→ 1.0～1.35 砸下
    #   （料箱跟随滑块底面压扁）
    #   → 2.0～3.3 抬起（料箱回弹）→ 停；到出料站的料箱 0.5～0.8 落进出料井
    cycle = math.floor(t / PRESS_PERIOD)
    tp = t - cycle * PRESS_PERIOD
    step = _ease(_tween(tp, 0.0, 0.5))
    st = MA.press_stations()
    origin = rest["Anim_Press_Billet_0"][0] - st[0]
    ram = "Anim_Press_Ram"
    drop = _ease_in(_tween(tp, 1.0, 1.35)) - _ease(_tween(tp, 2.0, 3.3))
    ram_bottom = rest[ram][0].z + MA.PRESS_RAM_BOTTOM - MA.PRESS_RAM_DROP * drop
    top0 = st[0].z + MA.BILLET_SIZE[2]
    squash = min(1.0, max(0.0, (top0 - ram_bottom + 0.005)
                          / (MA.BILLET_SIZE[2] * (1.0 - MA.BILLET_SQUASH_Z))))
    if ram in rest:
        put(ram, pos=rest[ram][0] + UP * (-MA.PRESS_RAM_DROP * drop))
    for i in range(4):
        name = "Anim_Press_Billet_%d" % i
        k = (i + cycle) % 5
        vis = 1.0
        if k == 4:
            # 上一周期落进出料井的那块 → 这周期等上一块走开后，从料仓口掉到进料站
            if tp < 0.45:
                hidden(name)
                continue
            f = _ease_in(_tween(tp, 0.45, 0.75))
            pos = origin + st[0] + UP * (MA.PRESS_HOPPER_RISE * (1.0 - f))
        else:
            a, b = st[k], st[k + 1]
            pos = origin + Vector((_lerp(a.x, b.x, step), _lerp(a.y, b.y, step),
                                   _lerp(a.z, b.z, step)))
            if k == 3:
                f = _ease_in(_tween(tp, 0.5, 0.8))
                pos += UP * (-MA.PRESS_WELL_DROP * f)
                if f >= 1.0:
                    hidden(name)
                    continue
        q = 1.0 if k in (2, 3) else (squash if k == 1 else 0.0)
        put(name, pos=pos, scale=Vector(((1.0 + 0.3 * q) * vis, (1.0 + 0.3 * q) * vis,
                                         (1.0 - (1.0 - MA.BILLET_SQUASH_Z) * q) * vis)))
    for i in range(2):
        name = "Anim_Press_Steam_%d" % i
        p = (tp - 1.35 - i * 0.08) / 0.7
        if p < 0.0 or p > 1.0:
            hidden(name)
            continue
        put(name, scale=Vector.Fill(3, math.sin(p * math.pi) * (0.8 + 0.6 * p)))
        d = Vector((0.0, -0.4 * p, 0.9 * p)) if i == 0 else Vector((0.3 * p, 0.0, 0.9 * p))
        put(name, pos=rest[name][0] + d)

    # 碉堡 10.4 s：2.5～3.7 开盖 → 3.9～4.9 升起 → 4.9～8.1 扫射两发 → 8.1～9.1 缩回 → 9.2～10.4 关盖
    #   开盖 = 开度前 60% 前扇对折 180° 叠到后扇上，后 70% 两扇一起绕后铰链向后掀到竖直（两段重叠）
    tb = t % BUNKER_PERIOD
    open_ = _ease(_tween(tb, 2.5, 3.7)) - _ease(_tween(tb, 9.2, 10.4))
    fold = _ease(_tween(open_, 0.0, 0.6))
    swing = _ease(_tween(open_, 0.3, 1.0))
    rot_b = rot_x(MA.BUNKER_DOOR_OPEN * swing)
    rot_f = rot_x(MA.BUNKER_DOOR_FOLD * fold)
    hinge_b = rest["Anim_Bunker_Door_B"][0]
    hinge_f = rest["Anim_Bunker_Door_F"][0]
    put("Anim_Bunker_Door_B", rot=rot_b)
    put("Anim_Bunker_Door_F", pos=hinge_b + rot_b @ (hinge_f - hinge_b), rot=rot_b @ rot_f)
    rise = _ease(_tween(tb, 3.9, 4.9)) - _ease(_tween(tb, 8.1, 9.1))
    u = (tb - 4.9) / 3.2
    sweep, shot = 0.0, 0.0
    if 0.0 <= u <= 1.0:
        sweep = -math.sin(u * 2.0 * math.pi) * MA.BUNKER_SWEEP
        for i in range(2):
            p = (u - (0.2 + i * 0.45)) / 0.12
            if 0.0 <= p <= 1.0:
                shot = max(shot, math.sin(p * math.pi))
    aim = rot_z(sweep)
    turret_pos = (rest["Anim_Bunker_Turret"][0] + UP * (MA.BUNKER_RISE * rise)
                  + (aim @ FWD) * (0.15 * shot))
    put("Anim_Bunker_Turret", pos=turret_pos, rot=aim)
    # 闪光原点在炮口正前方：跟着炮塔轴心平移 + 绕炮塔轴心转
    muzzle = rest["Anim_Bunker_Flash"][0] - rest["Anim_Bunker_Turret"][0]
    put("Anim_Bunker_Flash", pos=turret_pos + aim @ muzzle, rot=aim,
        scale=Vector.Fill(3, max(HIDDEN, shot * 1.2)))
    alert = 2.5 < tb < 10.0
    put("Anim_Bunker_Beacon", scale=Vector.Fill(3, (1.4 if (t % 0.5) < 0.25 else 0.5) if alert else 0.7))

    # 战车工厂 16 s：1～2.2 开门 → 2.4～5.4 出车（车尾 4.6 驶出门洞）→ 4.7～6.7 关门 → 8～10 沉降
    #   → 10.5 车“送走”（井底看不见时回厂房）→ 11～12.6 空台回升
    tf = t % FACTORY_PERIOD
    door = _ease(_tween(tf, 1.0, 2.2)) - _ease(_tween(tf, 4.7, 6.7))
    for i in range(MA.FACTORY_SLATS):
        name = "Anim_Factory_Door_%d" % i
        dz, sz = MA.slat_pose(i, door)
        put(name, pos=rest[name][0] + UP * dz, scale=Vector((1.0, 1.0, sz)))
    drive = _ease(_tween(tf, 2.4, 5.4))
    lower = _tween(tf, 8.0, 10.0)
    lower = lower * lower
    lift_down = lower - _ease(_tween(tf, 11.0, 12.6))
    lift = "Anim_Factory_Lift"
    put(lift, pos=rest[lift][0] + UP * (-MA.FACTORY_LIFT_DROP * lift_down))
    carrier = "Anim_Factory_Carrier"
    if tf < 10.5:
        put(carrier, pos=Vector((_lerp(rest[carrier][0].x, rest[lift][0].x, drive),
                                 _lerp(rest[carrier][0].y, rest[lift][0].y, drive),
                                 rest[carrier][0].z - MA.FACTORY_LIFT_DROP * lower)))
    for i in range(2):
        name = "Anim_Factory_Smoke_%d" % i
        p = (t + i * 1.2) % 2.4 / 2.4
        s = p / 0.15 if p < 0.15 else ((1.0 - p) / 0.2 if p > 0.8 else 1.0)
        put(name, scale=Vector.Fill(3, max(HIDDEN, s * (0.6 + 0.5 * p))),
            pos=rest[name][0] + Vector((0.5 * p, 0.3 * p, 1.6 * p)))
    lamp_alert = 0.8 < tf < 7.0
    put("Anim_Factory_Lamp", scale=Vector.Fill(3, (1.0 if (t % 0.4) < 0.2 else 0.5) if lamp_alert else 0.7))

    # 精炼厂 8 s：翻斗车全程骑在陡轨上 → 0.6～2.6 上升 → 2.6～3.2 绕前下棱翻 90°
    #   → 3.2～3.75 矿块沿槽滑出、落进漏斗（最后 0.055 s 在漏斗里缩没）→ 3.7～4.3 回正 → 4.6～6.6 下降
    #   → 6.9 起矿块依次从侧面料仓经溜槽滑出、越过车帮、落进车里（每块 0.55 s，错开 0.2 s）
    tr = t % REFINERY_PERIOD
    up = _ease(_tween(tr, 0.6, 2.6)) - _ease(_tween(tr, 4.6, 6.6))
    tip = MA.REFINERY_TIP * (_ease(_tween(tr, 2.6, 3.2)) - _ease(_tween(tr, 3.7, 4.3)))
    rot = rot_x(tip)
    top_rot = rot_x(MA.REFINERY_TIP)
    pivot = MA.REFINERY_SKIP_PIVOT
    skip_rest = rest["Anim_Refinery_Skip"][0]
    travel = MA.REFINERY_SKIP_TOP - MA.REFINERY_SKIP_BOTTOM

    def skip_node(u, r):
        return skip_rest + travel * u + pivot + r @ (-pivot)

    node = skip_node(up, rot)
    put("Anim_Refinery_Skip", pos=node, rot=rot)
    put("Anim_Refinery_Drum", rot=rot_x(t * 28.0))
    top_node = skip_node(1.0, top_rot)
    slide = Vector(MA.REFINERY_DUMP_SLIDE)
    chute_from = skip_rest + (MA.REFINERY_CHUTE_FROM - MA.REFINERY_SKIP_BOTTOM)
    chute_to = skip_rest + (MA.REFINERY_CHUTE_TO - MA.REFINERY_SKIP_BOTTOM)
    one = Vector.Fill(3, 1.0)
    ident = Matrix.Identity(3)
    for i, off in enumerate(MA.REFINERY_ORE):
        name = "Anim_Refinery_Ore_%d" % i
        offset = Vector(off)
        if tr < 3.2:
            put(name, pos=node + rot @ offset, rot=rot, scale=one)
        elif tr < 3.75:
            w = (tr - 3.2) / 0.55
            p0 = top_node + top_rot @ offset
            if w < 0.35:
                d = slide * (w / 0.35)
            else:
                d = slide + Vector(MA.REFINERY_DUMP_FALL) * (((w - 0.35) / 0.65) ** 2)
            put(name, pos=p0 + d, rot=top_rot,
                scale=Vector.Fill(3, max(HIDDEN, 1.0 - _tween(w, 0.9, 1.0))))
        else:
            t0 = 6.9 + i * 0.2
            if tr < t0:
                hidden(name)
                continue
            seat = skip_rest + offset
            over = Vector((seat.x, seat.y, skip_rest.z + MA.REFINERY_RELOAD_HEIGHT))
            w = tr - t0
            if w < 0.25:
                put(name, pos=chute_from.lerp(chute_to, _ease(w / 0.25)), rot=ident, scale=one)
            elif w < 0.40:
                put(name, pos=chute_to.lerp(over, _ease((w - 0.25) / 0.15)), rot=ident, scale=one)
            else:
                put(name, pos=over.lerp(seat, _ease_in(min(1.0, (w - 0.40) / 0.15))), rot=ident,
                    scale=one)

    # 雷达 / 冷却塔
    put("Anim_Radar_Dish", rot=rot_z(t * 22.0))
    put("Anim_Radar_Beacon", scale=Vector.Fill(3, 1.2 if (t % 1.2) < 0.6 else 0.5))
    put("Anim_Cooling_Fan", rot=rot_z(t * 150.0))
    for i in range(4):
        name = "Anim_Cooling_Steam_%d" % i
        p = (t + i * 0.8) % STEAM_PERIOD / STEAM_PERIOD
        s = math.sin(min(p * 1.15, 1.0) * math.pi) * (0.5 + 0.7 * p)
        put(name, scale=Vector.Fill(3, max(HIDDEN, s)),
            pos=rest[name][0] + Vector((0.0, -0.8 * p, 1.8 * p)))
    return out


# ---------------------------------------------------------------------------
# 几何工具
# ---------------------------------------------------------------------------
class Geo(object):
    """一个对象的世界空间网格 + BVH + AABB。"""

    def __init__(self, obj):
        self.name = obj.name
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        bm.transform(obj.matrix_world)
        self.bm = bm
        self.tree = BVHTree.FromBMesh(bm, epsilon=0.0)
        self.faces = [f.calc_center_median() for f in bm.faces]
        self.fverts = [[v.co.copy() for v in f.verts] for f in bm.faces]
        self.lo = Vector((min(v.co.x for v in bm.verts), min(v.co.y for v in bm.verts),
                          min(v.co.z for v in bm.verts)))
        self.hi = Vector((max(v.co.x for v in bm.verts), max(v.co.y for v in bm.verts),
                          max(v.co.z for v in bm.verts)))

    def free(self):
        self.bm.free()


def rest_transforms(objs):
    rest = {}
    for o in objs:
        if o.type == "MESH" and o.name not in SKIP_NAMES:
            rot = o.matrix_world.to_3x3().normalized()
            scale = o.matrix_world.to_scale()
            rest[o.name] = (o.matrix_world.translation.copy(), rot, Vector(scale))
    return rest


def world_matrix(pos, rot, scale):
    return Matrix.Translation(pos) @ (rot @ Matrix.Diagonal(scale)).to_4x4()


def make_geo(obj, pos, rot, scale):
    saved = obj.matrix_world.copy()
    obj.matrix_world = world_matrix(pos, rot, scale)
    bpy.context.view_layer.update()
    geo = Geo(obj)
    obj.matrix_world = saved
    return geo


def aabb_overlap(a, b, margin=0.0):
    return all(a.lo[i] - margin <= b.hi[i] and b.lo[i] - margin <= a.hi[i] for i in range(3))


CONTACT_TOL = 0.002     # 贴合判定容差（m）：交线段离三角形边的距离不超过它 = 只碰到边/点，不算穿模


def _tri_plane_cuts(t, n, d):
    """三角形 t 与平面 n·x = d 的交点（0～2 个）。"""
    dist = [n.dot(p) - d for p in t]
    out = []
    for i in range(3):
        j = (i + 1) % 3
        if dist[i] * dist[j] < 0.0:
            out.append(t[i] + (t[j] - t[i]) * (dist[i] / (dist[i] - dist[j])))
    return out


def _edge_dist(p, t):
    """点 p（在三角形平面上）到三条边的最小距离。"""
    best = None
    for i in range(3):
        a, b = t[i], t[(i + 1) % 3]
        ab = b - a
        u = max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared))
        d = (p - (a + ab * u)).length
        best = d if best is None else min(best, d)
    return best


def _segment_crosses(ta, tb):
    """两个相交三角形是不是“面穿过面”：是就返回交线重叠段的中点，否则 None。

    算法：两张平面的交线分别截两个三角形得两段线段，取重叠段；重叠段中点离两个三角形的边都
    超过 CONTACT_TOL 才是面穿过面。零件坐在基座上 / 货柜叠放 / 步道砖拼接 / 燕尾槽互相咬合
    这类接触，交线只贴着边或点，判为贴合。"""
    na = (ta[1] - ta[0]).cross(ta[2] - ta[0])
    nb = (tb[1] - tb[0]).cross(tb[2] - tb[0])
    if na.length_squared < 1e-14 or nb.length_squared < 1e-14:
        return None
    na.normalize()
    nb.normalize()
    if abs(na.dot(nb)) > 0.9999:        # 共面 / 平行：BVH 报出来的只可能是数值噪声的擦边
        return None
    ca = _tri_plane_cuts(ta, nb, nb.dot(tb[0]))
    cb = _tri_plane_cuts(tb, na, na.dot(ta[0]))
    if len(ca) < 2 or len(cb) < 2:
        return None
    d = na.cross(nb)                     # 两张平面的交线方向
    sin_t = d.length
    if sin_t < 1e-6:
        return None
    d.normalize()
    # 交线上的一点：解 na·p = da、nb·p = db
    p0 = (nb.cross(d) * na.dot(ta[0]) + d.cross(na) * nb.dot(tb[0])) / sin_t
    a0, a1 = sorted(d.dot(p - p0) for p in ca)
    b0, b1 = sorted(d.dot(p - p0) for p in cb)
    lo, hi = max(a0, b0), min(a1, b1)
    if hi <= lo:
        return None
    m = p0 + d * ((lo + hi) * 0.5)
    return m if (_edge_dist(m, ta) > CONTACT_TOL and _edge_dist(m, tb) > CONTACT_TOL) else None


def pair_hit(ga, gb):
    """返回 (穿透面对数, 贴合面对数, 穿透区域世界坐标质心)。只有穿透算问题。"""
    pairs = ga.tree.overlap(gb.tree)
    if not pairs:
        return 0, 0, None
    cross, touch, acc = 0, 0, Vector((0.0, 0.0, 0.0))
    for ia, ib in pairs:
        ta, tb = ga.fverts[ia], gb.fverts[ib]
        m = _segment_crosses(ta, tb)
        if m is None:
            touch += 1
            continue
        cross += 1
        acc += m
    return cross, touch, (acc / cross if cross else None)


def whitelist_reason(a, b):
    return WHITELIST.get((a, b)) or WHITELIST.get((b, a))


# ---------------------------------------------------------------------------
# 检查
# ---------------------------------------------------------------------------
def is_fx(name):
    return any(tag in name for tag in FX_TAGS)


def machine_of(name):
    """对象所属机关：Anim_<机关>_... 的机关名；道具 / 甲板返回 None。"""
    parts = name.split("_")
    return parts[1] if parts[0] == "Anim" and len(parts) > 2 else None


def fx_owner_rule(a, b):
    """特效粒子从自己机关的喷口冒出来，头几帧必然在壳体里：同机关的特效 × 实体不查。
    特效 × 别的机关 / 道具照查（蒸汽不该从别的机器里冒出来）。"""
    if is_fx(a) or is_fx(b):
        return machine_of(a) is not None and machine_of(a) == machine_of(b)
    return False


def check_overlaps(objs, rest, t, geos_cache):
    """在时刻 t 对全部对象两两检查；返回 [(a, b, 穿透面数, 贴合面数, 质心, 白名单理由或 None)]。"""
    names = sorted(rest)
    poses = pose_parts(rest, t)
    geos = {}
    for n in names:
        if n in geos_cache:
            geos[n] = geos_cache[n]
            continue
        pos, rot, scale = poses.get(n, rest[n])
        if max(scale) <= HIDDEN:
            continue
        geos[n] = make_geo(objs[n], pos, rot, scale)
    hits = []
    keys = sorted(geos)
    for i, a in enumerate(keys):
        for b in keys[i + 1:]:
            if (is_fx(a) and is_fx(b)) or fx_owner_rule(a, b):
                continue
            if not aabb_overlap(geos[a], geos[b]):
                continue
            count, touch, center = pair_hit(geos[a], geos[b])
            if count:
                hits.append((a, b, count, touch, center, whitelist_reason(a, b)))
    for n in geos:
        if n not in geos_cache:
            geos[n].free()
    return hits


def check_support(objs, rest):
    """静态道具 / 基座：最低点要贴着甲板（z≈0）或别的件的顶面。"""
    names = [n for n in rest if n.startswith("Prop_") or n.endswith("_Base")]
    boxes = {}
    for n in names:
        pos, rot, scale = rest[n]
        g = make_geo(objs[n], pos, rot, scale)
        boxes[n] = (g.lo.copy(), g.hi.copy())
        g.free()
    floating = []
    for n, (lo, hi) in boxes.items():
        if lo.z <= 0.02:
            continue
        supported = False
        for m, (lo2, hi2) in boxes.items():
            if m == n:
                continue
            if (lo.x < hi2.x and lo2.x < hi.x and lo.y < hi2.y and lo2.y < hi.y
                    and abs(hi2.z - lo.z) <= 0.03):
                supported = True
                break
        if not supported:
            floating.append((n, round(lo.z, 3)))
    return floating


def check_layout(objs, rest):
    problems, notes = [], []
    pieces, props = {}, {}
    for n in rest:
        pos, rot, scale = rest[n]
        if n.endswith("_Base") and n.startswith("Anim_"):
            pieces[n] = None
        elif n.startswith("Prop_"):
            props[n] = None
    boxes = {}
    for n in list(pieces) + list(props):
        g = make_geo(objs[n], *rest[n])
        # 占地只算落地部分（FOOTPRINT_Z 以下）：顶部横梁的外挑、高架料仓不算占地
        low = [v.co for v in g.bm.verts if v.co.z <= FOOTPRINT_Z]
        if not low:
            low = [v.co for v in g.bm.verts]
        boxes[n] = (Vector((min(v.x for v in low), min(v.y for v in low), g.lo.z)),
                    Vector((max(v.x for v in low), max(v.y for v in low), g.hi.z)))
        g.free()

    def xy_overlap(a, b, gap=0.0):
        (alo, ahi), (blo, bhi) = boxes[a], boxes[b]
        return (alo.x - gap < bhi.x and blo.x - gap < ahi.x
                and alo.y - gap < bhi.y and blo.y - gap < ahi.y)

    def gap_xy(a, b):
        (alo, ahi), (blo, bhi) = boxes[a], boxes[b]
        dx = max(blo.x - ahi.x, alo.x - bhi.x)
        dy = max(blo.y - ahi.y, alo.y - bhi.y)
        if dx < 0 and dy < 0:
            return -1.0
        return max(dx, dy, 0.0)

    # 机关足迹两两不重叠、净距
    names = sorted(pieces)
    for i, a in enumerate(names):
        for b in names[i + 1:]:
            if xy_overlap(a, b):
                problems.append("机关足迹重叠：%s × %s" % (a, b))
            else:
                g = gap_xy(a, b)
                if g < MIN_GAP:
                    notes.append("机关间距 %.2f m < %.1f：%s × %s" % (g, MIN_GAP, a, b))
    # 甲板红线
    for n, (lo, hi) in boxes.items():
        if (lo.x < -DECK_HALF[0] + EDGE_MARGIN or hi.x > DECK_HALF[0] - EDGE_MARGIN
                or lo.y < -DECK_HALF[1] + EDGE_MARGIN or hi.y > DECK_HALF[1] - EDGE_MARGIN):
            problems.append("出甲板红线：%s x[%.1f,%.1f] y[%.1f,%.1f]" % (n, lo.x, hi.x, lo.y, hi.y))
    # 通路 / 操作空间
    for zone, (x0, y0, x1, y1, why) in CLEAR_ZONES.items():
        for n, (lo, hi) in boxes.items():
            if lo.x < x1 and x0 < hi.x and lo.y < y1 and y0 < hi.y:
                # 自身基座压到自己的通路是设计的一部分（车道从门里出来），只查别的机关与道具
                if n == ZONE_OWNER.get(zone):
                    continue
                problems.append("通路被占：%s 里有 %s（%s）" % (zone, n, why))
    # 道具：登记、不重叠、离机关、离甲板边
    for n in props:
        if n not in PROP_RULES:
            problems.append("道具未登记摆位依据：%s" % n)
    for n in PROP_RULES:
        if n not in props:
            problems.append("登记了摆位依据但场景里没有这件道具：%s" % n)
    pnames = sorted(props)
    def stacked(a, b):
        """上下叠放（一个整体在另一个顶面之上）不算重叠。"""
        (alo, ahi), (blo, bhi) = boxes[a], boxes[b]
        return alo.z >= bhi.z - 0.03 or blo.z >= ahi.z - 0.03

    for i, a in enumerate(pnames):
        for b in pnames[i + 1:]:
            if xy_overlap(a, b) and not stacked(a, b):
                problems.append("道具重叠：%s × %s" % (a, b))
        if a.startswith("Prop_Pipe"):        # 连接管两端就该接到机器上
            continue
        for p in pieces:
            if xy_overlap(a, p, PROP_GAP):
                problems.append("道具离机关 < %.1f m：%s × %s  道具 x[%.2f,%.2f] y[%.2f,%.2f] "
                                "机关 x[%.2f,%.2f] y[%.2f,%.2f]"
                                % (PROP_GAP, a, p, boxes[a][0].x, boxes[a][1].x, boxes[a][0].y,
                                   boxes[a][1].y, boxes[p][0].x, boxes[p][1].x,
                                   boxes[p][0].y, boxes[p][1].y))
    return problems, notes


# ---------------------------------------------------------------------------
def run_qa(objs_list, strict=True, report_path=None, verbose=True):
    objs = {o.name: o for o in objs_list if o.type == "MESH"}
    rest = rest_transforms(objs_list)
    static = {n: objs[n] for n in rest if not n.startswith("Anim_") or n.endswith("_Base")}
    geos_cache = {}
    for n in static:
        geos_cache[n] = make_geo(objs[n], *rest[n])

    # 1) 静态相交（t=0 全部静止件）
    static_hits = []
    names = sorted(geos_cache)
    for i, a in enumerate(names):
        for b in names[i + 1:]:
            if not aabb_overlap(geos_cache[a], geos_cache[b]):
                continue
            count, touch, center = pair_hit(geos_cache[a], geos_cache[b])
            if count:
                static_hits.append((a, b, count, touch, center, whitelist_reason(a, b)))

    # 2) 扫掠
    sweep = {}
    steps = int(round(CYCLE / STEP))
    for k in range(steps):
        t = k * STEP
        for a, b, count, touch, center, reason in check_overlaps(objs, rest, t, geos_cache):
            key = (a, b)
            rec = sweep.setdefault(key, {"t0": t, "t1": t, "max": 0, "center": None,
                                         "reason": reason, "span": []})
            if t - rec["t1"] <= STEP * 1.5:
                rec["t1"] = t
            else:
                rec["span"].append((rec["t0"], rec["t1"]))
                rec["t0"] = rec["t1"] = t
            if count > rec["max"]:
                rec["max"], rec["center"] = count, center
    for rec in sweep.values():
        rec["span"].append((rec["t0"], rec["t1"]))

    # 3) 落地  4) 布局
    floating = check_support(objs, rest)
    layout_problems, layout_notes = check_layout(objs, rest)
    for g in geos_cache.values():
        g.free()

    def fmt(c):
        return "(%.2f, %.2f, %.2f)" % (c.x, c.y, c.z) if c is not None else "?"

    undeclared_static = [h for h in static_hits if not h[5]]
    undeclared_sweep = {k: v for k, v in sweep.items() if not v["reason"]}
    lines = []
    lines.append("[QA] 静态穿透：%d 对（未声明 %d）" % (len(static_hits), len(undeclared_static)))
    for a, b, count, touch, center, reason in static_hits:
        lines.append("    %s × %s : 穿透 %d 面（贴合 %d 面）@ %s%s"
                     % (a, b, count, touch, fmt(center),
                        "  ← 白名单：" + reason if reason else "  ← 未声明"))
    lines.append("[QA] 扫掠穿透（%d 个采样点）：%d 对（未声明 %d）"
                 % (steps, len(sweep), len(undeclared_sweep)))
    for (a, b), v in sorted(sweep.items()):
        span = ", ".join("%.2f~%.2f" % s for s in v["span"][:4])
        lines.append("    %s × %s : 最多 %d 面 @ %s  t=%s%s"
                     % (a, b, v["max"], fmt(v["center"]), span,
                        "  ← 白名单：" + v["reason"] if v["reason"] else "  ← 未声明"))
    lines.append("[QA] 浮空：%d 件" % len(floating))
    for n, z in floating:
        lines.append("    %s 最低点 z=%.3f" % (n, z))
    lines.append("[QA] 布局问题：%d 条" % len(layout_problems))
    for p in layout_problems:
        lines.append("    " + p)
    for n in layout_notes:
        lines.append("    （提示）" + n)
    report = chr(10).join(lines)
    if verbose:
        print(report, flush=True)
    if report_path:
        def vec(c):
            return [round(c.x, 4), round(c.y, 4), round(c.z, 4)] if c is not None else None
        with open(report_path, "w", encoding="utf-8") as handle:
            json.dump({"static": [[h[0], h[1], h[2], h[3], vec(h[4]), h[5]] for h in static_hits],
                       "sweep": {"%s|%s" % k: {"max": v["max"], "center": vec(v["center"]),
                                               "reason": v["reason"], "span": v["span"]}
                                 for k, v in sweep.items()},
                       "floating": [[n, z] for n, z in floating],
                       "layout": layout_problems, "notes": layout_notes},
                      handle, ensure_ascii=False, indent=1)
    failed = bool(undeclared_static or undeclared_sweep or floating or layout_problems)
    print("[QA] 结果：%s" % ("失败" if failed else "通过"), flush=True)
    if failed and strict:
        raise ValueError("[scene_qa] 审计失败，见上方报告；修正或把故意接触登记进 WHITELIST（写明理由）")
    return failed


# ---------------------------------------------------------------------------
# 导出：Unity 侧的机构常量（生成 C#）+ 姿态快照（契约测试用）
# ---------------------------------------------------------------------------
def _num(v):
    return "%.6gf" % v


def _uvec(v):
    """Blender (x, y, z) → Unity 父坐标 (x, z, y)。"""
    return "new Vector3(%s, %s, %s)" % (_num(v[0]), _num(v[2]), _num(v[1]))


def csharp_rig_text():
    """从 mech_anim 的机构常量生成 MechDemoRig.cs。Unity 驱动只认这份，两边不会各手抄一组数字。"""
    st = MA.press_stations()
    rel = [p - st[0] for p in st]
    travel = MA.REFINERY_SKIP_TOP - MA.REFINERY_SKIP_BOTTOM
    chute_from = MA.REFINERY_CHUTE_FROM - MA.REFINERY_SKIP_BOTTOM
    chute_to = MA.REFINERY_CHUTE_TO - MA.REFINERY_SKIP_BOTTOM
    consts = [
        ("循环周期（秒）", "PressPeriod", MA.PRESS_PERIOD), ("", "BunkerPeriod", MA.BUNKER_PERIOD),
        ("", "FactoryPeriod", MA.FACTORY_PERIOD), ("", "RefineryPeriod", MA.REFINERY_PERIOD),
        ("", "SteamPeriod", MA.STEAM_PERIOD),
        ("冲压线", "BilletHeight", MA.BILLET_SIZE[2]), ("", "BilletSquashY", MA.BILLET_SQUASH_Z),
        ("", "PressRamDrop", MA.PRESS_RAM_DROP), ("", "PressRamBottom", MA.PRESS_RAM_BOTTOM),
        ("", "PressHopperRise", MA.PRESS_HOPPER_RISE), ("", "PressWellDrop", MA.PRESS_WELL_DROP),
        ("碉堡", "BunkerDoorOpen", MA.BUNKER_DOOR_OPEN), ("", "BunkerDoorFold", MA.BUNKER_DOOR_FOLD),
        ("", "BunkerSweep", MA.BUNKER_SWEEP),
        ("", "BunkerRise", MA.BUNKER_RISE),
        ("战车工厂", "FactorySlats", int(MA.FACTORY_SLATS)),
        ("", "FactorySlatPitch", MA.FACTORY_SLAT_PITCH), ("", "FactorySlatZ0", MA.FACTORY_SLAT_Z0),
        ("", "FactorySlatMouth", MA.FACTORY_SLAT_MOUTH), ("", "FactorySlatWind", MA.FACTORY_SLAT_WIND),
        ("", "FactorySlatChain", MA.FACTORY_SLAT_CHAIN), ("", "FactorySlatWindow", MA.FACTORY_SLAT_WINDOW),
        ("", "FactorySlatSlot0", MA.FACTORY_SLAT_SLOT0),
        ("", "FactorySlatSlotPitch", MA.FACTORY_SLAT_SLOT_PITCH),
        ("", "FactorySlatHeight", MA.FACTORY_SLAT_H), ("", "FactoryLiftDrop", MA.FACTORY_LIFT_DROP),
        ("精炼厂", "RefineryTip", MA.REFINERY_TIP),
        ("", "RefineryReloadHeight", MA.REFINERY_RELOAD_HEIGHT),
    ]
    out = [
        "// <auto-generated>",
        "// 由 tools/blender/scene/mechdemo/scene_qa.py 生成（build_anim.py 每次构建重写），不要手改；",
        "// 要改机构就改 tools/blender/scene/mechdemo/mech_anim.py 再重新构建。",
        "// 机关展示场的机构常量：与 Blender 建模脚本是同一组数，坐标已换成 Unity 父坐标系",
        "// （父坐标 Y 朝上、Z = Blender y）。扫掠审计（scene_qa）查的就是这组数定义的几何。",
        "// </auto-generated>",
        "using UnityEngine;",
        "",
        "namespace CheckersBrawl.Rendering.Pixelart",
        "{",
        "    public static class MechDemoRig",
        "    {",
    ]
    for comment, name, value in consts:
        if comment:
            out.append("        // " + comment)
        kind = "int" if isinstance(value, int) else "float"
        out.append("        public const %s %s = %s;" % (kind, name, value if kind == "int" else _num(value)))
    out += [
        "",
        "        /// <summary>料箱五站位（相对第一块料箱的静止位，父坐标系）：进料 / 左辊道 / 砧座 / 右辊道 / 出料井。</summary>",
        "        public static readonly Vector3[] PressStations =",
        "        {",
    ]
    for p in rel:
        out.append("            %s," % _uvec(p))
    out += [
        "        };",
        "",
        "        /// <summary>矿块在翻斗车里的静止偏移（父坐标系）。</summary>",
        "        public static readonly Vector3[] OreOffsets =",
        "        {",
    ]
    for off in MA.REFINERY_ORE:
        out.append("            %s," % _uvec(off))
    out += [
        "        };",
        "",
        "        // 翻斗车：底站位 → 顶站位的行程、翻转枢轴（相对节点静止位，父坐标系）",
        "        public static readonly Vector3 SkipTravel = %s;" % _uvec(travel),
        "        public static readonly Vector3 SkipPivot = %s;" % _uvec(MA.REFINERY_SKIP_PIVOT),
        "        // 卸矿：矿块沿槽平移出去、再落进漏斗的位移（父坐标系）",
        "        public static readonly Vector3 DumpSlide = %s;" % _uvec(MA.REFINERY_DUMP_SLIDE),
        "        public static readonly Vector3 DumpFall = %s;" % _uvec(MA.REFINERY_DUMP_FALL),
        "        // 装矿：矿块在溜槽上端 / 溜槽口的中心（相对翻斗车静止位，父坐标系）",
        "        public static readonly Vector3 ChuteFrom = %s;" % _uvec(chute_from),
        "        public static readonly Vector3 ChuteTo = %s;" % _uvec(chute_to),
        "",
        "        /// <summary>卷帘门第 i 段在开门进度 p 下的 (节点抬高量, 高度缩放)，与 mech_anim.slat_pose 同式。</summary>",
        "        public static void SlatPose(int i, float p, out float rise, out float squash)",
        "        {",
        "            float z0 = FactorySlatZ0 + FactorySlatPitch * i;",
        "            float reach = (1f - FactorySlatWindow) * (FactorySlatMouth - z0) / FactorySlatChain;",
        "            float flat = 1f - FactorySlatWind / FactorySlatHeight;",
        "            float chain = FactorySlatChain * Mathf.Min(p, reach) / (1f - FactorySlatWindow);",
        "            float q = (p - reach) / FactorySlatWindow;",
        "            if (q <= 0f)",
        "            {",
        "                rise = chain;",
        "                squash = 1f;",
        "            }",
        "            else if (q >= 1f)",
        "            {",
        "                rise = FactorySlatSlot0 + FactorySlatSlotPitch * i - z0;",
        "                squash = flat;",
        "            }",
        "            else if (q < 0.6f)",
        "            {",
        "                float e = FactorySlatWind * q / 0.6f;",
        "                rise = chain + e;",
        "                squash = 1f - e / FactorySlatHeight;",
        "            }",
        "            else",
        "            {",
        "                float slot = FactorySlatSlot0 + FactorySlatSlotPitch * i;",
        "                rise = chain + FactorySlatWind + (slot - FactorySlatMouth - FactorySlatWind)"
                       " * (q - 0.6f) / 0.4f;",
        "                squash = flat;",
        "            }",
        "        }",
        "    }",
        "}",
        "",
    ]
    return "\n".join(out)


def pose_sample_times():
    """姿态快照的采样时刻：每条时间线的关键帧前后 0.04 s（取第一圈和最后一圈，绝对时间不同）
    + 整圈 2 s 网格。关键帧本体不采——两边取模的浮点误差会让边界相位各归一边。"""
    reload_keys = tuple(6.9 + 0.2 * i + d for i in range(3) for d in (0.0, 0.25, 0.40, 0.55))
    keys = {
        PRESS_PERIOD: (0.0, 0.45, 0.5, 0.75, 0.8, 1.0, 1.35, 2.0, 3.3),
        BUNKER_PERIOD: (2.5, 3.7, 3.9, 4.9, 5.54, 5.924, 6.98, 7.364, 8.1, 9.1, 9.2, 10.0),
        FACTORY_PERIOD: (1.0, 2.2, 2.4, 4.7, 5.4, 6.7, 8.0, 10.0, 10.5, 11.0, 12.6),
        REFINERY_PERIOD: (0.6, 2.6, 3.2, 3.7, 3.75, 4.3, 4.6, 6.6) + reload_keys,
    }
    # 网格点错开 0.04：整数秒正好落在信标 / 灯的闪烁边界上，两边取模的浮点误差会各归一边
    ts = set(float(i) + 0.04 for i in range(0, int(CYCLE) + 1, 2))
    for period, ks in keys.items():
        last = int((CYCLE - max(ks)) // period)
        for n in (0, last):
            for k in ks:
                base = n * period + k
                ts.update(x for x in (base - 0.04, base + 0.04) if 0.0 <= x <= CYCLE)
    return sorted(ts)


def _fmt(values):
    return " ".join("%.6f" % v for v in values)


def _u_pos(p):
    return [p.x, p.z, p.y]


def _u_quat(q):
    return [q.x, q.z, q.y, -q.w]


def dump_pose_text(objs_list, times=None):
    """整条循环在各采样时刻的姿态快照（Unity 父坐标系的文本，每行一个姿态），给
    MechDemoTimelineTests 比对：Blender 这边的 pose_parts（扫掠审计用的）和 Unity 的
    MechDemoTimeline 必须算出同一个动作。
    某时刻没写的节点 = 等于它的静止变换；特效粒子不写（审计对它们不查）。
    格式：`R 节点 pos quat scale` 静止变换；`P t 节点 pos quat [scale]` 姿态（scale 缺省 = 静止缩放）。"""
    rest = rest_transforms(objs_list)
    names = sorted(n for n in rest if n.startswith("Anim_") and not n.endswith("_Base")
                   and not is_fx(n))
    lines = [
        "# mech_anim_poses.txt —— 由 build_anim.py 生成（scene_qa.dump_pose_text），不要手改。",
        "# scene_qa.pose_parts 在各采样时刻的逐节点姿态，Unity 父坐标系（Y 朝上、Z = Blender y）。",
        "# MechDemoTimelineTests 拿它逐帧比对 MechDemoTimeline.Eval：两边算的不是同一个动作就失败。",
        "# R 节点 px py pz qx qy qz qw sx sy sz   静止变换",
        "# P t 节点 px py pz qx qy qz qw [sx sy sz]   姿态；某时刻没写的节点 = 等于静止变换",
    ]
    for n in names:
        pos, rot, scale = rest[n]
        lines.append("R %s %s %s %s" % (n, _fmt(_u_pos(pos)), _fmt(_u_quat(rot.to_quaternion())),
                                        _fmt(_u_pos(scale))))
    for t in (times if times is not None else pose_sample_times()):
        poses = pose_parts(rest, t)
        for n in names:
            pos, rot, scale = poses.get(n, rest[n])
            if scale == rest[n][2] and rest[n][1] == rot and (pos - rest[n][0]).length < 1e-6:
                continue
            line = "P %.4f %s %s %s" % (t, n, _fmt(_u_pos(pos)), _fmt(_u_quat(rot.to_quaternion())))
            if scale != rest[n][2]:
                line += " " + _fmt(_u_pos(scale))
            lines.append(line)
    nl = chr(10)
    return nl.join(lines) + nl
