"""水墨山骨。曲线按画面连续采样，顶面和碰撞取同一轮廓；肩线、纵皴与墨色互相独立。"""

from math import sin, cos, hypot, tau, copysign, sqrt
import bpy
import build_ink as ink

ink.INK_SLOTS["Ink_Scarp"] = ("#52686C", 0.86)
ink.INK_SLOTS["Ink_Ridge"] = ("#485F63", 0.86)


def shelf(bank):
    """岩唇下的凿痕随下切变深，约束在岸线内。纵向 UV 记录距台顶的绝对下切深度。"""
    x, y = bank.step
    h = bank.height
    ring = bank.ring
    verts = []
    faces = []
    uv = []
    n = len(ring)
    depth = [0, 0.037, 0.087, 0.158, 0.25, 0.36, 0.52, 0.73, 0.95]
    depth += [0.95 + (h + 1.8 - 0.95) * (k / 18) for k in range(1, 19)]
    for j, d in enumerate(depth):
        for i, (u, v) in enumerate(ring):
            dx, dy = u - x, v - y
            r = max(0.45, hypot(dx, dy))
            s = 0.052 * sin(1.9 * u + 2.3 * v) + 0.039 * sin(3.1 * u - 2 * v) + 0.031 * sin(1.5 * d)
            # 指向相邻断层的长沟是尖底的，缓坡和肩台则保持连贯法线。
            ridge = cos(1.09 * u - 0.73 * v + 0.15 * d + 0.22 * sin(v * 0.92 + d * 0.5))
            slot = abs(sin(u * 1.92 + v * 1.39 + 0.32 * ridge + 0.13 * d + s))
            cut = max(0, 1 - slot * 3.8) ** 1.6
            chip = 0.5 + 0.5 * sin(0.92 * u + 0.63 * v + 0.4 * d)
            roll = min(d / 0.24, 1)
            base = 0.11 * sqrt(roll) - 0.03 * roll
            shearing = min(1, d / 1.38) ** 0.79
            retreat = d / (h + 2) * (0.28 + 0.38 * chip)
            strata = 0.14 * sin(2.4 * u - 1.36 * v + 0.46 * d) + 0.079 * cos(4.32 * v + 2 * u - 0.12 * d)
            delta = (base + shearing * (0.2 * ridge + strata - 0.45 * cut) - retreat) * min(1, r * 0.26)
            down = d * (1 + 0.12 * sin(u + 1.92 * v) + 0.06 * sin(3.8 * u - v)) * max(1, 0.93 + d * 0.023)
            verts.append((u + dx / r * delta, v + dy / r * delta, h - down))
            uv.append((d, 0.58 * ridge - 0.65 * cut + 0.26 * strata))
            if j:
                p = (j - 1) * n + i
                q = (j - 1) * n + (i + 1) % n
                faces.append((p + n, q + n, q, p))
    wall_end = len(faces)
    faces.append(tuple(range(n)))
    faces.append(tuple(range(len(verts) - 1, len(verts) - n - 1, -1)))
    key = "Bank_" + bank.name
    data = bpy.data.meshes.new(key + "_Mesh")
    data.from_pydata(verts, [], faces)
    data.materials.append(ink.get_mat("Ink_Scarp"))
    data.materials.append(ink.get_mat("Ink_PaperTop"))
    tex = data.uv_layers.new(name="Cunfa")
    data.polygons.foreach_set("use_smooth", [True] * wall_end + [False, False])
    data.polygons[wall_end].material_index = 1
    tex.data.foreach_set("uv", [component for face in faces for index in face for component in uv[index]])
    data.update()
    obj = bpy.data.objects.new(key, data)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def spine(bm, u, v, base, height, rx, rz, lean, yaw, seed, remote=False):
    """整座山体保留长削面，以不同位置的偏峰、内折窄缝、局部崩口破除棱柱轮廓。"""
    n = 40 if remote else 76 if height >= 6 else 52
    m = 11 if remote else 24 if height >= 6 else 15
    c, s = cos(yaw), sin(yaw)
    phase = seed * 1.039
    pre = None
    for j in range(m + 1):
        t = j / m
        row = []
        for i in range(n):
            a = tau * i / n
            q = a + 0.08 * sin(phase + t * 2.9 + a * 3)
            # 端部偏向迎风的一侧，上段斜切而非等角锥顶。
            ridge = sin(3 * q + phase + 0.34 * t)
            notch = max(0, 1 - 4.1 * abs(sin(3.27 * sin(q + phase) + 1.27 * cos(q) + 0.34 * t))) ** 1.4
            fracture = (
                0.12 * ridge
                + 0.056 * cos(6 * q + phase - t * 0.63)
                - 0.105 * notch
                + 0.028 * sin(15 * q + phase + t * 0.7)
            )
            shoulder = 0.89 + 0.052 * sin(phase + q * 2.0) + 0.025 * ridge
            taper = max(0, (t - shoulder) / (1 - shoulder))
            r = (1.06 - 0.23 * t - 0.31 * t**3 - 0.456 * taper**0.7) * (1 + fracture)
            x = copysign(abs(cos(a)) ** 0.7, cos(a)) * rx * r
            y = copysign(abs(sin(a)) ** 0.76, sin(a)) * rz * r
            cap = 0.135 * (x / rx) * r + 0.05 * sin(phase + a * 2) * min(t, 1 - t)
            h = base + height * (t + (cap - 0.058 * notch * (1 - t)) * t - 0.08 * (1 - t) ** 2)
            mid = (u + lean * t + 0.075 * rx * sin(t * 2.3 + phase), v + 0.24 * lean * t)
            row.append(bm.verts.new((mid[0] + x * c - y * s, mid[1] + x * s + y * c, h)))
        if pre is None:
            bm.faces.new(row[::-1])
        else:
            for i in range(n):
                f = bm.faces.new((pre[i - 1], pre[i], row[i], row[i - 1]))
                f.material_index = 0 if remote else 5
        pre = row
    bm.faces.new(row).material_index = 0 if remote else 5
