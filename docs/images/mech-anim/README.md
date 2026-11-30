# 机械机关展示场 · 图与动画

> 独立场景 `Assets/Scenes/Pixelart/PixelartMechAnim.unity`（取景 **Level 91**），
> 32×24 m 深灰甲板，六件红警建筑式可动机关；不混旧 `PixelartMechDemo` 的标准件。
> 同一套 PostLineToonLit / 水面 / 硬阴影 / 2× 艺术画布；机身 135°。
> 形体口径 = 经典机械 Chamfer，一个壳体一个轮廓（底切角 / 直壁 / 黑夹层 / 盖 / 顶切角共用一套角切平面），
> 细节锐边；参考 [`../mech-pixel-ref/y2k-heavy-chamfer-case.jpg`](../mech-pixel-ref/y2k-heavy-chamfer-case.jpg)。
> 配色 = 方案跟功能走：重工业黄（冲压线 / 工厂）、热工橙（精炼厂 / 冷却塔）、军电绿（碉堡 / 雷达），
> 切角亮银、夹层黑、盖板奶油；色板封闭（见交接档 §3.2）。

| 文件 | 内容 |
| --- | --- |
| `pl91-wide.png` | 展示场全景（游戏战斗相机 wide 档，1920 屏抓，艺术画布 960×540） |
| `pl91-close.png` | 诊断特写（13 m 高档，看切角/夹层/螺栓；不是游戏战斗镜头） |
| `motion.gif` | 32 帧连拍循环（约 10.8 s，帧长按真实游戏时间）：六件同时按各自时间线动作 |
| `sequence-bunker.png` | 碉堡一周期 9 帧：开盖 → 炮塔升起 → 扫射两发（后坐 + 炮口闪光）→ 缩回 → 关盖 |
| `sequence-factory.png` | 战车工厂 9 帧：出车 → 门关 → 开上升降台 → 整车沉入黑井 → 空台面升回 |
| `sequence-press.png` | 冲压线 9 帧：辊道步进 → 滑块砸下（液压杆露出、料箱压扁、蒸汽）→ 停留 → 抬起 |
| `sequence-refinery.png` | 精炼厂 9 帧：侧面料仓经溜槽装矿 → 翻斗车沿陡轨上升 → 料斗上翻倒卸矿 → 下降 |
| `blender-iso.jpg` | Blender 同机位正交预览，闭合态（建模预览，不是游戏画面） |
| `blender-posed.jpg` | Blender 同机位，摆到动作中段：检查枢轴/朝向 |

## 六件机关与时间线

| 件 | 常规行为 | 周期 | 可动节点 |
| --- | --- | --- | --- |
| 冲压线 | 辊道步进送料 → 滑块加速砸下（料箱压扁、蒸汽）→ 停留 → 抬起 → 出料斗 | 5.2 s | `Anim_Press_Ram` / `_Billet_0..3` / `_Steam_0..1` |
| 开合碉堡 | 双开盖后掀 → 炮塔从黑井升起 → 左右扫射两发 → 缩回 → 关盖；信标灯闪烁 | 10.4 s | `Anim_Bunker_Door_B/F` / `_Turret` / `_Flash` / `_Beacon` |
| 战车工厂 | 卷帘门分段卷进门楣 → 运兵车开出 → 门关 → 开上升降台 → 整车沉入甲板 → 空台面升回；烟囱冒烟 | 16 s | `Anim_Factory_Door_0..7` / `_Carrier` / `_Lift` / `_Smoke_0..1` / `_Lamp` |
| 精炼厂 | 矿块从侧面料仓经溜槽滑进翻斗车 → 沿陡轨上升 → 料斗上方翻倒卸矿 → 下降；炉筒持续回转 | 8 s | `Anim_Refinery_Skip` / `_Ore_0..2` / `_Drum` |
| 雷达塔 | 碟面连续扫描，顶灯闪烁 | 连续 | `Anim_Radar_Dish` / `_Beacon` |
| 冷却塔 | 六叶风扇连续转 + 蒸汽周期上飘 | 连续 / 3.2 s | `Anim_Cooling_Fan` / `_Steam_0..3` |

摆位先按功能分区、再按屏幕遮挡调（俯角 30° 下近处偏下、远处偏高）：后排是一条生产线
（精炼厂 → 冲压线 → 战车工厂，物流从右往左），前排正中是碉堡（射界清空），公用设施贴右前角
（冷却塔、油罐），物流堆场贴左前；高的全在后排或独占一列。升降台竖井离甲板前缘 ≥ 6 m，
井深 5.1 m，运兵车沉到底时车顶也在视线以下。分区表与硬约束见
[`tools/blender/scene/mechdemo/README.md`](../../../tools/blender/scene/mechdemo/README.md)。

每张图出图前都过了 Blender 侧的穿模审计（静态 / 扫掠 / 浮空 / 布局，见同一份 README 的
「防穿模流程」）；游戏里的动作与审计用的动作由契约测试保证一致。

## 生成

```bash
B="F:/SteamLibrary/steamapps/common/Blender/blender.exe"
# 机关展示场 FBX（保留 Anim_* 可动件自身枢轴）+ Blender 预览；先过穿模审计，不过就退出码 1
"$B" -b --factory-startup --python-exit-code 1 -P tools/blender/scene/mechdemo/build_anim.py

# Unity 场景 + 演示播放器（一次启动串跑）
tools/headless/run.sh chain \
  "PirateCrew.EditorTools.PixelartMechDemoSetup.BuildAnimShowcase;PirateCrew.EditorTools.MechDemoCaptureBuild.Build"

# 出图 / 连拍（播放器）。-pixelartMotionTime 把机关时间轴直接钉到指定秒数（不是等游戏时间——
# 场景加载本身就吃掉两秒多，早期相位只能这样抓）。日志用 -logFile 落到输出目录，拼 GIF / 分镜要读：
#   31.8 s = 碉堡全关 + 滑块在顶 + 工厂门关/升降台升回 + 翻斗车在底装满矿（会动的都处于闭合态）
#   0.5 s  = 连拍起点，帧 0 落在约 1 s、间隔约 0.4 s，32 帧覆盖工厂开门→出车→关门→沉入与
#            碉堡开盖→升起→扫射→关盖各一个完整周期，精炼厂一整圈含装矿
P=external/mech-demo-player
"$P/PirateCrew3D_MechDemo.exe" -pixelartOut "<绝对目录>" -pixelartLevel 91 -pixelartMotionTime 31.8 \
  -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
"$P/PirateCrew3D_MechDemo.exe" -pixelartOut "<绝对目录>" -pixelartLevel 91 \
  -pixelartMotionTime 0.5 -pixelartMotionFrames 32 -screen-width 1920 -screen-height 1080 -screen-fullscreen 0

# 连拍帧拼 GIF（帧长读 Player.log 里每帧的游戏时间）
python tools/blender/scene/mechdemo/motion_gif.py <连拍目录> motion.gif <连拍目录>/player.log

# 从同一批连拍帧按机关时间轴挑 9 帧裁 3×3 分镜（碉堡/工厂/冲压/精炼各一张）
python tools/blender/scene/mechdemo/sequence_board.py <连拍目录> . <连拍目录>/player.log
```
