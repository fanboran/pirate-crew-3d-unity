# -*- coding: utf-8 -*-
"""coralbay/kit_common.py —— 「珊瑚湾·渔火集」公共曲面建模 / 材质 / 出图库。

参考图：docs/images/coral-bay/ref/（船屋/渔市/茅草顶/珊瑚礁/摊位，来源见 README.md）。
建模纪律：形体以参考图临摹为准，曲面件走放样/管状/叶带/布料/噪声置换 + 平滑法线；
`Mesher` 的 box/cyl 只作结构梁柱的起步块，收工前都要倒角或细分。

坐标：Blender Z-up，1 单位 = 1 米；岛体顶面 z=0，向下为岩基；
装配脚本把各件按 WORLD 表平移（+Y 北、-Y 朝镜头）。
"""

import math
import os
import random
import sys

import bpy
import bmesh
from mathutils import Vector, Matrix, Quaternion

HERE = os.path.dirname(os.path.abspath(__file__))
SCENE_DIR = os.path.dirname(HERE)
if SCENE_DIR not in sys.path:
    sys.path.insert(0, SCENE_DIR)

import style_tokens as ST                                        # noqa: E402
from chemplant.kit_common import (                               # noqa: E402
    Mesher as _BaseMesher,
    reset_scene,
    apply_all_transforms,
)

ROOT = os.path.abspath(os.path.join(SCENE_DIR, "..", "..", ".."))
WORK_DIR = os.path.join(ROOT, "external", "coralbay-work")
FBX_DIR = os.path.join(ROOT, "checkers-brawl", "Assets", "Art", "Models", "SceneKit")
SHOT_DIR = os.path.join(ROOT, "docs", "images", "coral-bay")

TAU = math.pi * 2.0


# ---------------------------------------------------------------------------
# 0. 材质：加勒比基础槽 + 珊瑚湾专属色
# ---------------------------------------------------------------------------
#: 参考图定色：青漆木、珊瑚粉/橙/紫、茅草金、帆布奶白、灯笼暖光、鱼鳞银。
#: 名字一律 CB_ 前缀；Unity 侧换装表按槽名同源登记。
CB_SLOTS = {
    "CB_PaintTeal":    ("2E9E9E", 0.62),
    "CB_PaintTealDeep":("1D6E73", 0.64),
    "CB_PaintPink":    ("E8756B", 0.64),
    "CB_PaintCoral":   ("E89A55", 0.64),
    "CB_PaintCream":   ("E8D6AE", 0.66),
    "CB_PaintBlue":    ("3D6E96", 0.64),
    "CB_ThatchLight":  ("D9AE62", 0.88),
    "CB_ThatchMid":    ("B98A45", 0.90),
    "CB_ThatchDark":   ("865B2E", 0.92),
    "CB_CanvasCream":  ("EDDCB4", 0.90),
    "CB_CanvasRed":    ("C4513F", 0.90),
    "CB_CanvasBlue":   ("3F6F9E", 0.90),
    "CB_CanvasGreen":  ("5D8A5A", 0.90),
    "CB_CanvasYellow": ("E3B84A", 0.90),
    "CB_SailWhite":    ("EFE7D3", 0.90),
    "CB_LanternPaper": ("F0B96A", 0.60),
    "CB_LanternGlass": ("F2A24E", 0.35),
    "CB_FishSilver":   ("B9C6CC", 0.52),
    "CB_FishRed":      ("D9553F", 0.58),
    "CB_FishBlue":     ("4A7FA5", 0.58),
    "CB_FishYellow":   ("E8C452", 0.58),
    "CB_FruitOrange":  ("E88833", 0.66),
    "CB_FruitGreen":   ("7FA34A", 0.66),
    "CB_FruitRed":     ("C94A3A", 0.66),
    "CB_FruitYellow":  ("E8C84A", 0.66),
    "CB_Sack":         ("C2A878", 0.92),
    "CB_Clay":         ("B06A45", 0.82),
    "CB_ClayDark":     ("7E4A34", 0.84),
    "CB_ShellPink":    ("E8B9B2", 0.46),
    "CB_ShellCream":   ("F0E0C8", 0.44),
    "CB_Pearl":        ("F5EFF2", 0.18),
    "CB_SeaGlass":     ("7FD6C6", 0.16),
    "CB_Sea":          ("2FA9B8", 0.42),
    "CB_SeaDeep":      ("176B7D", 0.50),
    "CB_Foam":         ("EAF7F2", 0.30),
    "CB_Moss":         ("6E8F4A", 0.90),
    "CB_Barnacle":     ("C9C0A8", 0.80),
    "CB_CoralPink":    ("F08A9A", 0.70),
    "CB_CoralOrange":  ("F2A15A", 0.70),
    "CB_CoralPurple":  ("A87BC0", 0.70),
    "CB_CoralRed":     ("D9635A", 0.70),
    "CB_CoralTeal":    ("62C8B8", 0.70),
    "CB_Fire":         ("FF9A3C", 0.40),
    "CB_Ember":        ("FFCF6A", 0.35),
    "CB_IronDark":     ("4A4741", 0.58),
    "CB_Paper":        ("EFE4C8", 0.92),
    "CB_Ink":          ("2A2A2A", 0.80),
    "CB_GrassDark":    ("2D5A2D", 0.90),
    "CB_RockSun":      ("9A8068", 0.86),
    "CB_RockWarm":     ("6B5343", 0.86),
    "CB_RockShade":    ("4B3A30", 0.88),
    "CB_Smoke":        ("C6CECB", 1.00),
    "CB_CloudWhite":   ("F7F3EA", 1.00),
    "CB_CloudShade":   ("D9E4EA", 1.00),
    "CB_WaterLight":   ("BFEFE7", 0.26),
    "CB_WaterMid":     ("7FD8D2", 0.30),
}

