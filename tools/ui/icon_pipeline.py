#!/usr/bin/env python3
"""Pixel-art UI icon extraction & Unity Sprite .meta pipeline.

Canonical workflow doc: docs/技术/资产管线/UI图标流水线.md
"""
from collections import deque
from pathlib import Path
import re
import uuid
from PIL import Image


def is_pure_magenta(r: int, g: int, b: int) -> bool:
    """Strict pure neon magenta (#FF00FF with JPEG tolerance). Never matches purple/violet objects."""
    return r > 205 and b > 205 and g < 85 and abs(r - b) < 55


def is_strict_enclosed_magenta(r: int, g: int, b: int) -> bool:
    """Ultra-strict neon #FF00FF for enclosed holes (ring loops, handles, parachute cords, wheel spokes)."""
    return r > 225 and b > 225 and g < 55 and abs(r - b) < 40


def is_magenta_halo(r: int, g: int, b: int) -> bool:
    """1-2px JPEG chroma halo strictly bordering already-removed magenta background."""
    return r > 155 and b > 155 and g < min(r, b) - 65 and abs(r - b) < 60


def remove_magenta_clean(cell_rgba: Image.Image) -> Image.Image:
    """Exterior flood-fill + enclosed strict-magenta hole cleanup + 2px exterior halo trim."""
    cell = cell_rgba.convert("RGBA")
    w, h = cell.size
    px = cell.load()
    is_bg = [[False] * w for _ in range(h)]
    q = deque()

    for y in range(h):
        for x in range(w):
            r, g, b, _ = px[x, y]
            on_edge = x == 0 or y == 0 or x == w - 1 or y == h - 1
            if (on_edge and is_pure_magenta(r, g, b)) or is_strict_enclosed_magenta(r, g, b):
                is_bg[y][x] = True
                q.append((x, y))

    while q:
        x, y = q.popleft()
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            nx, ny = x + dx, y + dy
            if 0 <= nx < w and 0 <= ny < h and not is_bg[ny][nx]:
                r, g, b, _ = px[nx, ny]
                if is_pure_magenta(r, g, b):
                    is_bg[ny][nx] = True
                    q.append((nx, ny))

    for _ in range(2):
        fringe = []
        for y in range(h):
            for x in range(w):
                if not is_bg[y][x]:
                    if any(
                        0 <= x + dx < w and 0 <= y + dy < h and is_bg[y + dy][x + dx]
                        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))
                    ):
                        r, g, b, _ = px[x, y]
                        if is_magenta_halo(r, g, b):
                            fringe.append((x, y))
        for x, y in fringe:
            is_bg[y][x] = True

    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    opx = out.load()
    for y in range(h):
        for x in range(w):
            if not is_bg[y][x]:
                r, g, b, _ = px[x, y]
                opx[x, y] = (r, g, b, 255)
    return out


