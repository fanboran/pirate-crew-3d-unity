#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
生成战斗 HUD 所需 2D 像素精灵资产（Wave 0）：
  - ChessAvatar/  32x32 红蓝两队各 9 帧棋子头像动画（锚定 3D 球头圆台轮廓）
  - WeaponIcons/  24x24 武器与操作像素图标
  - HudBars/      9-slice 斜角像素血条、微型棋子 pip 与回合徽章
并同步产出符合 Unity TextureImporter 规范（Point 过滤、无压缩、精确 spriteBorder）的 .meta。
"""

import hashlib
import math
import os
from PIL import Image, ImageDraw

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
UI_DIR = os.path.join(ROOT, "checkers-brawl", "Assets", "Art", "Sprites", "UI")


def deterministic_guid(salt: str) -> str:
    return hashlib.md5(("checkersbrawl-ui-" + salt).encode("utf-8")).hexdigest()


def hex_rgba(s: str, a: int = 255):
    s = s.lstrip("#")
    return (int(s[0:2], 16), int(s[2:4], 16), int(s[4:6], 16), a)


def write_folder_meta(folder_path: str, rel_key: str):
    meta_path = folder_path + ".meta"
    guid = deterministic_guid("folder:" + rel_key)
    content = (
        "fileFormatVersion: 2\n"
        f"guid: {guid}\n"
        "folderAsset: yes\n"
        "DefaultImporter:\n"
        "  externalObjects: {}\n"
        "  userData: \n"
        "  assetBundleName: \n"
        "  assetBundleVariant: \n"
    )
    with open(meta_path, "w", encoding="utf-8", newline="\n") as f:
        f.write(content)


def write_sprite_meta(png_path: str, rel_key: str, border=(0, 0, 0, 0)):
    meta_path = png_path + ".meta"
    guid = deterministic_guid("sprite:" + rel_key)
    sprite_id = deterministic_guid("spriteid:" + rel_key)
    bx, by, bz, bw = border
    content = f"""fileFormatVersion: 2
guid: {guid}
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: 0
    sRGBTexture: 1
    linearTexture: 0
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
    flipGreenChannel: 0
  isReadable: 0
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMipmapLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: 2048
  textureSettings:
    serializedVersion: 2
    filterMode: 0
    aniso: 1
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  lightmap: 0
  compressionQuality: 50
  spriteMode: 1
  spriteExtrude: 1
  spriteMeshType: 1
  alignment: 0
  spritePivot: {{x: 0.5, y: 0.5}}
  spritePixelsToUnits: 100
  spriteBorder: {{x: {bx}, y: {by}, z: {bz}, w: {bw}}}
  spriteGenerateFallbackPhysicsShape: 1
  alphaUsage: 1
  alphaIsTransparency: 1
  spriteTessellationDetail: -1
  textureType: 8
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 0
  applyGammaDecoding: 0
  swizzle: 50462976
  cookieLightType: 0
  platformSettings:
  - serializedVersion: 3
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 2048
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 0
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  - serializedVersion: 3
    buildTarget: Standalone
    maxTextureSize: 2048
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 0
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  - serializedVersion: 3
    buildTarget: WebGL
    maxTextureSize: 2048
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 0
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  - serializedVersion: 3
    buildTarget: Android
    maxTextureSize: 2048
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 0
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    physicsShape: []
    bones: []
    spriteID: {sprite_id}
    internalID: 0
    vertices: []
    indices: 
    edges: []
    weights: []
    secondaryTextures: []
    nameFileIdTable: {{}}
  mipmapLimitGroupName: 
  pSDRemoveMatte: 0
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""
    with open(meta_path, "w", encoding="utf-8", newline="\n") as f:
        f.write(content)