#: 自发光槽（灯笼/炭火）：名字 -> 强度
EMISSIVE = {
    "CB_LanternPaper": 0.9,
    "CB_LanternGlass": 1.3,
    "CB_Fire": 4.0,
    "CB_Ember": 2.0,
}


def _register_slot(name, hex_str, rough):
    """main 分支的 style_tokens 没有 custom_slot；这里直接登记同形状槽位。"""
    h = str(hex_str).lstrip("#")
    ST.SLOTS[name] = {"hex": "#" + h, "roughness": float(rough)}


def register_palette():
    for name, (hex_str, rough) in CB_SLOTS.items():
        _register_slot(name, hex_str, rough)


register_palette()


def _make_material(name):
    mat = bpy.data.materials.get(name)
    if mat is not None:
        return mat
    spec = ST.slot(name)
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    h = spec["hex"].lstrip("#")
    rgb = tuple(int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))
    lin = tuple(c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4 for c in rgb)
    bsdf.inputs["Base Color"].default_value = (*lin, 1.0)
    bsdf.inputs["Roughness"].default_value = float(spec.get("roughness", 0.8))
    bsdf.inputs["Metallic"].default_value = float(spec.get("metallic", 0.0))
    if name in EMISSIVE:
        try:
            bsdf.inputs["Emission Color"].default_value = (*lin, 1.0)
            bsdf.inputs["Emission Strength"].default_value = EMISSIVE[name]
        except Exception:
            pass
    mat["coralbay_slot"] = name
    return mat


