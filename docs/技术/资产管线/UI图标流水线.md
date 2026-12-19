# UI 图标流水线

> 面向本仓等距像素卡通 UI（Aseprite 暗色皮肤）的原生像素图标生产、切图、入库与验收操作手册。
> UI 控件尺寸与九宫格边界口径见 [UI九宫格.md](UI九宫格.md)；图标代码入口见 [UiIcons.cs](../../../checkers-brawl/Assets/Scripts/UI/Skin/UiIcons.cs)；武器中文名与非海盗语义真源见 [UiTextRules.cs](../../../checkers-brawl/Assets/Scripts/UI/UiTextRules.cs)。

## 1. 像素尺寸档与落盘路径

所有图标以 **1:1 原生整数像素**显示，运行期不做分数缩放；偶数图标配偶数按钮容器，保证居中零半像素偏移。

| 类别 | 原生尺寸 | 落盘路径 | 加载入口 |
| --- | --- | --- | --- |
| 战斗武器（全 `WeaponId`） | `20×20` | `checkers-brawl/Assets/Resources/UI/wpn_<id小写>.png` | `PawnPortraitAnimator.GetOrCreateWeaponIconSprite` |
| 赌徒骰子（全 `DieKind`）与 20px 肉鸽物件 | `20×20` | `checkers-brawl/Assets/Resources/UI/Icons/{die_*,rl_*,att_*}.png` | `UiIcons.Die` / `UiIcons.Attachment(..., small: false)` |
| 战斗主行动 / 相机方钮（跳跃、结束回合、居中、远景） | `14×14` | `checkers-brawl/Assets/Resources/UI/Icons/cmd_*.png` | `UiIcons.SetButtonGlyph(..., 14)` |
| 通用菜单 / 设置 / 选关行 / 确认取消 / 12px 挂件行标 | `12×12` | `checkers-brawl/Assets/Resources/UI/Icons/{ui_*,cmd_confirm,cmd_cancel,*_12}.png` | `UiIcons.ApplyButtonIcon` / `AttachRowIcon` / `PlaceFixedLeftIcon` |
| 战斗瞄准操作读数与状态徽标 | `12×12` | `checkers-brawl/Assets/Art/Sprites/UI/OperationIcons/op_*.png` | `BattleHud` 序列化引用（**严禁改动原有 `.meta` GUID**） |
| 武器栏窄屏翻页箭头（`cmd_prev` / `cmd_next`） | `10×10` | `checkers-brawl/Assets/Resources/UI/Icons/cmd_{prev,next}.png` | `UiIcons.SetButtonGlyph(..., 10)` |

按钮视觉对齐铁律：Aseprite `button_normal` 九宫格上切片 `4` / 下切片 `6`，视觉亮面中心比几何中心高 `1` 画布格。按钮内图标统一按 `y = +1`（Unity 坐标系）对齐亮面中心；武器/骰子大格（`28×38` / `38×38`）中，20×20 图标顶距 `y = 3`、下方弹药/骰数 `y = 23, h = 11`，完全落入亮面平涂区、避开底边 4px 立体阴影。

## 2. 生图工作流（Nano Banana 3 / `generate_image`）

> 铁律：**只走 AI 生图出正式图标，绝不用代码矩阵拼毛坯凑数**；触发模型配额冷却时暂停等待恢复，不降级交付。

### 2.1 三项硬前置（每次调用必带）

1. **纯方块风格锚点图（最关键）**：
   - 将已过关的原生像素图（武器/道具组用 `wpn_cannonball`、`wpn_piecesofeight`、`att_armor_shell`、`att_spring_boots`；UI 图标组用 `ui_battle`、`ui_settings`、`cmd_jump`、`cmd_end_turn`）用 **`Image.NEAREST` 最近邻整数倍放大**合成 `1024×1024` 风格锚点图（见 `tools/ui/icon_pipeline.py` 的 `make_chunky_anchor`），再传入 `ImagePaths[0]`。
   - **原理**：直接传高分平滑原稿会让图生图锁定百像素级细节、压过提示词里的低分像素约束；传最近邻巨型像素块图，模型会直接按目标原生像素粒度落笔。
2. **真实物体照片参考（复杂写实件必垫）**：
   - 遇到多面体骰子（D4–D20/D%）、机械/器物等易画歪结构的物件，先从公共图库（如 Wikimedia Commons）搜高清实拍照片放进 `ImagePaths[1]`，提示词明确声明「仅参考其真实 3D 比例与结构，以图 1 的原生粗像素粒度重绘」。不用粗糙脚本多边形当参考图。
3. **`4×4` 高密度合图（16 枚 / 张）**：
   - `generate_image` 固定输出 `1024×1024`（`1:1`），排 `4×4` 时每格有 `256×256`，足够精确表达 `20×20` / `14×14` / `12×12` 像素块，同时将全游戏 60+ 图标压缩到 **4~5 次调用**内完成，既保风格高度一致又省配额。
   - 连续批次可将上一张已验收的 `4×4` 成品表与纯方块锚点一起传入 `ImagePaths`，锁定整套游戏的色温、光向（左上主光）、描边粗细与格距。

### 2.2 提示词必备约束清单

