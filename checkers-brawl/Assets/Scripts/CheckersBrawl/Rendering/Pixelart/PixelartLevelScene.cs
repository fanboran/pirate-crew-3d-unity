using UnityEngine;

namespace CheckersBrawl.Rendering.Pixelart
{
    /// <summary>
    /// **像素化路径"真实内容"试点场景**的取景口径（唯一来源）。
    ///
    /// 【编号分两段，各有用途】
    /// <list type="bullet">
    ///   <item><b>1–99 可玩关卡试点</b>（<see cref="Kind.Playable"/>）：号 = 关卡号，
    ///         `-pixelartLevel N` 与选关说的是同一个号。现役一行：1 云端漫步；
    ///         新关上线就在这一段按关卡号补行。</item>
    ///   <item><b>201–299 美术试点 / 历史实验</b>（<see cref="Kind.ArtPilot"/>）：不参与可玩关卡，
    ///         只回答"这套观感用在这座场地上是什么样"。现役两行：290 机械标准件示范、291 机械机关展示场。</item>
    /// </list>
    ///
    /// 【为什么两段必须分开】可玩关卡的号随新关增长（3、4、5…），而美术试点是同一座场地的
    /// 多条美术路线、本身不是关卡。共用一个号空间会撞号：试点行被当成"第 N 关"，
    /// 装配器也会拿它去读并不存在的关卡资产。分开后两段各自演进，互不影响。
    /// 新增行一律归入上面某一段，不新开号段。
    ///
    /// 【这一族场景在回答什么】<see cref="PixelartPilotScene"/>（图元几何）证明的是"机制对不对"；
    /// 这一族换成**真实关卡内容**，回答的是"这套观感用在真关卡上是什么样"，
    /// 同时给 README 的宣传图提供"同一套口径"的成图。
    ///
    /// 【内容从哪来（不许自己编）】各行的装配器读**它那一侧的权威数据**，本表只管取景：
    /// <list type="bullet">
    ///   <item>可玩行（`PixelartLevelPilotSetup`）：关卡资产的烘焙摆位（`ShowcaseLevels.BakedPlacements`，
    ///         与主战斗场景 `RuntimeSceneArt` 同一张表）与出生表（`units`），单位落地由平台模型射线确定。</item>
    ///   <item>美术试点行（290/291 机械两场）：由该行自己的装配器直接摆内容，不读关卡摆位表。</item>
    /// </list>
    ///
    /// 【构图中心：位置由坐标系的来源决定】
    /// <list type="bullet">
    ///   <item>关卡：本工程的格 → 世界换算（`LevelGeometry.TileToWorld`，1 格 = 2 m）
    ///         把 20×15 格的竞技场映射到世界 [0,40]×[0,30]，场心 = (20, ·, 15)。</item>
    /// </list>
    ///
    /// 【取景只有一档】全项目唯一像素画面 = 960×540 画布 × 1/36 米 = 可见 15 米。
    /// 宽/中/近三档取景已删除（它们靠改每像素米数改可见范围，与"每艺术像素恒定"冲突）；
    /// 出图放大改为在 2× 画面上裁切。装配时仍用内容实测包围盒核对构图中心。
    ///
    /// 【俯角/方位沿用 <see cref="PixelartPilotScene"/>】那是同一份定义
    /// （30° = 规则像素阶梯：横移 2 像素 / 下降 1 像素）。机位距离见 <see cref="CameraDistanceFor"/>。
    /// 两处各写一份必然漂。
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

            /// <summary>
            /// 本关方位角（度）。**0 = 未覆盖，兜底用全局默认 45°**（<see cref="PixelartPilotScene.AzimuthDegrees"/>，
            /// 对称菱形）——现役取景表全部不传此参数，行为逐字节不变；要偏转某一关的构图
            /// （比如把角色转到侧面剪影看描边），在这一行补上末位参数即可，装配器与出图脚本
            /// 同一份数据（<see cref="PixelartLevelScene.AzimuthFor"/>），不会两边各写一份。
            /// </summary>
            public readonly float AzimuthDegrees;

            public View(int levelNumber, string sceneName, Kind kind, Vector3 target,
                float azimuthDegrees = 0f)
            {
                LevelNumber = levelNumber;
                Kind = kind;
                SceneName = sceneName;
                Target = target;
                AzimuthDegrees = azimuthDegrees;
            }

            /// <summary>出图档位前缀（`pl1-wide` / `pl201-mid`…；判据脚本按它认关卡）。</summary>
            public string ShotPrefix => "pl" + LevelNumber;
        }

        /// <summary>
        /// 全部取景行（可玩段 1；美术试点段 290/291 机械两场）。
        ///
        /// 【关卡竖直取值的来路】云顶中位高 4.5（`CloudFieldSpec.HeroTopY`）。
        /// 取"略高于台面的眼位"而不是台面本身，免得构图上把场地压在画面下缘。
        ///
        ///
        /// 【宽/中/近的推导见类头；表里的数就是规则的唯一落点，装配器与出图脚本都不自己算取景。】
        /// </summary>
        static readonly View[] _views =
        {
            // ---------------- 可玩关卡试点（号 = 关卡号）----------------
            new View(1, "PixelartCloud", Kind.Playable, new Vector3(20f, 4.5f, 15f)),
            new View(5, "PixelartSunfall", Kind.Playable, new Vector3(32f, 3.35f, 32f)),
            new View(6, "PixelartPolarOrrery", Kind.Playable, new Vector3(46f, 6f, 37f)),
            new View(7, "PixelartSwitchyard", Kind.Playable, new Vector3(32f, 4.5f, 32f)),
            new View(8, "PixelartInkPass", Kind.Playable, new Vector3(40f, 12.1f, 40f)),
            new View(9, "PixelartFlywheel", Kind.Playable, new Vector3(34f, 3.8f, 34f)),
            new View(11, "PixelartSandRift", Kind.Playable, new Vector3(44f, 9f, 44f)),

            // ---------------- 美术试点 / 历史实验（号段 201–299）----------------
            // 机械视觉语言样板场（独立场地，不参与可玩关卡）：机位 = 游戏相机
            // （rig 按 1/36 m 自动推导，可见 15 m），方位 135°。
            new View(290, "PixelartMechDemo", Kind.ArtPilot, new Vector3(0f, 2.5f, 0f), 135f),
            new View(291, "PixelartMechAnim", Kind.ArtPilot, new Vector3(0.4f, 2.0f, -0.8f), 135f),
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

        /// <summary>
        /// 机位到构图中心的距离（米）：取 <see cref="PixelartPilotScene.CameraDistance"/>（60）。
        /// 正交下距离只影响裁剪；60 m 已罩住现役样板关（40×30），且与试点场景同一份常量。
        /// </summary>
        public static float CameraDistanceFor(View view)
        {
            return PixelartPilotScene.CameraDistance;
        }
    }
}