# ---------------------------------------------------------------------------
# 1. 曲面建模累加器
# ---------------------------------------------------------------------------
class Surf(_BaseMesher):
    """在 chemplant.Mesher 的顶点/面累加器上加放样曲面原语。

    所有方法都写进同一组 verts/faces；收工时 `to_object()` 合成网格，再用
    `finish(obj, ...)` 加细分/倒角/实体化并应用。材质/平滑标记按面平行存储。
    """

    # -- 放样：一组等点数闭合/开放环，沿环序列连成曲面 ---------------------
    def loft(self, rings, mat="Kit_WoodMid", smooth=True, closed=True,
             cap_start=False, cap_end=False):
        """rings = [[(x,y,z), ...], ...]；相邻环点数必须一致。

        closed=True 时环首尾相连（管/岛体）；cap_* 用 n-gon 封口（朝外绕序）。
        """
        if len(rings) < 2:
            raise ValueError("loft: 至少两环")
        n = len(rings[0])
        for r in rings:
            if len(r) != n:
                raise ValueError("loft: 每环点数必须一致（%d vs %d）" % (n, len(r)))
        verts = []
        for r in rings:
            verts.extend(tuple(p) for p in r)
        faces = []
        span = n if closed else n - 1
        for k in range(len(rings) - 1):
            a = k * n
            b = (k + 1) * n
            for i in range(span):
                j = (i + 1) % n
                faces.append((a + i, a + j, b + j, b + i))
        if cap_start:
            faces.append(tuple(range(n - 1, -1, -1)))
        if cap_end:
            last = (len(rings) - 1) * n
            faces.append(tuple(range(last, last + n)))
        return self.add(verts, faces, mat=mat, smooth=smooth)

    # -- 管状放样：沿路径给半径，截面用平行移动标架 ------------------------
    def tube(self, points, radii, seg=8, mat="Kit_Rope", smooth=True, caps=True,
             up_hint=(0.0, 0.0, 1.0)):
        pts = [Vector(p) for p in points]
        if len(pts) < 2:
            return
        if not isinstance(radii, (list, tuple)):
            radii = [float(radii)] * len(pts)
        if len(radii) != len(pts):
            raise ValueError("tube: radii 数必须等于点数")
        tangents = []
        for i in range(len(pts)):
            if i == 0:
                t = pts[1] - pts[0]
            elif i == len(pts) - 1:
                t = pts[-1] - pts[-2]
            else:
                t = pts[i + 1] - pts[i - 1]
            tangents.append(t.normalized())
        up = Vector(up_hint)
        n = up.cross(tangents[0])
        if n.length < 1e-6:
            n = Vector((1.0, 0.0, 0.0)).cross(tangents[0])
        n.normalize()
        rings = []
        for i, (p, t) in enumerate(zip(pts, tangents)):
            if i > 0:
                q = tangents[i - 1].rotation_difference(t)
                n = (q @ n).normalized()
            b = t.cross(n).normalized()
            r = max(1e-5, float(radii[i]))
            ring = []
            for k in range(seg):
                a = TAU * k / seg
                ring.append(tuple(p + (n * math.cos(a) + b * math.sin(a)) * r))
            rings.append(ring)
        return self.loft(rings, mat=mat, smooth=smooth, closed=True,
                         cap_start=caps, cap_end=caps)

    # -- 任意 2D 剖面沿路径挤出（带圆角的梁/柱/鱼身截面） -------------------
    def profile_tube(self, points, profile, mat="Kit_WoodMid", smooth=True,
                     caps=True, up_hint=(0.0, 0.0, 1.0), scales=None):
        """profile = 逆时针 2D 点列 [(u,v), ...]；u 沿标架 n、v 沿标架 b。"""
        pts = [Vector(p) for p in points]
        if len(pts) < 2:
            return
        if scales is None:
            scales = [1.0] * len(pts)
        tangents = []
        for i in range(len(pts)):
            if i == 0:
                t = pts[1] - pts[0]
            elif i == len(pts) - 1:
                t = pts[-1] - pts[-2]
            else:
                t = pts[i + 1] - pts[i - 1]
            tangents.append(t.normalized())
        up = Vector(up_hint)
        n = up.cross(tangents[0])
        if n.length < 1e-6:
            n = Vector((1.0, 0.0, 0.0)).cross(tangents[0])
        n.normalize()
        rings = []
        for i, (p, t) in enumerate(zip(pts, tangents)):
            if i > 0:
                q = tangents[i - 1].rotation_difference(t)
                n = (q @ n).normalized()
            b = t.cross(n).normalized()
            s = float(scales[i])
            rings.append([tuple(p + (n * u + b * v) * s) for (u, v) in profile])
        return self.loft(rings, mat=mat, smooth=smooth, closed=True,
                         cap_start=caps, cap_end=caps)

    # -- 扁平/折面叶带（茅草、棕榈叶、布条、鱼鳍） ------------------------
    def ribbon(self, points, widths, mat="CB_ThatchMid", smooth=True, fold=0.0,
               up_hint=(0.0, 0.0, 1.0), scale_width=None):
        """沿路径生成左右两缘的带面；fold>0 时中脊抬起，形成 V 形叶面。"""
        pts = [Vector(p) for p in points]
        if len(pts) < 2:
            return
        if scale_width is not None:
            widths = [w * scale_width for w in widths]
        if len(widths) != len(pts):
            raise ValueError("ribbon: widths 数必须等于点数")
        up = Vector(up_hint).normalized()
        verts = []
        for i, p in enumerate(pts):
            if i == 0:
                t = pts[1] - pts[0]
            elif i == len(pts) - 1:
                t = pts[-1] - pts[-2]
            else:
                t = pts[i + 1] - pts[i - 1]
            t.normalize()
            side = t.cross(up)
            if side.length < 1e-6:
                side = Vector((1.0, 0.0, 0.0))
            side.normalize()
            w = max(1e-4, widths[i]) * 0.5
            if fold > 0.0:
                mid = p + up * (fold * widths[i])
                verts.extend([tuple(p - side * w), tuple(mid), tuple(p + side * w)])
            else:
                verts.extend([tuple(p - side * w), tuple(p + side * w)])
        faces = []
        cols = 3 if fold > 0.0 else 2
        for i in range(len(pts) - 1):
            a = i * cols
            b = (i + 1) * cols
            if cols == 2:
                faces.append((a, a + 1, b + 1, b))
            else:
                faces.append((a, a + 1, b + 1, b))
                faces.append((a + 1, a + 2, b + 2, b + 1))
        return self.add(verts, faces, mat=mat, smooth=smooth)

    # -- 参数曲面网格 -----------------------------------------------------
    def grid_surface(self, fn, nu, nv, mat="Kit_SandMid", smooth=True,
                     close_u=False, close_v=False):
        """fn(u, v) -> (x, y, z)，u/v ∈ [0,1]；close_* 时首尾环焊死。"""
        verts = []
        for j in range(nv + 1):
            v = j / float(nv)
            for i in range(nu + 1):
                u = i / float(nu)
                verts.append(tuple(fn(u, v)))
        stride = nu + 1
        faces = []
        span_u = nu if close_u else nu
        span_v = nv if close_v else nv
        for j in range(span_v):
            for i in range(span_u):
                i2 = (i + 1) % (nu if close_u else nu + 1)
                j2 = (j + 1) % (nv if close_v else nv + 1)
                a = j * stride + i
                b = j * stride + i2
                c = j2 * stride + i2
                d = j2 * stride + i
                faces.append((a, b, c, d))
        return self.add(verts, faces, mat=mat, smooth=smooth)

    # -- 旋转体/圆盘/环 -----------------------------------------------------
    def lathe(self, profile, seg=32, mat="Kit_SandMid", smooth=True,
              at=(0, 0, 0), scale=(1.0, 1.0, 1.0), caps=True):
        """profile = [(r, z), ...]；绕本地 Z 轴旋转（r=0 端点自动成极点）。"""
        rings = []
        for r, z in profile:
            if r <= 1e-6:
                rings.append([(0.0, 0.0, z)] * seg)
            else:
                rings.append([(r * math.cos(TAU * k / seg),
                               r * math.sin(TAU * k / seg), z) for k in range(seg)])
        v, f = [], []
        for ring in rings:
            v.extend(ring)
        for k in range(len(rings) - 1):
            a = k * seg
            b = (k + 1) * seg
            for i in range(seg):
                j = (i + 1) % seg
                f.append((a + i, a + j, b + j, b + i))
        if caps:
            if profile[0][0] > 1e-6:
                f.append(tuple(range(seg - 1, -1, -1)))
            if profile[-1][0] > 1e-6:
                last = (len(rings) - 1) * seg
                f.append(tuple(range(last, last + seg)))
        return self.add(v, f, at=at, mat=mat, smooth=smooth, scale=scale)

    def disc(self, rx, ry, z=0.0, rings=10, seg=48, mat="Kit_SandMid",
             smooth=True, wave=0.0, phase=0.0, at=(0, 0, 0)):
        """椭圆盘（水面/潮池/地台）：中心到边缘的同心环，wave 给边缘起伏。"""
        v = [(0.0, 0.0, z)]
        for k in range(1, rings + 1):
            t = k / float(rings)
            for i in range(seg):
                a = TAU * i / seg
                zz = z + wave * math.sin(a * 3.0 + phase) * t * t
                v.append((rx * t * math.cos(a), ry * t * math.sin(a), zz))
        f = []
        for i in range(seg):
            j = (i + 1) % seg
            f.append((0, 1 + i, 1 + j))
        for k in range(rings - 1):
            a = 1 + k * seg
            b = 1 + (k + 1) * seg
            for i in range(seg):
                j = (i + 1) % seg
                f.append((a + i, b + i, b + j, a + j))
        return self.add(v, f, at=at, mat=mat, smooth=smooth)

    def torus(self, R, r, seg=32, sides=10, mat="Kit_Rope", smooth=True,
              at=(0, 0, 0), axis="Z", squash=1.0):
        def fn(u, v):
            a = TAU * u
            b = TAU * v
            x = (R + r * math.cos(b)) * math.cos(a)
            y = (R + r * math.cos(b)) * math.sin(a)
            z = r * math.sin(b) * squash
            return (x, y, z)
        m0 = Surf()
        m0.grid_surface(fn, seg, sides, mat=mat, smooth=smooth,
                        close_u=True, close_v=True)
        if axis == "Z":
            return self.add(m0.verts, m0.faces, at=at, mat=mat, smooth=smooth)
        if axis == "X":
            return self.add(m0.verts, m0.faces, at=at, ry=math.pi / 2, mat=mat, smooth=smooth)
        return self.add(m0.verts, m0.faces, at=at, rx=math.pi / 2, mat=mat, smooth=smooth)

    # -- 常用构件 -----------------------------------------------------------
    def plank(self, a, b, width, thick=0.06, mat="Kit_WoodMid", camber=0.0):
        """木板：a→b 为板长方向，沿板宽方向做轻微弧拱，边缘收薄。"""
        a, b = Vector(a), Vector(b)
        d = b - a
        L = d.length
        if L < 1e-6:
            return
        t = d.normalized()
        up = Vector((0.0, 0.0, 1.0))
        side = t.cross(up)
        if side.length < 1e-6:
            side = Vector((1.0, 0.0, 0.0))
        side.normalize()
        n = 9
        rings = []
        for i in range(n):
            u = i / float(n - 1)
            p = a + d * u
            w = width * (0.94 + 0.06 * math.sin(math.pi * u))
            zz = camber * math.sin(math.pi * u)
            rings.append([
                tuple(p - side * (w / 2) + Vector((0, 0, -thick / 2 + zz))),
                tuple(p - side * (w * 0.42) + Vector((0, 0, thick / 2 + zz))),
                tuple(p + side * (w * 0.42) + Vector((0, 0, thick / 2 + zz))),
                tuple(p + side * (w / 2) + Vector((0, 0, -thick / 2 + zz))),
            ])
        return self.loft(rings, mat=mat, smooth=True, closed=True,
                         cap_start=True, cap_end=True)

    def rope(self, a, b, sag=0.25, r=0.028, n=14, mat="Kit_Rope", seg=6):
        a, b = Vector(a), Vector(b)
        pts = []
        for i in range(n + 1):
            t = i / float(n)
            p = a.lerp(b, t)
            p.z -= sag * 4.0 * t * (1.0 - t)
            pts.append(p)
        return self.tube(pts, r, seg=seg, mat=mat, smooth=True)


