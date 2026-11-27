# 伤害数字调研素材

> 来源：`feat/fx-damage-numbers` 分支（未合并）的伤害数字重做线，2026-11-24。
> 本目录只收**调研与预览产物**；完整实现（像素 fx 播放器 / 伤害数字生成器 / 游戏内实验室 /
> 规则测试，9 个提交）在该分支上，等 [待办/伤害数字](../../项目/待办/伤害数字.md) 的
> 规格裁决后再定合并口径——不把未验收的代码直接塞进主线。

## 文件

| 文件 | 是什么 |
| --- | --- |
| `dnfx_candidates.jpg` / `dnfx_top3.jpg` | 外部参考候选（dnfx 系）三选一阶段的候选板 |
| `dnfx_stardew_bounce.png` / `dnfx_terraria_normal.png` / `dnfx_d01_world_digits.png` | 三种参考观感的静帧（星露谷弹跳 / 泰拉瑞亚常规 / 世界空间数字） |
| `dmg_sheet2.png` | 候选与自研版本的对比表 |
| `dmg_close_f020.png` | 战斗场景近景帧（艺术像素锚定口径） |
| `damage-number_preview.gif` | 独立预览工具渲染的动画 |
| `old/f*.png` | 旧实现（已随 FX 模块删除）的实拍帧，仅作沿革 |
| `pixelfx_ref/f*.png` | pixelfx 精灵表参考帧 |
| `lab/f_*.png` | 游戏内实验室实拍抽样（原始 150 帧在 `temp/dmg-lab-frames/`，不入库） |

## 复现

- **独立预览（不启 Unity）**：`tools/fx-preview/damage-number/`——dotnet 控制台渲染 + python 合成帧，
  用法见该目录 `README.md`；产物即本目录的 `damage-number_preview.gif`。
- **游戏内实验室**：分支 `feat/fx-damage-numbers` 的 `Assets/Editor/Lab/DamageNumberLabCapture.cs`，
  输出目录用环境变量 `PC3D_DMG_LAB_DIR` 指定。
- **像素 fx 精灵表导出**：`tools/pixelfx/export.sh <pixelfx 检出目录>`（依赖 `external/pixelfx`，
  导出到 `Assets/Art/Textures/Pixel/Fx/Resources/PixelFx/`）。
