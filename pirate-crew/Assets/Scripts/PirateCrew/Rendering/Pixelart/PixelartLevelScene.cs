using UnityEngine;

namespace PirateCrew.Rendering.Pixelart
{
    /// <summary>
    /// **像素化路径"真实内容"试点场景**的取景口径（唯一来源）。
    ///
    /// 【编号分两段，各有用途】
    /// <list type="bullet">
    ///   <item><b>1–99 可玩关卡试点</b>（<see cref="Kind.Playable"/>）：号 = 关卡号，
    ///         `-pixelartLevel N` 与选关说的是同一个号。现役两行：1 云端漫步、2 天空之岛；
    ///         新关上线就在这一段按关卡号补行。</item>
    ///   <item><b>201–299 美术试点 / 历史实验</b>（<see cref="Kind.ArtPilot"/>）：不参与可玩关卡，
    ///         只回答"这套观感用在这座场地上是什么样"。现役三行：201 化工厂单文件版、
    ///         202 六件并行版、203 两关合并版。</item>
    /// </list>
    ///
    /// 【为什么两段必须分开】可玩关卡的号随新关增长（3、4、5…），而美术试点是同一座场地的
    /// 多条美术路线、本身不是关卡。共用一个号空间会撞号：试点行被当成"第 N 关"，
    /// 装配器也会拿它去读并不存在的关卡资产。分开后两段各自演进，互不影响。
    /// 旧世界图 101–108 已随 WorldMap 双轨退役删除（重做口径见 docs/项目/待办/地图重做.md）；
    /// 新增行一律归入上面某一段，不新开号段。
    ///
    /// 【这一族场景在回答什么】<see cref="PixelartPilotScene"/>（图元几何）证明的是"机制对不对"；
    /// 这一族换成**真实关卡内容**，回答的是"这套观感用在真关卡上是什么样"，
    /// 同时给 README 的宣传图提供"同一套口径"的成图。
    ///
    /// 【内容从哪来（不许自己编）】各行的装配器读**它那一侧的权威数据**，本表只管取景：
    /// <list type="bullet">
    ///   <item>可玩行（`PixelartLevelPilotSetup`）：关卡资产的烘焙摆位（`ShowcaseLevels.BakedPlacements`，
    ///         与主战斗场景 `RuntimeSceneArt` 同一张表）、出生表与逻辑高度场
    ///         （`units` + `HeightfieldGrid.SurfaceWorldY`）；第 2 关的空岛按 `FloatingIslandShowcaseMenu.Place`
    ///         同一入口合成，摆位沿用 <c>PlaceIntoBattleCenter</c> 的 (20, 13.3, 15)。</item>
    ///   <item>美术试点行：各自的装配器直接摆 Blender 总装件（`PixelartChemPlant*Setup`），
    ///         不读关卡摆位表。</item>
    /// </list>
    ///
    /// 【构图中心：位置由坐标系的来源决定】
    /// <list type="bullet">
    ///   <item>关卡：本工程的格 → 世界换算（`LevelGeometry.TileToWorld`，1 格 = 2 世界单位）
    ///         把 20×15 格的竞技场映射到世界 [0,40]×[0,30]，场心 = (20, ·, 15)。共用这一条，
    ///         差别只在**看多高**（每关内容的高度不同，见下表）。</item>
    /// </list>
    ///
    /// 【三档取景的规则】一个艺术像素的世界尺寸 = 可见高度 × 档位 ÷ 1080
    /// （= 可见高度 ÷ 参考画布高；换算式见 <see cref="WorldPerPixel"/>），可见高度是"美术锚"、
    /// 与档位/分辨率解耦（口径同 `PixelartPilotScene`）：
    /// <list type="bullet">
    ///   <item><b>wide / mid / close = 32 / 14 / 7 m（不随跨度缩放）</b>：
    ///         **人物大小才是锚**——同一档在不同关卡里角色必须一样大，否则"横向比观感"这件事本身不成立
    ///         （实测踩过：把 mid 绑成 0.35×跨度时，280 m 的地图里角色只有 150 m 地图里的一半大）。
    ///         32 m 是"一处台面群落 + 若干单位"的取景，与 README 成图同尺度、可直接对比；
    ///         mid 取 **13.7 m**（创始人 2026-09-30 定值，原 14 m；再往前 2026-09-22 从 16 m 收紧）——
    ///         纯出图构图档（游戏内已收口为恒定基准档 16 = 可见 32 m、无滚轮缩放，
    ///         出图与游戏内不再逐档对齐，wide 档与游戏内取景同尺）。</item>
    /// </list>
    ///
    /// 【这三个数不许各自漂】装配时用内容的实测包围盒
    /// 核对"镜头确实对着内容"，对不上就报错。
    ///
    /// 【俯角/方位沿用 <see cref="PixelartPilotScene"/>】那是同一份定义
    /// （30° = 规则像素阶梯：横移 2 像素 / 下降 1 像素）。机位距离见 <see cref="CameraDistanceFor"/>。
    /// 两处各写一份的坑本仓踩过。
    /// </summary>
    public static class PixelartLevelScene
    {
        /// <summary>取景行的用途——决定它归哪段编号、被哪条装配链消费。</summary>
        public enum Kind
        {
            /// <summary>可玩关卡试点（号 = 关卡号，落在 1–99）。</summary>
            Playable = 0,