# ---------------------------------------------------------------------------
# 2. 噪声（确定性值噪声，避免依赖 mathutils.noise 的版本差异）
# ---------------------------------------------------------------------------
def _hash3(i, j, k, seed):
    n = (i * 374761393 + j * 668265263 + k * 2147483647 + seed * 144665) & 0xFFFFFFFF
    n = (n ^ (n >> 13)) * 1274126177 & 0xFFFFFFFF
    n = (n ^ (n >> 16)) & 0xFFFFFFFF
    return n / 4294967295.0


def _smooth(t):
    return t * t * (3.0 - 2.0 * t)


def vnoise(p, seed=0):
    x, y, z = p[0], p[1], p[2]
    xi, yi, zi = math.floor(x), math.floor(y), math.floor(z)
    xf, yf, zf = x - xi, y - yi, z - zi
    u, v, w = _smooth(xf), _smooth(yf), _smooth(zf)
    c = {}
    for di in (0, 1):
        for dj in (0, 1):
            for dk in (0, 1):
                c[(di, dj, dk)] = _hash3(int(xi) + di, int(yi) + dj, int(zi) + dk, seed)
    x00 = c[(0, 0, 0)] * (1 - u) + c[(1, 0, 0)] * u
    x10 = c[(0, 1, 0)] * (1 - u) + c[(1, 1, 0)] * u
    x01 = c[(0, 0, 1)] * (1 - u) + c[(1, 0, 1)] * u
    x11 = c[(0, 1, 1)] * (1 - u) + c[(1, 1, 1)] * u
    y0 = x00 * (1 - v) + x10 * v
    y1 = x01 * (1 - v) + x11 * v
    return y0 * (1 - w) + y1 * w


