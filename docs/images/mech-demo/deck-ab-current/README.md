# 当前 v2 地图 · SilverDark 反光候选

当前 `PixelartMechDemo`（135° / 游戏相机 22.5 m / 2× 艺术画布）上的同机位对比。
上一组 `../deck-ab/` 是第一版三平台场景，只用于隔离材质变量，不是当前地图示例。

| 文件 | 顶板/反光 |
| --- | --- |
| `baseline-reflection-on.png` | SilverDark，旧参数 `_Smoothness 0.48 / _Metallic 0.35`，无边缘光 |
| `tuned-reflection-on.png` | SilverDark，候选 `0.62 / 0.75`；烤漆 `0.55 / 0.55`；金属/玻璃边缘光 alpha 0.40 |
| `tuned-reflection-off.png` | 同候选，`-pixelartSmoothness 0` 关高光/掠射环；边缘光仍保留 |

## 候选参数

| 槽 | Smoothness | Metallic | 边缘光 |
| --- | --- | --- | --- |
| `ME_SilverDark`（甲板顶板） | 0.62 | 0.75 | 是 |
| `ME_Silver` | 0.68 | 0.85 | 是 |
| `ME_Gunmetal` | 0.55 | 0.65 | 是 |
| `ME_Glass` | 0.75 | 0.35 | 是 |
| 烤漆红/黄/蓝/绿/橙 | 0.55 | 0.55 | 否 |
| `ME_Cream` | 0.58 | 0.35 | 否 |
| `ME_Black` | 0.45 | 0.45 | 否 |

反光塑料感来自高光偏纯白；`PostLineToonLit` 的 `_UseToneColors` 分支里 `_Metallic` 只影响
`specColor = lerp(white, albedo, _Metallic)`，不会压暗漫反射，所以提高金属度可以把高光拉向
固有色、减少白斑，同时保留原本的色带/阴影。`_Smoothness` 提高则把高光斑收紧。
边缘光由 PostLine 描边趟画在轮廓线内侧，逐材质 `_RimLightColor` 的 alpha 是强度；本候选只登记
金属/玻璃槽，颜色为冷色 `(0.55, 0.72, 0.95, 0.40)`。