            /// <summary>美术试点 / 历史实验（落在 201–299，不参与可玩关卡）。</summary>
            ArtPilot = 1,
        }

        /// <summary>可玩关卡试点的号段下界（含）：号 = 关卡号。</summary>
        public const int PlayableMinLevel = 1;

        /// <summary>可玩关卡试点的号段上界（含）：99 与 201 之间留空，新关顺序增长不会撞上美术试点。</summary>
        public const int PlayableMaxLevel = 99;

        /// <summary>美术试点 / 历史实验的号段下界（含）。</summary>
        public const int ArtPilotMinLevel = 201;

        /// <summary>美术试点 / 历史实验的号段上界（含）。</summary>
        public const int ArtPilotMaxLevel = 299;

        /// <summary>一个关卡试点的取景口径（纯数据；装配器与出图脚本共用同一份）。</summary>
        public readonly struct View
        {
            public readonly int LevelNumber;

            /// <summary>用途（可玩关卡 / 美术试点）；号段由它决定。</summary>
            public readonly Kind Kind;

            /// <summary>场景名（Build Settings 里的名字，也是装配器保存的资产名）。</summary>
            public readonly string SceneName;

            /// <summary>构图中心（世界坐标）。XZ 恒 = 场心：关卡 = 竞技场心 (20, ·, 15)；
            /// Y 是"看多高"，与内容高度同档（见下表）。</summary>
            public readonly Vector3 Target;

            /// <summary>宽机位可见高度（米）——"一处台面群落 + 若干单位"（各行统一 32，不随跨度缩放）。</summary>
            public readonly float WideVisibleMeters;

            /// <summary>中机位可见高度（米）——台面近距离（各行统一 13.7，推导见类头）。</summary>
            public readonly float MidVisibleMeters;

            /// <summary>近机位可见高度（米）——单位与边缘细节（各行统一 7）。</summary>
            public readonly float CloseVisibleMeters;

            /// <summary>
            /// 本关方位角（度）。**0 = 未覆盖，兜底用全局默认 45°**（<see cref="PixelartPilotScene.AzimuthDegrees"/>，
            /// 对称菱形）——现役取景表全部不传此参数，行为逐字节不变；要偏转某一关的构图
            /// （比如把角色转到侧面剪影看描边），在这一行补上末位参数即可，装配器与出图脚本
            /// 同一份数据（<see cref="PixelartLevelScene.AzimuthFor"/>），不会两边各写一份。
            /// </summary>
            public readonly float AzimuthDegrees;

            public View(int levelNumber, string sceneName, Kind kind, Vector3 target,
                float wide, float mid, float close, float azimuthDegrees = 0f)
            {
                LevelNumber = levelNumber;
                Kind = kind;
                SceneName = sceneName;
                Target = target;
                WideVisibleMeters = wide;
                MidVisibleMeters = mid;
                CloseVisibleMeters = close;
                AzimuthDegrees = azimuthDegrees;
            }

            /// <summary>出图档位前缀（`pl1-wide` / `pl201-mid`…；判据脚本按它认关卡）。</summary>
            public string ShotPrefix => "pl" + LevelNumber;
        }