def fbm(p, octaves=3, seed=0, lac=2.0, gain=0.5):
    s, amp, freq = 0.0, 1.0, 1.0
    for o in range(octaves):
        s += amp * vnoise((p[0] * freq, p[1] * freq, p[2] * freq), seed + o * 17)
        amp *= gain
        freq *= lac
    return s


# ---------------------------------------------------------------------------
# 3. 对象收尾：细分/倒角/实体化/置换/平滑
# ---------------------------------------------------------------------------
def _activate(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def finish(obj, subsurf=0, bevel=0.0, bevel_seg=2, solidify=0.0,
           smooth_all=False, weld=False):
    """给网格加修改器并应用（顺序：焊接→实体化→倒角→细分）。"""
    _activate(obj)
    if weld:
        m = obj.modifiers.new("weld", "WELD")
        m.merge_threshold = 1e-4
    if solidify > 0.0:
        m = obj.modifiers.new("solidify", "SOLIDIFY")
        m.thickness = solidify
        m.offset = 0.0
        m.use_even_offset = True
    if bevel > 0.0:
        m = obj.modifiers.new("bevel", "BEVEL")
        m.width = bevel
        m.segments = bevel_seg
        m.limit_method = "ANGLE"
        m.angle_limit = math.radians(35.0)
        m.harden_normals = False
    if subsurf > 0:
        m = obj.modifiers.new("subsurf", "SUBSURF")
        m.levels = subsurf
        m.render_levels = subsurf
    for mod in list(obj.modifiers):
        bpy.ops.object.modifier_apply(modifier=mod.name)
    if smooth_all:
        for poly in obj.data.polygons:
            poly.use_smooth = True
    obj.data.update()
    return obj


def displace(obj, amp=0.2, freq=0.4, seed=1, z_max=None, z_min=None,
             bias=(0.0, 0.0, 0.0)):
    """沿顶点法线做 fbm 置换；z_max/z_min 限定作用高度。"""
    me = obj.data
    for v in me.vertices:
        if z_max is not None and v.co.z > z_max:
            continue
        if z_min is not None and v.co.z < z_min:
            continue
        p = (v.co.x * freq + bias[0], v.co.y * freq + bias[1], v.co.z * freq + bias[2])
        d = fbm(p, octaves=3, seed=seed) - 0.5
        v.co += v.normal * (d * amp)
    me.update()
    return obj


def smooth_obj(obj):
    for poly in obj.data.polygons:
        poly.use_smooth = True
    obj.data.update()
    return obj


def join(objs, name):
    """把多个对象并成一个（材质槽自动合并）。"""
    objs = [o for o in objs if o is not None]
    if not objs:
        return None
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    obj.name = name
    obj.data.name = name + "_mesh"
    return obj


def text_object(body, size=0.6, mat="CB_PaintCream", extrude=0.02, bevel=0.006,
                align="CENTER", location=(0, 0, 0), rotation=(0, 0, 0)):
    """世界内文字（默认内置 Bfont，只保证 ASCII 可复现）；转网格后返回对象。"""
    cu = bpy.data.curves.new("_cb_text_curve", "FONT")
    cu.body = body
    cu.size = size
    cu.extrude = extrude
    cu.bevel_depth = bevel
    cu.align_x = align
    cu.align_y = "CENTER"
    ob = bpy.data.objects.new("_cb_text", cu)
    ob.location = location
    ob.rotation_euler = rotation
    bpy.context.scene.collection.objects.link(ob)
    ob.data.materials.append(_make_material(mat))
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.convert(target="MESH")
    ob = bpy.context.view_layer.objects.active
    for poly in ob.data.polygons:
        poly.use_smooth = True
    return ob


# ---------------------------------------------------------------------------
# 4. 岛体（礁岩基座 + 顶面）与珊瑚
# ---------------------------------------------------------------------------
def rock_island(name, rx, ry, depth=12.0, seed=7, seg=96, levels=18,
                lean=(0.0, 0.0), ledge_rings=None, top_z=0.0,
                mat_base="Kit_RockMid"):
    """浮空礁岛岩基：顶面椭圆收边、向下分层收成尖，带礁脊/岩层台阶。

    返回 (obj, rim_pts, rings)：rim_pts = 顶缘多边形；rings = 全部水平环
    （用于在崖壁上挂珊瑚/礁石）。
    """
    m = Surf()
    ledge_rings = ledge_rings or [0.14, 0.32, 0.52, 0.72]
    rings = []
    rim = []
    for k in range(levels + 1):
        t = k / float(levels)                       # 0 = 顶，1 = 尖端
        z = top_z - depth * (t ** 1.12)
        # 侧廓：肩部略外扩，随后按 (1-t)^0.58 收尖
        if t < 0.12:
            base = 1.0 + 0.05 * math.sin(t / 0.12 * math.pi)
        else:
            base = (1.0 - (t - 0.12) / 0.88) ** 0.58
        if base < 0.02:
            base = 0.02
        ring = []
        for i in range(seg):
            a = TAU * i / seg
            # 平面轮廓：大中小三级礁脊，读得出"岩体不是回转体"
            wob = 1.0 + 0.105 * (fbm((math.cos(a) * 1.3, math.sin(a) * 1.3, z * 0.08), 3, seed) - 0.5)
            wob += 0.085 * math.sin(a * 3.0 + seed * 0.6)
            wob += 0.050 * math.sin(a * 7.0 + seed)
            wob += 0.025 * math.sin(a * 13.0 + seed * 0.7)
            # 岩层台阶：ledge_rings 处鼓出一圈，越靠顶越明显
            step = 0.0
            for lr in ledge_rings:
                step += 0.13 * math.exp(-((t - lr) / 0.022) ** 2) * (1.0 - 0.35 * t)
            r = base * (wob + step)
            off = Vector((lean[0] * t ** 1.5, lean[1] * t ** 1.5, 0.0))
            x = rx * r * math.cos(a) + off.x
            y = ry * r * math.sin(a) + off.y
            zz = z
            if t > 0.10:
                # 垂直向的岩脊/凹陷
                zz += 0.42 * (fbm((math.cos(a) * 2.6, math.sin(a) * 2.6, t * 3.4), 3, seed + 3) - 0.5)
            ring.append((x, y, zz))
            if k == 0:
                rim.append((x, y, zz))
        rings.append(ring)
    # 尖端收成一点
    tip = (lean[0] * 1.35, lean[1] * 1.35, top_z - depth)
    rings.append([tip] * seg)
    m.loft(rings, mat=mat_base, smooth=True, closed=True, cap_start=False, cap_end=False)
    # 顶面封口（顶缘 n-gon，朝上）
    m.add(rim, [tuple(range(seg))], mat="Kit_SandDark", smooth=False)
    obj = m.to_object(name)
    finish(obj, subsurf=1, smooth_all=True)
    print("[coralbay] island %s: %d verts" % (name, len(obj.data.vertices)), flush=True)
    return obj, rim, rings


def band_materials(obj, bands, seed=1, speckle=0.16, speckle_mat="Kit_RockDark"):
    """按高度给岩体分色带（bands = [(z_hi, z_lo, mat), ...] 从高到低），
    再撒少量深色斑点；材质槽按需追加。"""
    mats = [m for (_, _, m) in bands] + [speckle_mat]
    for name in mats:
        if name not in [ms.name for ms in obj.data.materials if ms]:
            obj.data.materials.append(_make_material(name))
    index = {ms.name: i for i, ms in enumerate(obj.data.materials) if ms}
    for poly in obj.data.polygons:
        z = poly.center.z
        slot = None
        for (hi, lo, name) in bands:
            if lo <= z <= hi:
                slot = index[name]
                break
        if slot is None:
            slot = index[bands[-1][2]]
        r = vnoise((poly.center.x * 2.3, poly.center.y * 2.3, poly.center.z * 2.3), seed)
        if r > 1.0 - speckle:
            slot = index[speckle_mat]
        poly.material_index = slot
    obj.data.update()
    return obj


def rim_roll(m, rim, radius=0.40, z=0.02, mat="Kit_RockLight", seed=12):
    """顶缘圆礁唇：沿顶缘放样一圈圆管，消灭薄饼似的硬边。"""
    pts = []
    for i, p in enumerate(rim):
        zz = z - radius * 0.55 + 0.10 * math.sin(i * 0.9 + seed)
        pts.append(Vector((p[0] * 1.0, p[1] * 1.0, zz)))
    pts.append(pts[0])
    m.tube(pts, radius, seg=10, mat=mat, smooth=True, caps=True)
    return m


def island_top(name, rim, mat_sand="Kit_SandMid", mat_grass="Kit_GrassMid",
               inset=1.4, patches=0, seed=11):
    """岛体顶面：沿顶缘向内的沙地薄层（z=0.02，踩面平）；草地靠草簇/植被件铺。"""
    m = Surf()
    n = len(rim)
    cx = sum(p[0] for p in rim) / n
    cy = sum(p[1] for p in rim) / n
    rings = []
    for t in (1.0, 0.86, 0.68, 0.46, 0.22):
        ring = []
        for p in rim:
            x = cx + (p[0] - cx) * t
            y = cy + (p[1] - cy) * t
            ring.append((x, y, 0.02 + (0.035 if t == 1.0 else 0.0)))
        rings.append(ring)
    m.loft(rings, mat=mat_sand, smooth=True, closed=True, cap_start=False, cap_end=False)
    # 中心封口：中心点 + 最内环，扇三角
    inner = rings[-1]
    verts = [(cx, cy, 0.02)] + inner
    faces = [(0, 1 + i, 1 + (i + 1) % n) for i in range(n)]
    m.add(verts, faces, mat=mat_sand, smooth=True)
    obj = m.to_object(name, recalc_normals=False)
    smooth_obj(obj)
    if patches <= 0:
        return obj
    # 草地/苔藓斑块：少量不规则薄片（默认不开，顶面靠草簇件铺）
    rnd = random.Random(seed)
    patches_m = Surf()
    for i in range(patches):
        a = rnd.uniform(0, TAU)
        rr = rnd.uniform(0.35, 0.78)
        px = cx + (rx_of(rim) * rr) * math.cos(a)
        py = cy + (ry_of(rim) * rr) * math.sin(a)
        prx = rnd.uniform(0.7, 1.9)
        pry = rnd.uniform(0.5, 1.5)
        patches_m.disc(prx, pry, z=0.035, rings=4, seg=18, mat=mat_grass, smooth=True,
                       at=(px, py, 0.0))
    patch = patches_m.to_object(name + "_grass", recalc_normals=False)
    finish(patch, solidify=0.03, smooth_all=True)
    return join([obj, patch], name)


def rx_of(rim):
    return max(p[0] for p in rim) - min(p[0] for p in rim)


def ry_of(rim):
    return max(p[1] for p in rim) - min(p[1] for p in rim)


# ---------------------------------------------------------------------------
# 5. 出图（海面 + 暖阳 + 渐变天穹 + 多机位）
# ---------------------------------------------------------------------------
def _enable_gpu(scene):
    try:
        prefs = bpy.context.preferences.addons["cycles"].preferences
        for ctype in ("OPTIX", "CUDA"):
            try:
                prefs.compute_device_type = ctype
                prefs.get_devices()
                if any(d.type != "CPU" for d in prefs.devices):
                    for d in prefs.devices:
                        d.use = d.type != "CPU"
                    scene.cycles.device = "GPU"
                    return ctype
            except Exception:
                continue
    except Exception:
        pass
    scene.cycles.device = "CPU"
    return "CPU"


def setup_render(res=(1440, 900), samples=48, quality=90):
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    dev = _enable_gpu(scene)
    scene.cycles.samples = samples
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = res
    scene.render.resolution_percentage = 100
    scene.render.use_file_extension = False
    scene.render.image_settings.file_format = "JPEG"
    scene.render.image_settings.quality = quality
    scene.render.image_settings.color_mode = "RGB"
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = -0.25
    return dev


def _lin(hex_str):
    """sRGB hex → 线性 RGB（灯光/世界色要线性值，直接喂 sRGB 会发白发灰）。"""
    c = ST.hex_to_rgb(hex_str)
    return tuple(v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4 for v in c)


def setup_sky(top_hex="#3E7E9E", horizon_hex="#CFE8E4", strength=0.9):
    scene = bpy.context.scene
    world = scene.world or bpy.data.worlds.new("coralbay_world")
    scene.world = world
    world.use_nodes = True
    nt = world.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputWorld")
    bg = nt.nodes.new("ShaderNodeBackground")
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    coord = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(coord.outputs["Generated"], sep.inputs["Vector"])
    nt.links.new(sep.outputs["Z"], ramp.inputs["Fac"])
    e0 = ramp.color_ramp.elements[0]
    e0.position = 0.35
    e0.color = (*_lin(horizon_hex), 1.0)
    e1 = ramp.color_ramp.elements[1]
    e1.position = 0.75
    e1.color = (*_lin(top_hex), 1.0)
    nt.links.new(ramp.outputs["Color"], bg.inputs["Color"])
    bg.inputs["Strength"].default_value = strength
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])
    return world


