# 甲板材质 / 反光 A/B

同一场景（第一版 Level 90，45°）、同一机位（`close`，可见 7 m）、同一 1920×1080 屏抓
（2× 艺术画布）。只切两个变量：

- 甲板顶板材质：`ME_SilverDark` / `ME_Gunmetal`
- 反光开关：材质默认 `_Smoothness` / `-pixelartSmoothness 0`（全场景 ToonLit `_Smoothness` 覆盖为 0）

| 文件 | 顶板 | 反光 |
| --- | --- | --- |
| `silverdark-reflection-on.png` | `ME_SilverDark` | 开（默认 0.48） |
| `silverdark-reflection-off.png` | `ME_SilverDark` | 关（0） |
| `gunmetal-reflection-on.png` | `ME_Gunmetal` | 开（默认 0.38） |
| `gunmetal-reflection-off.png` | `ME_Gunmetal` | 关（0） |

## 两种材质

| 项 | `ME_SilverDark` | `ME_Gunmetal` |
| --- | --- | --- |
| 十六进制 | `#6F7C88` | `#4A5560` |
| Blender roughness / metallic | 0.44 / 0.35 | 0.50 / 0.25 |
| Unity `_Smoothness` / `_Metallic` | 0.48 / 0.35 | 0.38 / 0.25 |
| 第一版用途 | **甲板顶板** | 平台基座 / 侧裙 / 结构件 |

`ME_SilverDark` 更亮、反光更强，受光读作 `#677583`，吃硬阴影读作 `#414B57`；
`ME_Gunmetal` 更暗、更哑，`#4A5560` 已接近 `ME_SilverDark` 的阴影值，铺满顶板会把
“受光甲板 / 硬阴影”两级压成一级，拼缝和板面高光也随之消失。

## 反光开关

`PostLineToonLit` 的高光是 Blinn-Phong：`_Smoothness` 同时定高光大小与强度，0 = 无高光、
无掠射亮环；`_Metallic` 另影响高光取色与漫反射压暗。A/B 的“关”只把 `_Smoothness` 覆盖为 0，
`_Metallic` 保留，所以能单独看“反光层”而不改材质色。