        /// <summary>
        /// 全部取景行（先可玩段 1/2，再美术试点 201–203）。
        ///
        /// 【关卡竖直取值的来路】云顶中位高 4.5（`CloudFieldSpec.HeroTopY`）/ 空岛草皮面 ≈ 13.3
        /// （`PlaceIntoBattleCenter` 的根高，与关卡 2 高度场 28 块 × 0.5 = 14.0 同档）。
        /// 取"略高于台面的眼位"而不是台面本身，免得构图上把场地压在画面下缘。
        ///
        ///
        /// 【宽/中/近的推导见类头；表里的数就是规则的唯一落点，装配器与出图脚本都不自己算取景。】
        /// </summary>
        static readonly View[] _views =
        {
            // ---------------- 可玩关卡试点（号 = 关卡号）----------------
            new View(1, "PixelartCloud", Kind.Playable, new Vector3(20f, 4.5f, 15f), 32f, 13.7f, 7f),
            new View(2, "PixelartSkyIsland", Kind.Playable, new Vector3(20f, 12.5f, 15f), 30f, 13.7f, 7f),

            // ---------------- 美术试点 / 历史实验（201–299）----------------
            // 201 化工厂 · 单文件版（**提案/待定**）：内容来自 Blender 手作总装件
            // `Assets/Art/Models/WorldKit/ChemPlant/ChemPlant_Level.fbx`（装配器
            // `PixelartChemPlantSetup`），这一行只服务"这套观感用在这座场地上的实机成图"，
            // 与可玩关卡数据（`chem_plant.asset`）是两条线（见
            // `docs/设计/关卡/03-废弃化工厂.md`）。总装件原点 = 场地中心 ⇒ 场心 = 世界原点。
            // 竖直 6 的来路：场地地坪 0、最高件（烟囱 26.5 / 冷却塔 22.5）拉高剪影，
            // 质量重心在 0–15 m 之间，取 6 = "场地中低部 + 略高于人眼"，与关卡取眼位同一个读法。
            new View(201, "PixelartChemPlant", Kind.ArtPilot, new Vector3(0f, 6f, 0f), 32f, 13.7f, 7f),
            // 202 化工厂 · 六件并行版（**提案/待定**）：内容来自 Blender 六件并行分件式 kit
            // （`tools/blender/scene/chemplant/`）的总装件 `Assets/Art/Models/SceneKit/ChemPlant.fbx`
            // （装配器 `PixelartChemPlantTeamSetup`）——这一行只服务
            // 「这套观感用在这座 56×40 m 场地上的实机成图」。总装件原点 = 场地中心 ⇒ 场心 = 世界原点；
            // 竖直 6 的读法与 201 号相同（地坪 0、最高件（烟囱）26 m，取 6 = 场地中低部 + 略高于人眼）。
            new View(202, "PixelartChemPlantTeam", Kind.ArtPilot, new Vector3(0f, 6f, 0f), 32f, 13.7f, 7f),
            // 203 化工厂 · 两关合并版：像素试点（装配器 `PixelartChemPlantMergedSetup`）：
            // 内容 = `SceneKit/ChemPlantMerged.fbx`（96×68 m 可玩区 + 起伏田野/树线/远景厂区，
            // 总范围约 412×346 m；奶油大板/圆形苔藓花园/多瓣圆冠植被/干净双坡厂房）。
            // 取景沿用"人物大小锚"三档（宽 32 / 中 13.7 / 近 7 m）——只看场心局部，
            // 全景以 Blender 图集为准（`docs/images/chemplant-merged/`）。
            new View(203, "PixelartChemPlantMerged", Kind.ArtPilot, new Vector3(0f, 6f, 0f), 32f, 13.7f, 7f),

        };