def add_sun(energy=3.4, rot_deg=(46.0, 0.0, 34.0), color=(1.0, 0.93, 0.80)):
    d = bpy.data.lights.new("_cb_sun", "SUN")
    d.energy = energy
    d.angle = math.radians(2.6)
    d.color = color
    o = bpy.data.objects.new("_cb_sun", d)
    o.rotation_euler = tuple(math.radians(a) for a in rot_deg)
    bpy.context.scene.collection.objects.link(o)
    return o


def add_area(name, color, energy, size, location, target=(0, 0, 0)):
    d = bpy.data.lights.new(name, "AREA")
    d.color = color
    d.energy = energy
    d.size = size
    o = bpy.data.objects.new(name, d)
    o.location = location
    o.rotation_euler = (Vector(target) - Vector(location)).to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.collection.objects.link(o)
    return o


def make_camera(loc, target, lens=50):
    cam_data = bpy.data.cameras.new("_cb_cam")
    cam_data.lens = lens
    cam_data.clip_end = 1500
    cam = bpy.data.objects.new("_cb_cam", cam_data)
    bpy.context.scene.collection.objects.link(cam)
    cam.location = Vector(loc)
    cam.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam
    return cam


def preview(objects, out_path, cam=(34, -40, 22), target=(0, 0, 2), res=(900, 600),
            samples=32, lens=55, floor=True, sun=True, bg_top="#3E7E9E",
            bg_horizon="#CFE8E4"):
    scene = bpy.context.scene
    setup_render(res=res, samples=samples)
    setup_sky(bg_top, bg_horizon)
    tmp = []
    if floor:
        m = Surf()
        m.disc(120, 120, z=-12.0, rings=8, seg=64, mat="CB_Sea", smooth=True)
        tmp.append(m.to_object("_cb_sea_preview"))
    if sun:
        tmp.append(add_sun())
    cam_obj = make_camera(cam, target, lens)
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    scene.render.filepath = os.path.abspath(out_path)
    bpy.ops.render.render(write_still=True)
    for o in tmp + [cam_obj]:
        bpy.data.objects.remove(o, do_unlink=True)
    print("[coralbay] preview -> %s" % out_path, flush=True)
    return out_path