class Canvas:
    def __init__(self, w: int, h: int):
        self.w = w
        self.h = h
        self.img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        self.px = self.img.load()

    def dot(self, x: int, y: int, rgba):
        if 0 <= x < self.w and 0 <= y < self.h:
            self.px[x, y] = rgba

    def rect(self, x: int, y: int, w: int, h: int, rgba):
        for yy in range(y, y + h):
            for xx in range(x, x + w):
                self.dot(xx, yy, rgba)

    def circle(self, cx: int, cy: int, r: float, fill_fn):
        ir = int(math.ceil(r)) + 1
        for yy in range(cy - ir, cy + ir + 1):
            for xx in range(cx - ir, cx + ir + 1):
                d = math.hypot(xx - cx, yy - cy)
                if d <= r:
                    c = fill_fn(xx, yy, d)
                    if c is not None:
                        self.dot(xx, yy, c)

    def save(self, path: str, rel_key: str, border=(0, 0, 0, 0)):
        os.makedirs(os.path.dirname(path), exist_ok=True)
        self.img.save(path, "PNG")
        write_sprite_meta(path, rel_key, border)


def build_chess_avatars():
    folder = os.path.join(UI_DIR, "ChessAvatar")
    os.makedirs(folder, exist_ok=True)
    write_folder_meta(folder, "ChessAvatar")

    palettes = {
        "red": {
            "ink": hex_rgba("#1f1018"),
            "b_dark": hex_rgba("#8b1f2b"),
            "b_mid": hex_rgba("#cf3442"),
            "b_hi": hex_rgba("#f46b6b"),
            "b_rim": hex_rgba("#ffa89e"),
            "h_dark": hex_rgba("#a32836"),
            "h_mid": hex_rgba("#e1424e"),
            "h_hi": hex_rgba("#ff827a"),
            "eye": hex_rgba("#fff9e6"),
            "pupil": hex_rgba("#21131b"),
            "badge": hex_rgba("#ffd452"),
            "aura": hex_rgba("#ffe169"),
        },
        "blue": {
            "ink": hex_rgba("#0d192b"),
            "b_dark": hex_rgba("#1b4a8c"),
            "b_mid": hex_rgba("#2e79cc"),
            "b_hi": hex_rgba("#5cb3f5"),
            "b_rim": hex_rgba("#a8e1ff"),
            "h_dark": hex_rgba("#2359a3"),
            "h_mid": hex_rgba("#3a8ce0"),
            "h_hi": hex_rgba("#7cc7ff"),
            "eye": hex_rgba("#fff9e6"),
            "pupil": hex_rgba("#0f1c2e"),
            "badge": hex_rgba("#ffd452"),
            "aura": hex_rgba("#7ee8ff"),
        },
    }

    frames = [
        ("idle_0", 0, 0, 0, False, False, False, False, False, False),
        ("idle_1", 0, 1, 0, False, True, False, False, False, False),
        ("select", 0, -2, 0, False, False, True, False, True, False),
        ("aim_0", 2, 1, 1, False, False, False, True, False, False),
        ("aim_1", 2, 0, 1, False, False, False, True, False, False),
        ("throw", -1, -1, 0, False, False, True, True, False, False),
        ("hurt", -2, -1, 0, True, False, False, False, False, False),
        ("lowhp", 0, 1, 0, False, False, False, False, False, True),
        ("win", 0, -3, 0, False, False, True, True, True, False),
    ]

    white = hex_rgba("#ffffff")
    shadow = (12, 15, 24, 115)
    sweat_ink = hex_rgba("#10243d")
    sweat_hi = hex_rgba("#7ce8ff")

    for team, pal in palettes.items():
        for name, dx, dy, squash, flash, blink, arms_up, aura, sparkle, sweat in frames:
            c = Canvas(32, 32)
            col = lambda k: white if (flash and k != "ink") else pal[k]

            if aura:
                for ax, ay in ((4, 7), (26, 9), (5, 22), (25, 21)):
                    c.dot(ax, ay, pal["aura"])
                    c.dot(ax + 1, ay, white)
            if sparkle:
                for sx, sy in ((6, 4), (25, 5)):
                    c.dot(sx, sy, white)
                    c.dot(sx - 1, sy, pal["badge"])
                    c.dot(sx + 1, sy, pal["badge"])
                    c.dot(sx, sy - 1, pal["badge"])
                    c.dot(sx, sy + 1, pal["badge"])

            # 地面投影
            c.rect(8, 28, 16, 2, shadow)

            # 圆台躯干（上窄下宽严格梯形）
            t_top = 15 + dy + squash
            t_bot = 27 + (dy if name == "win" else 0)
            cx_t = 15 + round(dx * 0.5)
            for y in range(t_top, t_bot + 1):
                t = (y - t_top) / max(1, t_bot - t_top)
                hw = round(4.2 + (8.2 - 4.2) * t)
                for x in range(cx_t - hw - 1, cx_t + hw + 2):
                    if x == cx_t - hw - 1 or x == cx_t + hw + 1 or y == t_bot:
                        c.dot(x, y, pal["ink"])
                    elif x <= cx_t - hw + 1:
                        c.dot(x, y, col("b_hi"))
                    elif x == cx_t - hw + 2:
                        c.dot(x, y, col("b_rim"))
                    elif x >= cx_t + hw - 1:
                        c.dot(x, y, col("b_dark"))
                    else:
                        c.dot(x, y, col("b_mid"))

            c.rect(cx_t - 5, t_bot - 2, 10, 1, col("b_dark"))
            c.rect(cx_t - 3, t_top + 3, 5, 2, col("badge"))

            # 细颈衔接
            nx = 13 + round(dx * 0.6)
            c.rect(nx, t_top - 1, 5, 2, pal["ink"])
            c.rect(nx + 1, t_top - 1, 3, 1, col("b_dark"))

            # 球头
            hcx, hcy, r = 15 + dx, 9 + dy, 6.9

            def head_fill(xx, yy, d):
                if d > r - 1.1:
                    return pal["ink"]
                diag = (xx - hcx) + (yy - hcy)
                if diag < -3.2:
                    return col("h_hi")
                if diag > 3.5:
                    return col("h_dark")
                return col("h_mid")

            c.circle(hcx, hcy, r, head_fill)
            c.rect(hcx - 3, hcy - 4, 2, 1, white)
            c.dot(hcx - 4, hcy - 3, white)

            look = 1 if name.startswith("aim") else 0
            if blink:
                c.rect(hcx - 2, hcy + 1, 2, 1, pal["ink"])
                c.rect(hcx + 2, hcy + 1, 2, 1, pal["ink"])
            elif name == "hurt":
                c.dot(hcx - 3, hcy, pal["eye"]); c.dot(hcx - 1, hcy, pal["eye"]); c.dot(hcx - 2, hcy + 1, pal["eye"])
                c.dot(hcx + 1, hcy, pal["eye"]); c.dot(hcx + 3, hcy, pal["eye"]); c.dot(hcx + 2, hcy + 1, pal["eye"])
            else:
                ey_h = 1 if name.startswith("aim") else 2
                c.rect(hcx - 2 + look, hcy, 2, ey_h, pal["eye"])
                c.rect(hcx + 2 + look, hcy, 2, ey_h, pal["eye"])
                c.dot(hcx - 1 + look, hcy + (1 if ey_h > 1 else 0), pal["pupil"])
                c.dot(hcx + 3 + look, hcy + (1 if ey_h > 1 else 0), pal["pupil"])

            if arms_up:
                c.rect(7, 13 + dy, 3, 3, pal["ink"]); c.dot(8, 14 + dy, col("h_hi"))
                c.rect(21, 13 + dy, 3, 3, pal["ink"]); c.dot(22, 14 + dy, col("h_hi"))
            elif name.startswith("aim"):
                c.rect(23, 18, 3, 3, pal["ink"]); c.dot(24, 19, col("badge"))

            if sweat:
                c.rect(hcx + 5, 5, 2, 3, sweat_ink)
                c.dot(hcx + 5, 6, sweat_hi)

            fname = f"chess_{team}_{name}.png"
            c.save(os.path.join(folder, fname), f"ChessAvatar/{fname}")


