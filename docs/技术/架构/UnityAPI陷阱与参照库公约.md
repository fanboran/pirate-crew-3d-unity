# Unity API 陷阱与参照库公约

> **这份文档是什么**：① 写 Unity 代码前必读的**本机 API 陷阱清单**（R1–R11，每条附本地核对命令与结论，
> 防照抄网上 Unity 6 / 旧版本教程踩坑）；② 参照库**借鉴与许可证公约**（只借鉴模式，不搬运代码）；
> ③ `external/` 工作台目录的**总登记与使用公约**。
> 核对环境：Unity 2022.3.62f1c1 + URP 14.0.12（本地 PackageCache）。
> 本地权威核对源：`F:\Unity\2022.3.62f1\Editor\Data\Managed\UnityEngine\*.xml`、
> `checkers-brawl\Library\PackageCache\com.unity.render-pipelines.universal@14.0.12\`。
> 所有结论以本机 DLL/XML/包源码核对为准，不凭教程记忆。

---

## 1. API 陷阱清单（R1–R11）

### R1. `Rigidbody.velocity`（2022.3）≠ `Rigidbody.linearVelocity`（Unity 6）

核对命令：

```bash
MG="F:/Unity/2022.3.62f1/Editor/Data/Managed/UnityEngine"
grep -oE '<member name="P:UnityEngine\.Rigidbody\.(velocity|linearVelocity)"' "$MG/UnityEngine.PhysicsModule.xml"
grep -c "linearVelocity" "$MG/UnityEngine.PhysicsModule.xml"
grep -c "linearVelocity" "$MG/UnityEngine.PhysicsModule.dll"
```

结论：XML 只命中 `P:UnityEngine.Rigidbody.velocity`（PhysicsModule.xml 第 4182 行），`linearVelocity` 计数 XML=0、DLL 二进制=0。**本工程 2022.3.62f1 必须写 `rb.velocity`；`linearVelocity` 只在 Unity 6+ 存在，照抄 Unity 6 教程会编译失败。**

附带同类改名陷阱（同样已核对）：
- `Rigidbody.drag`（2022.3，XML 存在 `P:UnityEngine.Rigidbody.drag`）↔ Unity 6 `linearDamping`。本地 `linearDamping` 只命中 `P:UnityEngine.ArticulationBody.linearDamping`（PhysicsModule.xml:127），**不是 Rigidbody 的成员**，不要混用。
- `Rigidbody.angularDrag` 同理 ↔ Unity 6 `angularDamping`；本地 `angularDamping` 只属 `ArticulationBody`（PhysicsModule.xml:22）。

### R2. `LineRenderer.SetVertexCount` 已过时 → 用 `positionCount` + `SetPositions`

核对命令：

```bash
MG="F:/Unity/2022.3.62f1/Editor/Data/Managed/UnityEngine"
grep -oE '<member name="[^"]*(positionCount|SetVertexCount|SetPositions)[^"]*"' "$MG/UnityEngine.CoreModule.xml" | sort -u
```

结论：本地同时存在 `P:UnityEngine.LineRenderer.positionCount`、`M:UnityEngine.LineRenderer.SetPositions(UnityEngine.Vector3[])` 与遗留的 `M:UnityEngine.LineRenderer.SetVertexCount(System.Int32)`。**本工程应写 `line.positionCount = n; line.SetPositions(arr);`**，避免过时 API 警告，也便于以后升级。

### R3. 2D 物理 API → 3D 物理 API

核对命令与结论：

```bash
MG="F:/Unity/2022.3.62f1/Editor/Data/Managed/UnityEngine"
grep -oE '<member name="P:UnityEngine\.Physics\.gravity"' "$MG/UnityEngine.PhysicsModule.xml" # 命中
grep -oE '<member name="M:UnityEngine\.Rigidbody\.AddForce\(UnityEngine\.Vector3,UnityEngine\.ForceMode\)"' "$MG/UnityEngine.PhysicsModule.xml" # 命中
grep -oE '<member name="F:UnityEngine\.ForceMode\.Impulse"' "$MG/UnityEngine.PhysicsModule.xml" # 命中
```

- 本工程 URP 3D + 内置 PhysX（AGENTS.md），**不能用 `Physics2D.gravity` / `Rigidbody2D` / `ForceMode2D` / `CircleCollider2D` / `Physics2D.OverlapPoint`**。
- 对照替换表：`Physics2D.gravity` → `Physics.gravity`；`Rigidbody2D.velocity` → `Rigidbody.velocity`；`Rigidbody2D.isKinematic` → `Rigidbody.isKinematic`；`ForceMode2D.Impulse` → `ForceMode.Impulse`；`Physics2D.OverlapPoint` → `Physics.Raycast` / `Physics.OverlapSphere`；`Vector2.Angle` → `Vector3.Angle`。
- `Rigidbody.AddForce(Vector3, ForceMode)` 与 `ForceMode.Impulse/Force/Acceleration/VelocityChange` 均已核对存在（PhysicsModule.xml）。

### R4. `Application.LoadLevel` 已过时 → 用 `SceneManager.LoadScene` 或本工程 `SceneLoader`

核对命令：

```bash
MG="F:/Unity/2022.3.62f1/Editor/Data/Managed/UnityEngine"
grep -oE '<member name="M:UnityEngine\.Application\.LoadLevel[^"]*"' "$MG/UnityEngine.CoreModule.xml" # 存在但过时
grep -oE '<member name="M:UnityEngine\.SceneManagement\.SceneManager\.LoadScene\([^"]*"' "$MG/UnityEngine.CoreModule.xml" # 存在
```

结论：**本工程禁止用 `Application.LoadLevel`，改用 `SceneManager.LoadScene` 或现有 `CheckersBrawl.Core.SceneLoader`（走 EventBus 场景频道），保持导航统一。**

### R5. URP 14 渲染特性 API：`cameraColorTargetHandle` / `Blitter.BlitCameraTexture` / `RTHandle`

核对命令：

```bash
PC="F:/VSCode/pirate-crew-3d-unity/checkers-brawl/Library/PackageCache"
URP="$PC/com.unity.render-pipelines.universal@14.0.12"; CORE="$PC/com.unity.render-pipelines.core@14.0.12"
grep -n "public RTHandle cameraColorTargetHandle" "$URP/Runtime/ScriptableRenderer.cs" # :417
grep -n "public RenderTargetIdentifier cameraColorTarget$" "$URP/Runtime/ScriptableRenderer.cs" # :398（旧）
grep -n "public static void BlitCameraTexture" "$CORE/Runtime/Utilities/Blitter.cs" # :377 带 Material 重载
grep -n "public static bool ReAllocateIfNeeded" "$URP/Runtime/RenderingUtils.cs" # :596
grep -n "public struct RenderingData" "$URP/Runtime/UniversalRenderPipelineCore.cs" # :84
grep -n "public class RTHandle" "$CORE/Runtime/Textures/RTHandle.cs" # :58
grep -n "public abstract partial class ScriptableRenderPass" "$URP/Runtime/Passes/ScriptableRenderPass.cs" # :173
```

结论：
- URP 14 的标准写法是 `cameraColorTargetHandle`、`RTHandle`、`Blitter.BlitCameraTexture(cmd, src, dst, material, pass)`、`RenderingUtils.ReAllocateIfNeeded`、`RenderPassEvent`、`EnqueuePass`，与本工程 URP 14.0.12 匹配。
- **不要用** `cameraColorTarget`（`ScriptableRenderer.cs:398`，旧 `RenderTargetIdentifier` 路径）和 Unity 6 的 RenderGraph API；也不要引用 URP 15+ 才有的 `UniversalRenderPipeline.RenderGraph` 写法。
- `Blitter.BlitCameraTexture` 带 Material 的重载在 core 包 `Blitter.cs:377`，`Blitter` 类在 `Blitter.cs` 内（`public static class Blitter`）。

### R6. 输入系统：本工程用 legacy `Input`（manifest 无 Input System 包）

核对命令：

```bash
grep -i "inputsystem" "F:/VSCode/pirate-crew-3d-unity/checkers-brawl/Packages/manifest.json" # 无输出
MG="F:/Unity/2022.3.62f1/Editor/Data/Managed/UnityEngine"
grep -oE '<member name="[PM]:UnityEngine\.Input\.(GetMouseButton|GetAxisRaw|GetKey|mouseScrollDelta|mousePosition)[^"]*"' "$MG/UnityEngine.InputLegacyModule.xml" | sort -u
```

结论：`Input` 位于 `UnityEngine.InputLegacyModule`，本机 XML 确认存在 `Input.GetMouseButton(int)`、`GetMouseButtonDown/Up`、`GetAxis(String)`、`GetAxisRaw(String)`、`GetKey(String/KeyCode)`、`Input.mousePosition`、`Input.mouseScrollDelta`。工程 manifest 无 `com.unity.inputsystem`，因此**用 `Input.*` 即可**；新 Input System 写法会引入新包依赖，不要照抄。

### R7. `Physics.Raycast` 与相机投影签名核对

核对命令：

```bash
MG="F:/Unity/2022.3.62f1/Editor/Data/Managed/UnityEngine"
grep -oE '<member name="M:UnityEngine\.Physics\.Raycast\([^"]*"' "$MG/UnityEngine.PhysicsModule.xml" | head
grep -oE '<member name="M:UnityEngine\.Camera\.(ScreenToWorldPoint|ScreenPointToRay|WorldToScreenPoint)\([^"]*"' "$MG/UnityEngine.CoreModule.xml" | sort -u
```

结论：存在 `Physics.Raycast(Ray, out RaycastHit, float, int, QueryTriggerInteraction)`、`Physics.Raycast(Vector3, Vector3, out RaycastHit, float, int, QueryTriggerInteraction)`；`Camera.ScreenToWorldPoint(Vector3)`、`Camera.ScreenPointToRay(Vector3)`、`Camera.WorldToScreenPoint(Vector3)` 均存在。选型脚本按这些签名写即可；`Physics.OverlapSphere` 亦可用于「选中附近单位」（未逐一列出，如使用再核对）。

### R8. URP `Shader.Find` 打包风险（经验项，非编译风险）

- 自实现屏幕空间描边 shader 时，`Shader.Find("Hidden/...")` 引用的 shader 必须在 `Always Included Shaders` 登记，否则构建后材质为 null。
- 全局屏幕空间描边**不支持 MSAA**；本工程 URP Asset 若开了 MSAA，需切 FXAA/SMAA。

### R9. URP 里「加一个 pass」不等于它会被执行：额外 pass 必须占独立 `LightMode`

- URP 14 的不透明前向 `DrawObjectsPass` 用固定 ShaderTagId 列表取 pass（`SRPDefaultUnlit` /
  `UniversalForward` / `UniversalForwardOnly`），而 `DrawRenderers` **每个 tag 槽位只取一个 pass**。
- 第二个 pass 若与本体 pass 同标 `UniversalForward`，会被**静默丢弃**：Console 一条报错都没有，
  材质、状态位、渲染器全部正常，画面就是没有那条效果。附加的 unlit pass 要标
  `SRPDefaultUnlit`（列表里的独立槽位）。
- 判据：给该 pass 一个"只画这个 pass"的调试档。本体消失而该 pass 的产物也不出现 ⇒ pass 从未执行；
  产物出现但被本体盖住 ⇒ 才是深度 / 遮挡问题。

### R10. 静态核对证明不了 include 自洽；深度 / 法线前提要点名

- 只 include `GlobalIllumination.hlsl` 时符号检索全绿，真实编译报
  `unrecognized identifier 'BRDFData'`——该文件自身不 include `BRDF.hlsl`，只对"调用者已引入 BRDF"
  的场景自洽。要用主光 + SH，照 URP 自带 Lit / SimpleLit 的做法 include `Lighting.hlsl`。
- `ComputeScreenPos` 在 core 包的 `ShaderLibrary/` 下不存在；屏幕 UV 手算 `clip.xy / clip.w`。
- 走"深度 + 法线"边缘检测路线的前提是 URP Asset 的 Depth Texture 打开（本仓的描边走深度法线
  预渲染，见渲染管线 §5）；前提不成立时采到的是死色。
- 无渲染路径的环境只能做静态核对：**shader 改动必须进有图形界面的编辑器真实编译并看 Console**
  （`-nographics` 不编译 shader），"符号都在"不等于"能编译"。

### R11. 截图与编辑器暂停（自动化采集的两条硬约束）

- `ScreenCapture.CaptureScreenshot` 是**异步**的：在当前帧末尾取像素。请求截图后立刻复位调试档 /
  材质，拍到的是复位后的画面；复位要留到下一帧。
- 编辑器暂停时 `Time.frameCount` 不推进，等帧的采集逻辑会挂死；采集入口必须检测暂停并明确报错退出。

---

## 2. 参照库借鉴与许可证公约

本项目策略（AGENTS.md 要求）：**只借鉴模式，不搬运代码**。已落盘参照库的许可**不统一**，不能一概而论：
多数是 MIT；`fluid-ref/HPWater` 是 MPL-2.0；`aseprite-ref` 根目录是 `EULA.txt`（Aseprite 终端用户许可，
非开源许可）；另有几个目录读不到许可文件。逐目录的许可以 §3.2 登记表为准；新克隆参照库先读它自带的
许可文件再登记，读不到就写「许可未核」，不按上游同类项目推断。

### 2.1 允许的「借鉴模式」（安全）

- 架构与职责划分：状态机三段式、CameraTarget 中转、输入提供者接口、事件驱动解耦。
- 公式与数值：初速比例、抛物线采样、预测线段数、屏幕边缘平移速度——数学与玩法常识。
- 参数与阈值：拖拽最大距离、静止判定超时、速度随缩放的线性关系。
- 算法思路：深度+法线双阈值 Roberts Cross 描边、LayerMask 过滤、`Mathf.Clamp` 边界、`Vector3.Lerp` 目标锁定。
- 用文字/表格描述实现，再用自己的命名与结构重写。

### 2.2 构成「代码复制」（禁止）

- 整段拷贝任何 `.cs` 文件或大段方法体（即使 MIT 允许，也违反本项目方针）。
- 拷贝 ShaderGraph 资产——资产复制且带编辑器 GUID 依赖，不能直接移植；如需描边，自己写 HLSL/SG。
- 拷贝参照库内嵌的第三方插件（如 Demigiant DOTween）——其许可与外层仓库不同，严禁搬运；本工程也不引入 DOTween。
- 拷贝参照库的场景/Prefab/动画/贴图等二进制或 YAML 资产。
- 将参照库目录放进入库路径：`external/` 已 gitignore，参照库不入库；如需引用，只在文档里写路径与模式。

### 2.3 其它

- 无 LICENSE 文件的仓库（如 `Unity-Technologies/UniversalRenderingExamples`）不 clone、不引用。
- 所有参照库保持原样放在 `external/`（gitignored），不入库、不修改。

---

## 3. external/ 目录总登记与使用公约

> 本节登记 `external/` 的定位、现存内容与使用公约（公约已确认执行，并已同步回写 AGENTS.md：
> 无头验证台副本路径、跑测产物路径、顶层目录结构注释、参照库登记要求）。

### 3.1 定位与边界

`external/` 是 gitignore 的工作台目录，按定位只应存放四类内容：**参照库与调研素材、无头验证台母本、
逆向材料、Blender 建模源文件**。不许跑测产物（日志、test-results）堆积；出包产物是唯一登记在案的
例外（`external/build/`）——见 3.3。

### 3.2 现存登记

「许可」一栏写的是本地实际读到的许可文件（规则见 §2）。

| 路径 | 内容 | 许可 | 上游 / 说明 |
| --- | --- | --- | --- |
| `core-reference/eventbus-adammyhre` | Unity-Event-Bus | MIT（`LICENSE`） | <https://github.com/adammyhre/Unity-Event-Bus>（M1 EventBus 参照） |
| `core-reference/savesystem-shapedbyrain` | save-load-system | MIT（`LICENSE.md`） | <https://github.com/shapedbyrainstudios/save-load-system>（M1 存档参照） |
| `core-reference/sceneloader-mygamedevtools` | scene-loader | MIT（`LICENSE`） | <https://github.com/mygamedevtools/scene-loader>（M1 场景流转参照） |
| `core-reference/scenetransition-lightgive` | TransitionManager | MIT（`LICENSE`） | <https://github.com/LightGive/TransitionManager>（M1 场景切换参照） |
| `m2-combat-reference/angry-birds-slingshot` | 弹弓状态机+预测线 | MIT（`LICENSE.md`） | <https://github.com/dgkanatsios/AngryBirdsStyleGame> |
| `m2-combat-reference/trajectory-dots` | 点阵抛物线轨迹 | 无许可文件，许可未核 | <https://github.com/herbou/Tuto_DrawTrajectory> |
| `m2-combat-reference/urp-outlines` | URP 屏幕空间描边 | MIT（`LICENSE`） | <https://github.com/Robinseibold/Unity-URP-Outlines> |
| `m2-combat-reference/rts-camera-cinemachine` | RTS 相机（Cinemachine） | MIT（`LICENSE`） | <https://github.com/Nickk888SAMP/RTSCameraController-Cinemachine>（sparse checkout：Assets/Packages/ProjectSettings） |
| `comm-reference/`（预留） | 模块间通信调研参照：MessagePipe / R3 / VContainer / Zenject（+官方 SO 通道 PaddleGameSO） | — | **URL 研读、未落盘**（目录为空）；对照结论与定案见 [架构总览 §5.6](架构总览.md)；代理恢复后 `--depth 1` 补克隆 |
| `fluid-ref/FLIP` | Unity_FLIP_Fluid_Simulation | MIT（`LICENSE`） | <https://github.com/lamp-cap/Unity_FLIP_Fluid_Simulation>（水体参照） |
| `fluid-ref/HPWater` | HPWater | **MPL-2.0**（`LICENSE`） | <https://github.com/AshenOneArt/HPWater>（水体参照） |
| `ref/HPWater` | HPWater 的另一份克隆 | **MPL-2.0**（`LICENSE`） | 现无入库文件引用 |
| `ref/unity-isometric-pixel-pipeline` | Unity Isometric Pixel Art Pipeline（Unity 6 URP；PostLine 线的参照库） | MIT（`LICENSE`） | <https://github.com/bababuyyy/unity-isometric-pixel-pipeline>；[渲染管线](../渲染/管线/渲染管线.md)的蓝本 |
| `bababuyyy-isometric-pixel` | 同一仓库的另一份克隆 | MIT（`LICENSE`） | 现无入库文件引用 |
| `sloane-urp` | SloanePixelartRenderPipeline（URP 像素画渲染管线） | MIT（`LICENSE`） | <https://github.com/SL0ANE/SloanePixelartRenderPipeline>；`PixelMetal.shader` 的机制参照 |
| `beach-sandbox` | BeachSandbox：浅水与侵蚀沙在 GPU 上双向耦合（Godot 4） | MIT（`LICENSE`） | <https://github.com/kanaworksai-hue/beach-sandbox>；现无入库文件引用 |
| `reference/steam-capsules/` | Steam 商店胶囊图参照（从商店页面提取的官方胶囊图） | 无许可文件，许可未核 | [海报流水线](../渲染/海报流水线.md)的参照 |
| `rarepaper-whpu` | 像素渲染参照工程存档（按文件夹分场景） | 无许可文件，许可未核 | [3D像素渲染视频整合](../渲染/调研/3D像素渲染视频整合.md) 的 v4 参照 |
| `aseprite-ref` | Aseprite 源码：UI 观感权威（dark 主题、widgets 声明、en.ini） | `EULA.txt`（终端用户许可，非开源许可） | <https://github.com/aseprite/aseprite>；入库的 `theme.xml` / `sheet.png` 另按 `Assets/Art/Sprites/UI/Aseprite/LICENSE.txt` 登记 |
| `pixel-render-ref` | 3D 像素风渲染视频的下载件、转写、抽帧、字幕 | 无许可文件，许可未核 | 清单见该目录 `MANIFEST.md`；结论在 [3D像素渲染视频整合](../渲染/调研/3D像素渲染视频整合.md) |
| `shadertoy` | Shadertoy 存档与分级页 | 无许可文件，许可未核 | 分级见 [Shadertoy分级特征](../渲染/调研/Shadertoy分级特征.md) |
| `crystal-ref` | 宝石参考帧、转写与模型 | 无许可文件，许可未核 | `PixelCrystal.shader` / `CrystalIslandAssetBaker` 与 `tools/blender/scene/crystal/` 的参照 |
| `terraria-ref` | Terraria 界面贴图参照 | 无许可文件，许可未核 | 见 [UI 像素参照](../../images/ui-pixel-ref/README.md) |
| `font-ref` | 字体源（Fusion Pixel Font 等） | `OFL.txt` 只点名 Fusion Pixel Font；同目录 `zpix.ttf` 的许可未核 | 现无入库文件引用 |
| `fonts/ark-pixel/` | Ark Pixel 字体压缩包（10px / 12px 比例版） | 无许可文件，许可未核 | 现无入库文件引用 |
| `godot/` | Godot 4.7.2 可执行文件 | 无许可文件，许可未核 | 运行 Godot 参照工程用 |
| `swf-decompile/` + `tools/` | game.swf、levels_all.json、ffdec 反编译器 | 无许可文件，许可未核 | Flash 原版逆向材料与工具链，逆向文档的原始依据 |
| `sandcastle-ref` | 《Sandcastle》发行包逆向材料：解包、反编译产物、复现脚本、复测报告 | 无许可文件，许可未核 | 见 [Sandcastle水体逆向](../渲染/调研/Sandcastle水体逆向.md)、[实验水体](../渲染/管线/实验水体.md) |
| `xnb-export` | XNB 导出工具与导出物 | 无许可文件，许可未核 | 现无入库文件引用 |
| `harness/` | 无头验证台母本 | 自产 | 用法见 `external/harness/README.md` |
| `*-work/`（blender-pilot / icon / scene-kit / islands / cloudsea / worldkit 等） | .blend 源 | 自产 | `tools/blender/` 管线的模型源文件；FBX 成品入 `Assets/Art/Models/SceneKit/` |

新 clone 参照库的可复现命令模板（`--depth 1`；大文件仓库用 blobless + sparse）：

```bash
BASE=F:/VSCode/pirate-crew-3d-unity/external/<登记目录>
git clone --depth 1 https://github.com/<org>/<repo>.git "$BASE/<名字>"
```

### 3.3 使用公约

1. `external/` 只收 3.2 所列类别；跑测产物（日志、test-results、调试截图工作副本）不进本目录。
   **唯一例外是出包产物**：构建入口默认输出到 `<仓库根>/external/build/<版本>/win64`
   （落点与 `-buildOutput` 见[构建与发布手册](../../项目/构建与发布手册.md)）；CI 的输出目录是仓库根的
   `build/`，与它互不干扰；
2. harness 副本与门禁日志一律写系统临时目录（如 `$TEMP/pc3d-harness-<域>/`），任务线收尾即删；AGENTS.md「无头验证台」的副本路径惯例已同步为临时目录；
3. 判图/管线小脚本用完转移到对应 `tools/` 子目录或删除，不在 `external/` 根堆积。