def stats(objects, label):
    return ST.print_stats(label, objects)


def thick_surface(m, fn, nu, nv, thickness=0.05, mat="CB_ShellPink", smooth=True,
                  close_u=False):
    """有厚度的参数曲面（贝壳/叶片/薄板）：上下两层 + 周圈侧壁，闭合可重算法线。"""
    base = [[Vector(fn(i / float(nu), j / float(nv))) for j in range(nv + 1)]
            for i in range(nu + 1)]
    # 有限差分法线
    normal = []
    for i in range(nu + 1):
        row = []
        for j in range(nv + 1):
            du = base[min(i + 1, nu)][j] - base[max(i - 1, 0)][j]
            dv = base[i][min(j + 1, nv)] - base[i][max(j - 1, 0)]
            n = du.cross(dv)
            if n.length < 1e-8:
                n = Vector((0, 0, 1))
            row.append(n.normalized())
        normal.append(row)
    h = thickness * 0.5
    verts = []
    for side in (1, -1):
        for i in range(nu + 1):
            for j in range(nv + 1):
                verts.append(tuple(base[i][j] + normal[i][j] * (h * side)))
    stride = (nv + 1)
    layer = (nu + 1) * stride
    faces = []
    span_u = nu if close_u else nu
    for i in range(span_u):
        i2 = (i + 1) % (nu if close_u else nu + 1)
        for j in range(nv):
            a = i * stride + j
            b = i2 * stride + j
            c = i2 * stride + j + 1
            d = i * stride + j + 1
            faces.append((a, b, c, d))                       # 上面
            faces.append((layer + d, layer + c, layer + b, layer + a))  # 下面
    # 四周边墙（不封 u 方向接缝，close_u 时由首尾环连续覆盖）
    for i in range(span_u):
        i2 = (i + 1) % (nu if close_u else nu + 1)
        a0, a1 = i * stride, i2 * stride
        b0, b1 = layer + i * stride, layer + i2 * stride
        faces.append((a0, layer + a0, layer + a1, a1))                    # v=0 边
        faces.append((a1 + nv, layer + a1 + nv, layer + a0 + nv, a0 + nv))  # v=1 边
    if not close_u:
        for j in range(nv):
            faces.append((j, j + 1, layer + j + 1, layer + j))
            a = nu * stride
            faces.append((a + j + 1, a + j, layer + a + j, layer + a + j + 1))
    return m.add(verts, faces, mat=mat, smooth=smooth)


def append_mesh(dst, src, matrix=None):
    """把一个 Surf 的几何按可选变换并入另一个 Surf（保留逐面材质/平滑）。"""
    base = len(dst.verts)
    for v in src.verts:
        dst.verts.append(tuple(matrix @ Vector(v)) if matrix is not None else tuple(v))
    for f, mat, sm in zip(src.faces, src.face_mat, src.face_smooth):
        dst.faces.append(tuple(base + i for i in f))
        dst.face_mat.append(mat)
        dst.face_smooth.append(sm)
        dst._slot(mat)
    return dst