def build_weapon_icons():
    folder = os.path.join(UI_DIR, "WeaponIcons")
    os.makedirs(folder, exist_ok=True)
    write_folder_meta(folder, "WeaponIcons")

    ink = hex_rgba("#14151c")
    white = hex_rgba("#fffdf0")

    def icon_bomb():
        c = Canvas(24, 24)
        c.circle(11, 13, 7.2, lambda x, y, d: ink if d > 6.1 else (hex_rgba("#7f8da6") if (x - 11 + y - 13) < -3 else (hex_rgba("#1f232e") if (x - 11 + y - 13) > 3 else hex_rgba("#383e4f"))))
        c.rect(8, 9, 2, 2, hex_rgba("#b7c4db"))
        c.rect(12, 4, 4, 3, ink); c.rect(13, 5, 2, 1, hex_rgba("#d9a441"))
        c.rect(16, 2, 3, 3, hex_rgba("#ff6a1a")); c.rect(17, 2, 2, 2, hex_rgba("#ffe45e")); c.dot(18, 2, white)
        return c

    def icon_coins():
        c = Canvas(24, 24)
        for idx, (cx, cy) in enumerate(((9, 15), (12, 12), (14, 9))):
            c.circle(cx, cy, 5.2, lambda x, y, d, cx=cx, cy=cy: ink if d > 4.2 else (hex_rgba("#fff29c") if x - cx + y - cy < -2 else (hex_rgba("#bd7c13") if x - cx + y - cy > 2 else hex_rgba("#f5b922"))))
            c.rect(cx - 1, cy - 1, 2, 2, hex_rgba("#fff8cc"))
        return c

    def icon_banana():
        c = Canvas(24, 24)
        pts = [(6, 15), (7, 16), (9, 17), (12, 17), (14, 15), (16, 13), (17, 10), (17, 7), (15, 5)]
        for x, y in pts:
            c.circle(x, y, 2.7, lambda xx, yy, d: ink)
        for x, y in pts:
            c.circle(x, y, 1.7, lambda xx, yy, d: hex_rgba("#ffd633"))
        c.rect(14, 4, 2, 2, hex_rgba("#593a1a"))
        c.rect(9, 15, 5, 1, hex_rgba("#fff5a8"))
        return c

    def icon_mine():
        c = Canvas(24, 24)
        for sx, sy in ((4, 13), (19, 13), (6, 8), (17, 8), (11, 5)):
            c.rect(sx - 1, sy - 1, 3, 3, ink); c.dot(sx, sy, hex_rgba("#8a95ad"))
        c.rect(5, 10, 14, 9, ink)
        c.rect(6, 11, 12, 7, hex_rgba("#464e63"))
        c.rect(7, 12, 10, 2, hex_rgba("#76819c"))
        c.rect(10, 7, 4, 4, ink); c.rect(11, 8, 2, 2, hex_rgba("#ff3344")); c.dot(11, 8, hex_rgba("#ff9ca6"))
        return c

    def icon_cannon():
        c = Canvas(24, 24)
        for t in range(10):
            cx, cy = 7 + t, 14 - int(t * 0.6)
            c.circle(cx, cy, 4.0 - t * 0.12, lambda xx, yy, d: ink)
        for t in range(10):
            cx, cy = 7 + t, 14 - int(t * 0.6)
            c.circle(cx, cy, 3.0 - t * 0.12, lambda xx, yy, d: hex_rgba("#5a647a") if yy < cy else hex_rgba("#323847"))
        c.rect(5, 14, 9, 5, ink); c.rect(6, 15, 7, 3, hex_rgba("#9c622e"))
        c.circle(10, 17, 3.0, lambda xx, yy, d: ink if d > 2.0 else hex_rgba("#cfa048"))
        return c

    def icon_barrel():
        c = Canvas(24, 24)
        c.rect(6, 4, 12, 16, ink)
        c.rect(7, 5, 10, 14, hex_rgba("#9e4624"))
        c.rect(8, 6, 3, 12, hex_rgba("#c96538"))
        c.rect(7, 8, 10, 2, hex_rgba("#464d5e"))
        c.rect(7, 14, 10, 2, hex_rgba("#464d5e"))
        c.rect(10, 10, 4, 4, hex_rgba("#f03e3e")); c.rect(11, 11, 2, 2, hex_rgba("#ffd452"))
        return c

    def icon_crate():
        c = Canvas(24, 24)
        c.rect(4, 4, 16, 16, ink)
        c.rect(5, 5, 14, 14, hex_rgba("#a86a34"))
        c.rect(7, 7, 10, 10, hex_rgba("#cf8d4e"))
        c.rect(5, 5, 14, 2, hex_rgba("#ebb06e"))
        for i in range(10):
            c.rect(7 + i, 7 + i, 2, 1, hex_rgba("#75431c"))
        c.rect(7, 7, 10, 1, hex_rgba("#75431c"))
        c.rect(7, 16, 10, 1, hex_rgba("#75431c"))
        return c

    def icon_anchor():
        # Off-axis dish, two/one panel wings, deep hot underbody. Same silhouette as OrbitalDerelict.
        c = Canvas(24, 24)
        d = ImageDraw.Draw(c.img)
        outline = hex_rgba("#151c2c")
        dark = hex_rgba("#394b66")
        glass = hex_rgba("#4c80a5")
        glint = hex_rgba("#8cc5cf")
        cream = hex_rgba("#e8dbc2")
        brass = hex_rgba("#bb7950")
        hot = hex_rgba("#ffc774")
        def part(poly, fill):
            d.polygon(poly, fill=fill, outline=outline)
        part([(1,11),(8,8),(9,10),(8,14),(2,17),(1,16)], dark)
        part([(15,9),(20,7),(23,9),(23,13),(16,16),(15,13)], dark)
        part([(2,12),(4,11),(5,12),(5,14),(2,15)], glass)
        part([(6,10),(7,10),(8,12),(6,13)], glint)
        part([(17,10),(19,9),(20,10),(20,12),(17,13)], glass)
        part([(21,9),(22,10),(22,12),(21,12)], glint)
        part([(8,8),(12,6),(15,7),(17,11),(16,17),(13,20),(9,18),(7,14)], cream)
        part([(12,9),(15,9),(16,12),(15,17),(13,18),(12,14)], brass)
        part([(8,14),(11,14),(14,17),(13,20),(9,18)], dark)
        d.line([(9,16),(11,16),(12,17)], fill=hot)
        part([(10,3),(13,1),(17,2),(16,5),(13,8),(11,7),(12,5)], glint)
        d.line([(12,3),(15,2),(16,3)], fill=cream)
        d.line([(9,21),(11,22),(14,22)], fill=hot)
        return c

    def icon_jump():
        c = Canvas(24, 24)
        c.rect(10, 5, 4, 11, ink)
        c.rect(7, 7, 10, 4, ink)
        c.rect(6, 9, 12, 2, ink)
        c.rect(11, 6, 2, 9, hex_rgba("#4ee07d"))
        c.rect(8, 8, 8, 2, hex_rgba("#7df5a2"))
        c.rect(10, 6, 4, 2, hex_rgba("#c9ffda"))
        c.rect(6, 17, 12, 3, ink); c.rect(7, 18, 10, 1, hex_rgba("#5db4d9"))
        return c

    def icon_end_turn():
        c = Canvas(24, 24)
        c.rect(5, 3, 3, 18, ink); c.rect(6, 4, 1, 16, hex_rgba("#d9d4c7"))
        c.rect(7, 4, 12, 9, ink)
        c.rect(8, 5, 10, 7, hex_rgba("#e34646"))
        c.rect(8, 5, 10, 2, hex_rgba("#ff8278"))
        c.rect(12, 8, 6, 3, hex_rgba("#b02730"))
        return c

    def icon_drawer():
        c = Canvas(24, 24)
        c.rect(6, 10, 12, 4, ink); c.rect(10, 6, 4, 12, ink)
        c.rect(7, 11, 10, 2, hex_rgba("#e5eaf2")); c.rect(11, 7, 2, 10, hex_rgba("#e5eaf2"))
        c.rect(11, 7, 2, 2, white)
        return c

    builders = {
        "wpn_standard_bomb.png": icon_bomb,
        "wpn_pieces_of_eight.png": icon_coins,
        "wpn_banana.png": icon_banana,
        "wpn_mine.png": icon_mine,
        "wpn_cannon.png": icon_cannon,
        "wpn_barrel.png": icon_barrel,
        "wpn_crate.png": icon_crate,
        "wpn_anchor.png": icon_anchor,
        "wpn_jump.png": icon_jump,
        "wpn_end_turn.png": icon_end_turn,
        "wpn_drawer.png": icon_drawer,
    }
    for fname, fn in builders.items():
        target = os.path.join(ROOT, "checkers-brawl", "Assets", "Resources", "UI") if fname == "wpn_anchor.png" else folder
        fn().save(os.path.join(target, fname), f"WeaponIcons/{fname}")


