# 伤害跳字独立预览

不启动 Unity，把 `PirateCrew.Fx.DamageNumberRules` 与 `DamageNumberGlyph`（本仓规则核 + 3×5 点阵字形，单一真源）
采样成逐帧数据/贴图，按 pixelfx `ui/damage-number` 口径（5×7 比例字 + 红渐变/描边/投影 + 抛体压扁弹跳）渲染，再合成 GIF。

```bash
# PATH 里需要有 ffmpeg（Windows 本机可用 F:\FormatFactory）
export PATH="/f/FormatFactory:$PATH"
tools/fx-preview/damage-number/make_gif.sh export/damage-number_preview.gif
```

演示时间轴在 `Program.cs` 的 `hits` 表（命中时刻/伤害/普通或暴击/种子），
改完重跑即可；曲线本身仍在游戏用的 `DamageNumberRules.cs`，预览不复制一份参数。