- **背景与格距**：纯平亮品红底 `#FF00FF`，4 行 × 4 列严格居中、图标四周留足空白，禁止网格线、外框、投影和格下文字标注。
- **像素与轮廓**：明确目标逻辑分辨率（`20x20` 或 `12x12`/`14x14`）、均匀粗方块像素、零平滑斜线、零抗锯齿、零不可读微字；外围封闭 1 像素深炭描边（`#141216`）。
- **题材红线**：非海盗题材；描述严格对齐 [UiTextRules.cs](../../../checkers-brawl/Assets/Scripts/UI/UiTextRules.cs) 的正式物品语义（如 `Dynamite`=鸣铃、`Mine`=萤石、`ParachuteBomb`=飘伞铃、`RumBottle`=染色瓶、`GunpowderBarrel`=幻彩块、`Anchor`=坠星舱、`Seagull`=投递鸥、`VoodooDoll`=影偶）。

## 3. 原稿归档、切图抠底与重采样（`tools/ui/`）

所有 `1024×1024` AI 生图原稿统一归档在 `tools/ui/sheets/`（随仓库持久化），后续如需提高 UI 图标显示面积、整体改动采样分辨率，无需重新生图，直接一行命令按新尺寸档重采样并自动保留全部 `.meta` GUID：

```bash
# 按现行默认档（20 / 14 / 12 / 10）全量重切
python3 tools/ui/build_ui_icons.py

# 例：把 12px 档统一重采样到 16px（或 20px）
python3 tools/ui/build_ui_icons.py --size-12 16
```

单张 `4×4` 生图完成后，切图与写 `.meta` 统一走 `tools/ui/icon_pipeline.py`：

1. **边缘泛洪 + 封闭纯品红孔洞抠底（`remove_magenta_clean`）**：
   - 从每格四边做 `is_pure_magenta`（`r>205, b>205, g<85, |r-b|<55`）泛洪，**不按全局色度误杀内部紫/粉道具**（保护 `D12`、`影偶`、`染色瓶`、`幻彩块`）；
   - 同时以更严苛的纯霓虹品红阈值 `is_strict_enclosed_magenta`（`r>225, b>225, g<55, |r-b|<40`）清除封闭环路内镂空（如 `双生果` 果柄缝、`鸣铃` 顶环、`飘伞铃` 伞绳缝、`加农炮` 车轮辐条、`急救包`/`奖杯` 提手、`爆破引信` 绳圈）；
   - 仅对紧贴背景的 2 像素边界做品红 JPEG 杂边清理。
2. **暗描边保真采样（`extract_pixel_sprite`）**：
   - 裁净透明边后按等比居中映射到目标原生尺寸（`20` / `14` / `12` / `10`），格内采样对暗描边占比 `>= 42%` 的单元优先保留暗描边色，其余取中间 50% 亮度截尾均值，既保住 AI 原生细腻过渡色与 1px 暗轮廓，又不产生半透明发虚边。
   - 输出强校验：全部像素 Alpha 严格为 `0` 或 `255`（硬透明）。
3. **Unity Sprite `.meta` 规范（`write_sprite_meta`）**：
   - 固定参数：`textureType: 8`（Sprite）、`spriteMode: 1`、`filterMode: 0`（Point）、`enableMipMap: 0`、`textureCompression: 0`（Uncompressed）、`sRGBTexture: 1`、`alphaIsTransparency: 0`、`spritePixelsToUnits: 100`。
   - 覆盖已有贴图（如 `OperationIcons/op_*.png`、`wpn_*.png`）时**强制回读并保留原 `.meta` 的 `guid` 与 `spriteID`**，不断开场景/Prefab 序列化引用。

## 4. 验收与防回退门禁

1. **带中文名拼图验收（必过肉眼关）**：每批 `4×4` 切图后生成 4× 放大 + 2× 暗底实装对比图，并在每格标注 [UiTextRules.cs](../../../checkers-brawl/Assets/Scripts/UI/UiTextRules.cs) 官方中文名与资源键，逐格检查：
   - 无封闭孔洞品红残留、无紫/粉道具内部误抠；
   - 同批与已入库锚点之间画风、粗细、明度落差可控；
   - 12×12 / 14×14 / 20×20 在 2× 实装按钮中轮廓清晰可辨。
2. **整屏 2× 实装核验**：用真实 Aseprite `Parts/*.png` 九宫格切片与 `Assets/Art/Fonts/FusionPixel*.ttf` 渲染主菜单、设置、选关、编队、战斗武器/骰子栏、操作窗与弹窗 2× 合图，确认图标与文字基线齐平、不碰按钮底边阴影、不与右侧标签撞字。
3. **契约静态核验**：
   - 全量贴图尺寸、硬 Alpha、`.meta` 8 项参数与原 GUID 零变更；
   - C# 中所有 `UiIcons` 键名均在 `Resources/UI/Icons/` 有对应 PNG；
   - 所有图标 `Image.raycastTarget = false`；不新增 `[RuntimeInitializeOnLoadMethod]`；保留 PlayMode 测试依赖的节点名、方块按钮等宽高与面板宽限契约。
4. **收尾清理**：作废的试跑抓帧与临时参考图及时清理，仅在对话中展示最终验收图（Markdown 图片 + 可点击链接）。
