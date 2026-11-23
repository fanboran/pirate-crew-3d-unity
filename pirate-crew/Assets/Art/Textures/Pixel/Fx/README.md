# PixelFx（代码生成的像素特效素材）

本目录的 `Resources/PixelFx/**` 是 [patch-gg/pixelfx](https://github.com/patch-gg/pixelfx)（MIT）
生成的**精灵图素材**，不是手绘资产。运行时由 `PixelFxSheet` + `PixelFxPlayer` 播放
（`Assets/Scripts/PirateCrew/Fx/`），战斗接入层是 `Assets/Scripts/UI/PixelFxLayer.cs`。

## 许可与归属

- 上游：patch-gg/pixelfx，MIT；特效改编自 **Hugo Duprez** 的
  [Sprite Fusion 像素 VFX](https://www.spritefusion.com/pixel-art-vfx)，Copyright (c) 2026 Hugo Duprez，MIT；
  演出时序改编自 **Hollow Crown**（rehan-remade，MIT）。完整声明见上游 `NOTICE.md`。
- 商用/再分发时保留本段归属即可（MIT 的署名要求）。

## 生成管线（唯一入口）

```bash
# 1) 取上游（工作台目录，不入库）
git clone --depth 1 https://github.com/patch-gg/pixelfx.git external/pixelfx

# 2) 导出 + 拷入本目录（一条命令）
tools/pixelfx/export.sh external/pixelfx ice/frost-nova impacts/hit-spark explosions/small-explosion
```

`export.sh` 调 `node tools/render.mjs <effect> --sheet`，把
`records/<category>/<name>/<name>.png|json` 复制到
`Assets/Art/Textures/Pixel/Fx/Resources/PixelFx/<category>/`。

## 加一个新特效

1. 从 `external/pixelfx/docs/CATALOG.md` 或 `src/fx/<category>/` 选 id；
2. 跑上面的 `export.sh`（支持一次多个 id）；
3. Unity 重新导入后，`PixelFxLayer` 用 `Resources.Load("PixelFx/<category>/<name>")` 即可按路径播放；
4. EditMode 契约测试 `Assets/Tests/Fx/PixelFxPipelineTests.cs` 会校验
   「PNG 网格尺寸自洽 + 像素导入五项（Point / mip off / Uncompressed / sRGB / alphaIsTransparency off）」。

## 目录约定

- 本目录在 `Assets/Art/Textures/Pixel/**` 之下 → 由 `PixelArtTexturePostprocessor` 强制按像素纹理导入；
- 需要运行时按路径加载，所以 PNG/JSON 放在本层嵌套的 `Resources/` 里；
- JSON 是 Aseprite 风格帧表（帧矩形/fps/循环/轴心/列数），不要手改，重新生成即可；
- **逐资产例外**：精灵表网格（如 2592×2304）超过 Unity 默认 2048 上限，
  `Assets/Editor/Art/PixelFxSheetPostprocessor.cs` 只对本目录把 `maxTextureSize` 抬到 4096；
  其余五项仍由像素纹理规则统一管。手改 `.meta` 无效（Unity 重导会重置 maxTextureSizeSet）。