def extract_pixel_sprite(cell_rgba: Image.Image, target: int, pad: int = 0) -> Image.Image:
    """Extract a crisp 1:1 native pixel-art sprite with dark-outline preservation and hard alpha."""
    rgba = remove_magenta_clean(cell_rgba)
    bbox = rgba.getbbox()
    if not bbox:
        return Image.new("RGBA", (target, target), (0, 0, 0, 0))

    crop = rgba.crop(bbox)
    sw, sh = crop.size
    px = crop.load()
    inner = max(1, target - pad * 2)
    scale = min(inner / sw, inner / sh)
    nw = max(1, int(round(sw * scale)))
    nh = max(1, int(round(sh * scale)))
    ox = (target - nw) // 2
    oy = (target - nh) // 2

    out = Image.new("RGBA", (target, target), (0, 0, 0, 0))
    opx = out.load()

    for ty in range(nh):
        y0 = int(ty * sh / nh)
        y1 = max(y0 + 1, int((ty + 1) * sh / nh))
        for tx in range(nw):
            x0 = int(tx * sw / nw)
            x1 = max(x0 + 1, int((tx + 1) * sw / nw))
            opaque = []
            total = (x1 - x0) * (y1 - y0)
            for y in range(y0, y1):
                for x in range(x0, x1):
                    r, g, b, a = px[x, y]
                    if a >= 128:
                        opaque.append((r, g, b))
            if len(opaque) < total * 0.35:
                continue

            darks = [c for c in opaque if (c[0] * 299 + c[1] * 587 + c[2] * 114) < 58000]
            if len(darks) >= len(opaque) * 0.42:
                r = sum(c[0] for c in darks) // len(darks)
                g = sum(c[1] for c in darks) // len(darks)
                b = sum(c[2] for c in darks) // len(darks)
            else:
                brights = [c for c in opaque if (c[0] * 299 + c[1] * 587 + c[2] * 114) >= 58000] or opaque
                brights.sort(key=lambda c: c[0] * 299 + c[1] * 587 + c[2] * 114)
                lo = len(brights) // 4
                hi = max(lo + 1, len(brights) - len(brights) // 4)
                band = brights[lo:hi]
                r = sum(c[0] for c in band) // len(band)
                g = sum(c[1] for c in band) // len(band)
                b = sum(c[2] for c in band) // len(band)
            opx[ox + tx, oy + ty] = (r, g, b, 255)

    # Final safety pass: ensure zero residual magenta pixels and strict binary alpha
    for y in range(target):
        for x in range(target):
            r, g, b, a = opx[x, y]
            if a == 255 and is_pure_magenta(r, g, b):
                opx[x, y] = (0, 0, 0, 0)
            elif a not in (0, 255):
                opx[x, y] = (r, g, b, 255 if a >= 128 else 0)
    return out


def crop_grid_cell(sheet_rgba: Image.Image, rows: int, cols: int, row: int, col: int) -> Image.Image:
    """Slice a single (row, col) cell from a uniform rows x cols sprite sheet."""
    w, h = sheet_rgba.size
    cw, ch = w / float(cols), h / float(rows)
    return sheet_rgba.crop((int(col * cw), int(row * ch), int((col + 1) * cw), int((row + 1) * ch)))


def make_chunky_anchor(sprite_paths: list[Path], out_path: Path, canvas_size: int = 1024) -> None:
    """Build a nearest-neighbor enlarged 2x2 chunky style anchor sheet for Nano Banana 3."""
    canvas = Image.new("RGBA", (canvas_size, canvas_size), (255, 0, 255, 255))
    half = canvas_size // 2
    for idx, p in enumerate(sprite_paths[:4]):
        r, c = divmod(idx, 2)
        im = Image.open(p).convert("RGBA")
        scale = max(1, (half - 64) // max(im.width, im.height))
        up = im.resize((im.width * scale, im.height * scale), Image.NEAREST)
        x = c * half + (half - up.width) // 2
        y = r * half + (half - up.height) // 2
        canvas.alpha_composite(up, (x, y))
    out_path.parent.mkdir(parents=True, exist_ok=True)
    canvas.convert("RGB").save(out_path)


def validate_hard_alpha(img: Image.Image, expected_size: int) -> None:
    """Assert exact square size and hard binary alpha (0 or 255)."""
    if img.size != (expected_size, expected_size):
        raise ValueError(f"Expected {expected_size}x{expected_size}, got {img.size}")
    alphas = {px[3] for px in img.get_flattened_data()}
    if not alphas.issubset({0, 255}):
        raise ValueError(f"Soft alpha values found: {sorted(alphas)[:8]}")


def write_sprite_meta(png_path: Path) -> None:
    """Write a Unity 2022.3 Sprite TextureImporter .meta while preserving existing guid & spriteID."""
    meta_path = Path(str(png_path) + ".meta")
    guid = uuid.uuid4().hex
    sprite_id = uuid.uuid4().hex
    if meta_path.exists():
        old = meta_path.read_text(encoding="utf-8", errors="ignore")
        m_guid = re.search(r"^guid:\s*([0-9a-fA-F]+)", old, re.M)
        if m_guid:
            guid = m_guid.group(1)
        m_sid = re.search(r"spriteID:\s*([0-9a-fA-F]+)", old)
        if m_sid:
            sprite_id = m_sid.group(1)

    content = f"""fileFormatVersion: 2
guid: {guid}
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 12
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
  spriteBorder: {{x: 0, y: 0, z: 0, w: 0}}
  spriteGenerateFallbackPhysicsShape: 1
  alphaUsage: 1
  alphaIsTransparency: 0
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
    meta_path.write_text(content, encoding="utf-8", newline="\n")


def save_icon(img: Image.Image, out_path: Path, expected_size: int) -> None:
    """Validate, write PNG, and write GUID-preserving Unity Sprite .meta."""
    validate_hard_alpha(img, expected_size)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    img.save(out_path)
    write_sprite_meta(out_path)
