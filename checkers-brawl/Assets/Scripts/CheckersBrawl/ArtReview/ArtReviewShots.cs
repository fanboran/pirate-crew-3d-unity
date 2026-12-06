using System.Collections.Generic;
using UnityEngine;

// 共享机位表放在运行时程序集（CheckersBrawl.Gameplay）的 CheckersBrawl.ArtReview 命名空间：
// 编辑器侧 ArtReviewCapture 与播放器侧 PlayerArtCapture 都引用这份表。
// Assets/Editor/ArtReviewShots.cs 只保留指向本文件的入口注释。
namespace CheckersBrawl.ArtReview
{
    /// <summary>评审机位的"对焦点"。</summary>
    public enum ArtReviewPivot
    {
        /// <summary>竞技场中心（由场景里的 Ground/Water 包围盒推算，不写死坐标）。</summary>
        ArenaCenter = 0,

        /// <summary>当前选中角色（取 CurrentTeam.SelectedCharacter，回退 FirstAlive，再回退首个角色）。</summary>
        SelectedUnit = 1,

        /// <summary>世界原点。备用。</summary>
        WorldOrigin = 2,
    }

    /// <summary>
    /// 单个美术评审机位的预设。
    ///
    /// 【坐标系约定】与工程一致：XZ 是水平竞技场、+Y 向上、地面顶面 y=0。
    /// <see cref="Offset"/> 是**相对对焦点**的相机位移；朝向默认 LookAt 对焦点
    /// （<see cref="LookAtPivot"/> = true），需要固定朝向时改为 false 并用 <see cref="Euler"/>。
    /// </summary>
    public sealed class ArtReviewShot
    {
        /// <summary>文件名用短 slug（英文，避免非 ASCII 路径写盘问题）。</summary>
        public string Slug;

        /// <summary>中文含义，写进日志与产物清单。</summary>
        public string Label;

        /// <summary>对焦点。</summary>
        public ArtReviewPivot Pivot = ArtReviewPivot.ArenaCenter;

        /// <summary>相机相对对焦点的位移（世界单位）。</summary>
        public Vector3 Offset;

        /// <summary>看向对焦点时额外抬高/偏移的瞄准点（如角色特写瞄准胸口）。</summary>
        public Vector3 LookAtOffset;

        /// <summary>true = 朝向对焦点；false = 使用 <see cref="Euler"/>。</summary>
        public bool LookAtPivot = true;

        /// <summary><see cref="LookAtPivot"/> = false 时使用的欧拉角。</summary>
        public Vector3 Euler;

        /// <summary>相机视场角（度）。</summary>
        public float Fov = 60f;

        /// <summary>true = 出图时显示 HUD（BattleCanvas）；false = 隐藏，只留场景。</summary>
        public bool ShowHud;

        /// <summary>
        /// true = 瞄准"两队出生区中点"：播放器按实际已生成单位动态算；
        /// 编辑器静态清单用 <see cref="LookAtOffset"/> 作为等价兜底。
        /// </summary>
        public bool AimAtTeamSpawnMidpoint;

        /// <summary>true = 只在 PlayMode 有效（如需要已生成单位的特写）。</summary>
        public bool RequiresPlayMode;

        /// <summary>false = 本轮跳过（预留给后补/易崩的机位）。</summary>
        public bool Enabled = true;

        /// <summary>这张图该看什么，出图日志与评审时对照用。</summary>
        public string Note;
    }

