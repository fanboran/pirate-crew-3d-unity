# 伤害数字预览：读 frames.json（真实规则/字形采样），按游戏内同一口径渲染逐帧。
# 画布 = 艺术画布（1080p·2× 档的 960×540）；数字纹理 1 纹理像素 = 1 画布艺术像素；
# 运动位移（艺术像素）直接落画布；只有"世界米"入口（出字高度）用艺术像素密度换算。
import base64, io, json, math, os
from PIL import Image, ImageDraw

ROOT = os.path.dirname(os.path.abspath(__file__))
W, H = 960, 540
PX_PER_METER = 36.0  # Battle 默认取景的艺术像素密度（1080p·2× 档，1/0.027778）
GROUND = 120.0
CENTER_X = 480.0
SPAWN_HEIGHT = 1.5  # 出字点 = 角色原点 + 1.5 世界单位（米）


def Y(y_up):
    return H - y_up


def make_background():
    img = Image.new("RGB", (W, H))
    d = ImageDraw.Draw(img)
    top, bottom = (27, 31, 44), (12, 14, 20)
    for y in range(H):
        t = y / (H - 1)
        d.line([(0, y), (W, y)], fill=tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3)))
    d.rectangle([0, Y(GROUND), W, Y(0)], fill=(34, 38, 48))
    d.line([(0, Y(GROUND)), (W, Y(GROUND))], fill=(58, 64, 78))
    seed = 777
    for _ in range(260):
        seed = (seed * 1103515245 + 12345) & 0x7FFFFFFF
        x = seed % W
        seed = (seed * 1103515245 + 12345) & 0x7FFFFFFF
        y_up = 2 + (seed % (int(GROUND) - 3))
        c = 40 + (seed % 12)
        d.point((x, Y(y_up)), fill=(c, c + 3, c + 8))
    d.ellipse([CENTER_X - 66, Y(GROUND + 8), CENTER_X + 66, Y(GROUND - 11)], fill=(24, 27, 35))
    return img, d


def make_dummy(d):
    straw, dark, rope, wood = (201, 162, 94), (122, 90, 46), (138, 106, 53), (107, 74, 47)
    # 木柱 / 身体 / 手臂 / 头（≈1.45 世界单位高）
    d.rectangle([468, Y(150), 489, Y(GROUND)], fill=wood)
    d.rectangle([468, Y(150), 474, Y(GROUND)], fill=(128, 90, 57))
    d.rounded_rectangle([438, Y(214), 519, Y(150)], radius=16, fill=straw, outline=dark, width=3)
    for y in (164, 182, 200):
        d.line([(441, Y(y)), (516, Y(y))], fill=rope, width=3)
    d.rectangle([402, Y(192), 555, Y(178)], fill=straw, outline=dark, width=3)
    for x in (429, 456, 504, 531):
        d.line([(x, Y(181)), (x, Y(189))], fill=rope, width=3)
    d.ellipse([450, Y(258), 510, Y(214)], fill=(216, 180, 110), outline=dark, width=3)
    for cx in (468, 492):
        d.line([(cx - 6, Y(243)), (cx + 6, Y(231))], fill=(52, 40, 26), width=3)
        d.line([(cx - 6, Y(231)), (cx + 6, Y(243))], fill=(52, 40, 26), width=3)
    for x, y in [(453, 261), (465, 264), (477, 267), (489, 264), (501, 261)]:
        d.line([(x, Y(y)), (x, Y(y + 9))], fill=(226, 196, 130), width=3)


def decode_texture(entry):
    """base64 RGBA（SetPixels32：首行 = 底部）→ PIL 图像（首行 = 顶部）。"""
    raw = base64.b64decode(entry["pixels"])
    im = Image.frombytes("RGBA", (entry["w"], entry["h"]), raw)
    return im.transpose(Image.FLIP_TOP_BOTTOM)


def main():
    data = json.load(open(os.path.join(ROOT, "frames.json"), encoding="utf-8"))
    textures = {k: decode_texture(v) for k, v in data["textures"].items()}
    out = os.path.join(ROOT, "frames")
    os.makedirs(out, exist_ok=True)

    for i, frame in enumerate(data["frames"]):
        img, d = make_background()
        make_dummy(d)
        rgba = img.convert("RGBA")

        for n in frame["numbers"]:
            tex = textures[n["key"]]
            # 命中火花/冲击环（pixelfx damage-number 同款装饰）。
            if n["age"] < 0.24:
                hx = CENTER_X + n["hitX"] * PX_PER_METER
                hy = Y(GROUND + SPAWN_HEIGHT * PX_PER_METER)
                if n["age"] < 0.07:
                    for k in range(9):
                        ang = -math.pi * 0.95 + k / 9 * math.pi * 0.9
                        ln = 8 + (k % 3) * 3
                        col = (255, 255, 255) if n["age"] < 0.035 else (255, 154, 134)
                        d.line([(hx, hy), (hx + math.cos(ang) * ln, hy + math.sin(ang) * ln)], fill=col, width=2)
                rk = min(1.0, n["age"] / 0.22)
                if rk < 1:
                    r = 3 + 10 * (1 - (1 - rk) ** 3)
                    d.ellipse([hx - r, hy - r, hx + r, hy + r], outline=(255, 215, 200), width=2)

            # pixelfx 质感：1 纹理像素 = 1 画布艺术像素；非等比缩放（末端压扁/下落拉伸，瞬态），
            # 底边贴在轨迹点上。
            px_w = max(1, round(tex.width * n["sx"]))
            px_h = max(1, round(tex.height * n["sy"]))
            sprite = tex.resize((px_w, px_h), Image.NEAREST)
            if n["alpha"] < 0.999:
                sprite.putalpha(sprite.getchannel("A").point(lambda v: int(v * n["alpha"])))
            px = CENTER_X + n["x"]
            py = Y(GROUND + SPAWN_HEIGHT * PX_PER_METER + n["y"])
            rgba.alpha_composite(sprite, (round(px - sprite.width / 2), round(py - sprite.height)))
        rgba.convert("RGB").save(os.path.join(out, f"f_{i:03d}.png"))
    print("rendered", len(data["frames"]), "frames ->", out)


if __name__ == "__main__":
    main()