def build_hud_bars():
    folder = os.path.join(UI_DIR, "HudBars")
    os.makedirs(folder, exist_ok=True)
    write_folder_meta(folder, "HudBars")

    ink = hex_rgba("#14151c")
    # 1. 9-slice 血条槽 (16x12)
    track = Canvas(16, 12)
    track.rect(0, 0, 16, 12, ink)
    track.rect(1, 1, 14, 10, hex_rgba("#3d404f"))
    track.rect(1, 2, 14, 9, hex_rgba("#1b1d26"))
    track.rect(2, 2, 12, 8, hex_rgba("#242733"))
    track.save(os.path.join(folder, "bar_track_9slice.png"), "HudBars/bar_track_9slice.png", border=(3, 3, 3, 3))

    # 2. 红蓝与残影填充条 (12x10)
    for name, dark, mid, hi in (
        ("bar_fill_red_9slice.png", "#8f1f2b", "#d93b4a", "#ff8a8e"),
        ("bar_fill_blue_9slice.png", "#1a4d8f", "#2e82e5", "#85d1ff"),
        ("bar_ghost_9slice.png", "#cbd5e1", "#f8fafc", "#ffffff"),
    ):
        bar = Canvas(12, 10)
        bar.rect(0, 0, 12, 10, hex_rgba(mid))
        bar.rect(0, 0, 12, 2, hex_rgba(hi))
        bar.rect(0, 8, 12, 2, hex_rgba(dark))
        bar.save(os.path.join(folder, name), f"HudBars/{name}", border=(2, 2, 2, 2))

    # 3. 8x10 微型棋子 Pips
    for name, main, hi in (
        ("pip_chess_red.png", "#df3b4b", "#ff8c8f"),
        ("pip_chess_blue.png", "#3385e6", "#87ceff"),
        ("pip_chess_dead.png", "#454857", "#696e82"),
    ):
        p = Canvas(8, 10)
        p.rect(2, 0, 4, 5, ink); p.rect(1, 1, 6, 3, ink)
        p.rect(1, 5, 6, 5, ink); p.rect(0, 7, 8, 3, ink)
        p.rect(2, 1, 4, 3, hex_rgba(main)); p.dot(2, 1, hex_rgba(hi))
        p.rect(2, 5, 4, 4, hex_rgba(main)); p.rect(1, 7, 6, 2, hex_rgba(main))
        p.dot(2, 6, hex_rgba(hi))
        if "dead" in name:
            for d in range(4):
                p.dot(2 + d, 2 + d, hex_rgba("#cfd6e6"))
                p.dot(5 - d, 2 + d, hex_rgba("#cfd6e6"))
        p.save(os.path.join(folder, name), f"HudBars/{name}")

    # 4. 斜角回合徽章底板 (24x16)
    for name, dark, face, hi in (
        ("turn_badge_red_9slice.png", "#7a1925", "#cf3442", "#ff878c"),
        ("turn_badge_blue_9slice.png", "#16437a", "#2a78d9", "#82cbff"),
    ):
        b = Canvas(24, 16)
        b.rect(0, 0, 24, 16, ink)
        b.rect(1, 1, 22, 14, hex_rgba(hi))
        b.rect(2, 2, 21, 13, hex_rgba(dark))
        b.rect(2, 2, 20, 12, hex_rgba(face))
        b.save(os.path.join(folder, name), f"HudBars/{name}", border=(4, 4, 4, 4))


if __name__ == "__main__":
    build_chess_avatars()
    build_weapon_icons()
    build_hud_bars()
    print("UI_SPRITES_GENERATED_OK")
