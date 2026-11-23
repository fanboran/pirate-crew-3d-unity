# 伤害跳字预览：读 frames.json（由真实 DamageNumberRules 采样），用像素字体渲染逐帧。
import json, os, math
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.abspath(__file__))
W, H = 320, 180
PPU = 40.0
FEET_Y = 46.0
ORIGIN_Y = FEET_Y + 1.35 * PPU      # 游戏内出字点 = 角色原点 + 1.35 世界单位
CENTER_X = 160.0

REPO = os.path.abspath(os.path.join(ROOT, "..", "..", ".."))
FONT_NORMAL = os.path.join(REPO, "pirate-crew", "Assets", "Art", "Fonts", "FusionPixel12-zh_hans.ttf")
FONT_CRIT = os.path.join(REPO, "pirate-crew", "Assets", "Art", "Fonts", "ZhengGeDianHei16.ttf")

def Y(y_up):
    """屏幕 y（自底向上）→ PIL 坐标（自顶向下）。"""
    return H - y_up

def make_background():
    img = Image.new("RGB", (W, H))
    d = ImageDraw.Draw(img)
    top = (27, 31, 44); bottom = (12, 14, 20)
    for y in range(H):
        t = y / (H - 1)
        d.line([(0, y), (W, y)], fill=tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3)))
    # 地面（自底 46px 起向下全是地面）
    ground = 46
    d.rectangle([0, Y(ground), W, Y(0)], fill=(34, 38, 48))
    d.line([(0, Y(ground)), (W, Y(ground))], fill=(58, 64, 78))
    seed = 12345
    for _ in range(90):
        seed = (seed * 1103515245 + 12345) & 0x7FFFFFFF
        x = seed % W
        seed = (seed * 1103515245 + 12345) & 0x7FFFFFFF
        y_up = 2 + (seed % (ground - 3))
        c = 40 + (seed % 12)
        d.point((x, Y(y_up)), fill=(c, c + 3, c + 8))
    # 木桩阴影
    d.ellipse([CENTER_X - 24, Y(ground + 3), CENTER_X + 24, Y(ground - 4)], fill=(24, 27, 35))
    return img, d

def make_dummy(d):
    straw = (201, 162, 94); straw_dark = (122, 90, 46); rope = (138, 106, 53); wood = (107, 74, 47)
    # 木柱（地面以上）
    d.rectangle([156, Y(62), 163, Y(46)], fill=wood)
    d.rectangle([156, Y(62), 158, Y(46)], fill=(128, 90, 57))
    # 身体 58..82
    d.rounded_rectangle([146, Y(82), 173, Y(58)], radius=6, fill=straw, outline=straw_dark)
    for y in (64, 70, 76):
        d.line([(147, Y(y)), (172, Y(y))], fill=rope)
    # 手臂 68..73
    d.rectangle([134, Y(73), 185, Y(68)], fill=straw, outline=straw_dark)
    for x in (143, 152, 168, 177):
        d.line([(x, Y(69)), (x, Y(72))], fill=rope)
    # 头 82..96
    d.ellipse([150, Y(96), 170, Y(82)], fill=(216, 180, 110), outline=straw_dark)
    for cx in (156, 164):
        d.line([(cx - 2, Y(91)), (cx + 2, Y(87))], fill=(52, 40, 26))
        d.line([(cx - 2, Y(87)), (cx + 2, Y(91))], fill=(52, 40, 26))
    # 稻草毛边（头顶）
    for x, y in [(151, 97), (155, 98), (159, 99), (163, 98), (167, 97)]:
        d.line([(x, Y(y)), (x, Y(y + 3))], fill=(226, 196, 130))

def text_layer(text, crit, scale, alpha):
    font_path = FONT_CRIT if crit else FONT_NORMAL
    size = 16 if crit else 12
    font = ImageFont.truetype(font_path, size)
    bbox = font.getbbox(text)
    tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
    pad = 4
    layer = Image.new("RGBA", (tw + pad * 2, th + pad * 2), (0, 0, 0, 0))
    ld = ImageDraw.Draw(layer)
    color = (225, 184, 95, 255) if crit else (255, 255, 255, 255)
    ld.text((pad - bbox[0], pad - bbox[1]), text, font=font, fill=color)
    # 阈值化：去掉 TTF 抗锯齿灰边，保住像素字硬边。
    layer.putalpha(layer.getchannel("A").point(lambda v: 255 if v >= 128 else 0))
    sw, sh = max(1, round(layer.width * scale)), max(1, round(layer.height * scale))
    layer = layer.resize((sw, sh), Image.NEAREST)
    if alpha < 0.999:
        a = layer.getchannel("A").point(lambda v: int(v * alpha))
        layer.putalpha(a)
    return layer

def main():
    data = json.load(open(os.path.join(ROOT, "frames.json"), encoding="utf-8"))
    out = os.path.join(ROOT, "frames")
    os.makedirs(out, exist_ok=True)
    for i, frame in enumerate(data["frames"]):
        img, d = make_background()
        make_dummy(d)
        rgba = img.convert("RGBA")
        # 后画的（新的）在上：按出现顺序叠加即可
        for n in frame["numbers"]:
            layer = text_layer(n["text"], n["crit"], n["scale"], n["alpha"])
            px = CENTER_X + n["x"] * PPU
            py = H - (ORIGIN_Y + n["y"] * PPU)
            rgba.alpha_composite(layer, (round(px - layer.width / 2), round(py - layer.height / 2)))
        rgba.convert("RGB").save(os.path.join(out, f"f_{i:03d}.png"))
    print("rendered", len(data["frames"]), "frames ->", out)

if __name__ == "__main__":
    main()