    /// <summary>
    /// 美术评审机位清单——**唯一真源**，改这里就能增删/调整机位，不改采集器逻辑。
    ///
    /// 【偏移量依据】竞技场由 <c>LevelData.WidthCells × HeightTiles</c> 决定（兜底场 50×17，
    /// 中心约 (25, 0, 8.5)）；下列偏移按该尺度取景，换更大的关卡时按需调大 Offset。
    /// 相机默认战斗视角对齐场景出厂值（distance 15、pitch 45°、yaw 0 →
    /// offset ≈ (0, 10.61, 10.61)，见 <c>BattleSceneSetup.CameraDistance/CameraPitchDegrees</c>）。
    ///
    /// 【几何口径】与播放器侧 <c>-artReviewOut</c> 采集的取景一致：<c>sea-shore</c> /
    /// <c>terrain-high</c> 按兜底竞技场中心 (25, 0, 8.5) 把世界绝对坐标换算成对焦点偏移——
    /// 样板关上画面等价，换关卡时随竞技场中心走。
    /// </summary>
    public static class ArtReviewShots
    {
        /// <summary>全部机位（顺序即出图顺序，序号按此递增）。</summary>
        public static readonly List<ArtReviewShot> All = new List<ArtReviewShot>
        {
            new ArtReviewShot
            {
                Slug = "battle-45",
                Label = "45° 默认战斗视角",
                Pivot = ArtReviewPivot.ArenaCenter,
                Offset = new Vector3(0f, 11.5f, 10.61f),
                // 瞄准点从竞技场中心移到"两队出生区中点"（不是 LookAtPivot 的 pivot 本身）：
                // 红队出生中心 ≈(20.3,10.1)、蓝队 ≈(46.17,8.5)，两队中点 ≈(33.23,9.3)，
                // 相对竞技场中心 (25,8.5) 的偏移 =(8.23, 0.8, 0.8)。播放器由实际单位动态算同一点，
                // 这里的 LookAtOffset 是编辑器静态清单的等价兜底。
                LookAtOffset = new Vector3(8.23f, 1.2f, 0.8f),
                AimAtTeamSpawnMidpoint = true,
                Fov = 60f,
                // battle-45 看无 HUD 的场景/单位可读性，hud-fullscreen 才是 UI 档；两机位其余参数完全相同，
                // 靠 ShowHud 区分用途。改回 true 会让两档评审图完全重复。
                ShowHud = false,
                Note = "复现出厂默认机位（distance 15 / pitch 45°）并抬高到 11.5 避免下缘裁人；"
                     + "瞄准两队出生区中点，让红/蓝两队都尽量入画。",
            },
            new ArtReviewShot
            {
                Slug = "arena-overview",
                Label = "竞技场远景俯瞰",
                Pivot = ArtReviewPivot.ArenaCenter,
                Offset = new Vector3(0f, 34f, 22f),
                Fov = 55f,
                ShowHud = false,
                Note = "看整体构图：XZ 竞技场是否水平展开、地平线/天空盒是否正常、单位分布是否可读。",
            },
            new ArtReviewShot
            {
                Slug = "side-profile",
                Label = "侧向 45° 剪影",
                Pivot = ArtReviewPivot.ArenaCenter,
                Offset = new Vector3(-30f, 8f, 10f),
                Fov = 55f,
                ShowHud = false,
                Note = "侧后方视角，看角色轮廓/描边在明暗交界处的表现。",
            },
            new ArtReviewShot
            {
                Slug = "sea-shore",
                Label = "海面与岸线",
                Pivot = ArtReviewPivot.ArenaCenter,
                // 等价世界坐标：位置 (6, 2.2, 20)、瞄准 (2, -0.2, 8)。
                Offset = new Vector3(-19f, 2.2f, 11.5f),
                LookAtOffset = new Vector3(-23f, -0.2f, -0.5f),
                Fov = 60f,
                ShowHud = false,
                Note = "低角看水面与竞技场边缘/岸线（y=-0.2 水面），检查落水死亡边界是否视觉可读。",
            },
            new ArtReviewShot
            {
                Slug = "terrain-high",
                Label = "地形高台",
                Pivot = ArtReviewPivot.ArenaCenter,
                // 等价世界瞄准点：(30, 1.5, 4)。
                Offset = new Vector3(-14f, 10f, 16f),
                LookAtOffset = new Vector3(5f, 1.5f, -4.5f),
                Fov = 55f,
                ShowHud = false,
                Note = "斜侧看瓦片地形的高低差与材质接缝；level_1 若为平地则以地面/瓦片质感为准。",
            },
            new ArtReviewShot
            {
                Slug = "hud-fullscreen",
                Label = "HUD 全屏",
                Pivot = ArtReviewPivot.ArenaCenter,
                Offset = new Vector3(0f, 11.5f, 10.61f),
                // 与 battle-45 完全同参数（含瞄准两队出生区中点），仅多 HUD。
                LookAtOffset = new Vector3(8.23f, 1.2f, 0.8f),
                AimAtTeamSpawnMidpoint = true,
                Fov = 60f,
                ShowHud = true,
                Note = "与 battle-45 同机位：看 HUD 排版/字号/中文字形是否正常（不含方块）、按钮与名册是否溢出，"
                     + "同时核对 HUD 遮挡下的单位可读性。",
            },
            new ArtReviewShot
            {
                Slug = "unit-closeup",
                Label = "单角色特写",
                Pivot = ArtReviewPivot.SelectedUnit,
                Offset = new Vector3(1.1f, 0.9f, 1.4f),
                LookAtOffset = new Vector3(0f, 1.2f, 0f),
                Fov = 45f,
                ShowHud = false,
                RequiresPlayMode = true,
                Note = "看角色本体与描边质量、材质是否发灰/过曝；需 PlayMode（单位在 Awake 生成）。",
            },
        };

        /// <summary>本轮启用的机位（按 Enabled 过滤，保持清单顺序）。</summary>
        public static List<ArtReviewShot> Enabled()
        {
            var list = new List<ArtReviewShot>();
            foreach (ArtReviewShot shot in All)
            {
                if (shot != null && shot.Enabled)
                    list.Add(shot);
            }
            return list;
        }

        /// <summary>按 slug 取机位（含 Enabled = false 的条目）；找不到返回 null。</summary>
        public static ArtReviewShot Get(string slug)
        {
            foreach (ArtReviewShot shot in All)
            {
                if (shot != null && shot.Slug == slug)
                    return shot;
            }
            return null;
        }
    }
}