        /// <summary>只含可玩关卡行的取景表（由 <see cref="_views"/> 按用途过滤，顺序与 <see cref="All"/> 一致）。</summary>
        static readonly View[] _playable = FilterPlayable();

        /// <summary>全部取景行（装配器、出图入口与 Build Settings 登记共用）。</summary>
        public static View[] All => (View[])_views.Clone();

        /// <summary>只含可玩关卡行的取景表（装配器与 Build 名单只认这一段）。</summary>
        public static View[] Playable => (View[])_playable.Clone();

        static View[] FilterPlayable()
        {
            int count = 0;
            for (int i = 0; i < _views.Length; i++)
            {
                if (_views[i].Kind == Kind.Playable)
                    count++;
            }

            var playable = new View[count];
            int at = 0;
            for (int i = 0; i < _views.Length; i++)
            {
                if (_views[i].Kind == Kind.Playable)
                    playable[at++] = _views[i];
            }

            return playable;
        }

        /// <summary>按关卡号取口径（可玩段与美术试点段都可查）；未知号返回 false（不静默兜底到别的关）。</summary>
        public static bool TryGet(int levelNumber, out View view)
        {
            for (int i = 0; i < _views.Length; i++)
            {
                if (_views[i].LevelNumber == levelNumber)
                {
                    view = _views[i];
                    return true;
                }
            }

            view = default;
            return false;
        }

        /// <summary>按关卡号只在可玩段取口径；美术试点号或未知号返回 false。</summary>
        public static bool TryGetPlayable(int levelNumber, out View view)
        {
            for (int i = 0; i < _playable.Length; i++)
            {
                if (_playable[i].LevelNumber == levelNumber)
                {
                    view = _playable[i];
                    return true;
                }
            }

            view = default;
            return false;
        }

        /// <summary>
        /// 本关机位方位角：关卡行覆盖了就用关卡值，没覆盖兜底全局默认（45° 对称菱形）。
        /// **装配器与出图脚本都走这里**，方位角才不会两边各写一份（那坑本仓踩过）。
        /// </summary>
        public static float AzimuthFor(View view)
        {
            return view.AzimuthDegrees > 0f ? view.AzimuthDegrees : PixelartPilotScene.AzimuthDegrees;
        }

        /// <summary>把"可见多少米高"换算成一个艺术像素的世界尺寸（米）。口径与试点场景同源。</summary>
        public static float WorldPerPixel(float visibleMeters)
        {
            return PixelartPilotScene.WorldPerPixel(visibleMeters);
        }

        /// <summary>
        /// 机位到构图中心的距离（米）。
        ///
        /// 【为什么不能一律用基准 60】正交相机的近平面会切掉"比相机更靠近观察者"的内容：
        /// 机位距离必须大于**内容沿视线方向的半跨度**，否则近侧那半张图落在相机背后被裁掉
        /// （宽机位最明显：画面里"下半张地图整片消失"，且不报错）。
        /// 30° 俯角 / 45° 方位下它的半对角沿视线只投 0.71·span（= 0.71 × wide），
        /// 而 60 m 的基准只够罩住关卡（40×30，半跨度 28 m）。
        ///
        /// 【规则】取 1.1 × 宽机位可见高度：1.1·span &gt; 0.71·span，近角在相机前还有 ~39% 余量。
        /// 关卡算出来 33–35 m &lt; 基准 60 m，取值不变 ⇒ <b>两关老场景逐字节不变</b>。
        /// 装配器与出图脚本共用本函数，机位距离才不会两边各写一份。
        /// </summary>
        public static float CameraDistanceFor(View view)
        {
            return Mathf.Max(PixelartPilotScene.CameraDistance, view.WideVisibleMeters * 1.1f);
        }
    }
}
