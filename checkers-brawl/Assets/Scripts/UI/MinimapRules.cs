using CheckersBrawl.Battle;
using UnityEngine;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// 战斗小地图的换算与表现规则（纯 C# 静态类，不引用 MonoBehaviour，可在无头验证台断言）。
    ///
    /// 【口径】世界图窗体 = **战术缩略图**（逐关顶视烘焙图优先，缺失时按平台模型顶视实时渲染兜底）
    /// + 单位动态点位 + 相机取景框；取景与点位映射的数学在
    /// <c>CheckersBrawl.Battle.Levels.TopViewFraming</c>（域换算归 Battle 层——出图组件在
    /// Gameplay 程序集，放 UI 侧会成环），本类只保留队色/淡出/取景框等 UI 呈现口径。
    /// 窗体挂在画布顶部正中（136×102，标题带「地图」）。
    ///
    /// 【坐标方向】世界 XZ → 图归一化：屏幕上方 = 远处（-Z）、右侧 = +X。
    ///
    /// 【队色/淡出（原版逆向口径）】红队 <c>0xFF3A29</c>、蓝队 <c>0x3366FF</c>，
    /// <c>alpha = mapVisibility*100</c>；角色死亡后 <c>mapVisibility -= 0.1/帧</c> 淡出。
    ///
    /// 【瓦片点阵】实心 alpha 50 / 空瓦片 alpha 20 两档；
    /// 色板常量保留（世界图岛层色与既有测试仍引用）。
    /// </summary>
    public static class MinimapRules
    {
        // ------------------------------------------------------------------
        // 常量（取值见类头）
        // ------------------------------------------------------------------

        /// <summary>小地图点尺寸 `dotSize=3`。</summary>
        public const float FlashDotSizePixels = 3f;

        /// <summary>实心瓦片 alpha（0–100 刻度）。</summary>
        public const float FlashSolidTileAlpha = 50f;

        /// <summary>空瓦片 alpha（0–100 刻度）。</summary>
        public const float FlashEmptyTileAlpha = 20f;

        // ------------------------------------------------------------------
        // 瓦片点阵（两档 alpha；地形落地后补上）
        // ------------------------------------------------------------------

        /// <summary>
        /// 瓦片点 alpha（0–1）：实心 <c>50/100 = 0.5</c>、空 <c>20/100 = 0.2</c>
        /// （alpha 原为 0–100 刻度，故除以 100）。
        /// </summary>
        public static float TileAlpha(bool solid)
        {
            return (solid ? FlashSolidTileAlpha : FlashEmptyTileAlpha) / 100f;
        }

        /// <summary>实心瓦片色（地形块；**提案/待定**：原版点阵未给瓦片色，取中性岩土色）。</summary>
        public static readonly Color SolidTileColor = new Color(0.72f, 0.66f, 0.52f, 1f);

        /// <summary>空瓦片色（基础地面 / 水域背景；**提案/待定**）。</summary>
        public static readonly Color EmptyTileColor = new Color(0.28f, 0.34f, 0.4f, 1f);

        /// <summary>瓦片点颜色：按实心/空取色并套 <see cref="TileAlpha"/>。</summary>
        public static Color TileColor(bool solid)
        {
            Color c = solid ? SolidTileColor : EmptyTileColor;
            c.a = TileAlpha(solid);
            return c;
        }

        /// <summary>动态地形缩略图的单像素颜色：水面取深海色，地面按高度从低地绿褐到高地沙金。</summary>
        public static Color TerrainPixelColor(bool ground, float height, float maxHeight)
        {
            if (!ground)
                return EmptyTileColor;

            float t = maxHeight > 1e-4f ? Mathf.Clamp01(height / maxHeight) : 0f;
            Color low = new Color(0.38f, 0.44f, 0.36f, 1f);
            return Color.Lerp(low, SolidTileColor, 0.35f + 0.65f * t);
        }

        /// <summary>相机取景框颜色（比单位点弱，避免盖住点位）。</summary>
        public static readonly Color ViewportColor = new Color(1f, 1f, 1f, 0.55f);

        /// <summary>
        /// 一颗瓦片点在小地图上的直径（px）。原版 <c>dotSize=3</c> 是「一颗瓦片 = 3px」，
        /// 本工程把瓦片放大到 <paramref name="pixelsPerTile"/>，故点 = 整格铺满（**提案/待定**）。
        /// </summary>
        public static float TileDotSizePixels(float pixelsPerTile)
        {
            return Mathf.Max(1f, pixelsPerTile);
        }

        /// <summary>红队色 `0xFF3A29`。</summary>
        public static readonly Color RedTeamColor = new Color(1f, 58f / 255f, 41f / 255f, 1f);

        /// <summary>蓝队色 `0x3366FF`。</summary>
        public static readonly Color BlueTeamColor = new Color(51f / 255f, 102f / 255f, 1f, 1f);

        /// <summary>死亡淡出速度：`mapVisibility -= 0.1/帧`。</summary>
        public const float DeadFadePerFrame = 0.1f;

        /// <summary>折算到秒：0.1 × 25fps = 2.5/s（即约 0.4s 淡完）。帧率取自 <see cref="LevelGeometry.FrameRate"/>。</summary>
        public const float DeadFadePerSecond = DeadFadePerFrame * LevelGeometry.FrameRate;

        // ------------------------------------------------------------------
        // 本工程映射（提案/待定，见类头）
        // ------------------------------------------------------------------

        /// <summary>
        /// 竞技场世界位置（XZ）→ 小地图归一化坐标（0–1，UGUI 锚点口径）。
        /// <c>u = x / width</c>，<c>v = 1 - z / depth</c>（+Z 朝相机 → 图下方）。
        /// 越界不裁剪，由 <see cref="ClampNormalized"/> 处理。
        /// 【口径】「场地铺满面板」的等比假设；主路径走
        /// <c>TopViewFraming.TopViewMapping</c>（顶视底图是信箱适配，场地不铺满图幅）。
        /// 本函数保留给世界图岛层示意路径与测试。
        /// </summary>
        public static Vector2 ArenaToNormalized(float worldX, float worldZ, float width, float depth)
        {
            float u = width > 1e-6f ? worldX / width : 0f;
            float v = depth > 1e-6f ? 1f - worldZ / depth : 0f;
            return new Vector2(u, v);
        }

        /// <summary>把归一化坐标裁进小地图范围（单位被抛出竞技场时点位会短暂越界）。</summary>
        public static Vector2 ClampNormalized(Vector2 normalized)
        {
            return new Vector2(Mathf.Clamp01(normalized.x), Mathf.Clamp01(normalized.y));
        }

        /// <summary>
        /// 小地图面板像素尺寸：一颗瓦片画 <paramref name="pixelsPerTile"/> 像素。
        /// 某关 <c>widthTiles × depthTiles</c>（1 瓦片 = 1 世界单位）→ 面板保持与竞技场同比例，不拉伸变形。
        /// </summary>
        public static Vector2 PanelSizePixels(int widthTiles, int depthTiles, float pixelsPerTile)
        {
            float ppt = pixelsPerTile > 0f ? pixelsPerTile : 1f;
            return new Vector2(widthTiles * ppt, depthTiles * ppt);
        }

        /// <summary>
        /// 单位点位直径（px）。原版 <c>dotSize=3</c> 是「一颗瓦片 = 3px」口径，
        /// 本实现把瓦片放大到 <paramref name="pixelsPerTile"/>，故点也同比放大并略大于一格以便辨认（**提案/待定**）。
        /// </summary>
        public static float DotSizePixels(float pixelsPerTile)
        {
            return Mathf.Max(4f, pixelsPerTile * 1.25f);
        }

        /// <summary>
        /// 死亡淡出推进一帧：<c>visibility -= 2.5 × dt</c>，夹在 [0,1]。
        /// 对应 <c>mapVisibility -= 0.1/帧</c>（25fps）。
        /// </summary>
        public static float AdvanceVisibility(float visibility, float deltaSeconds)
        {
            if (deltaSeconds <= 0f)
                return Mathf.Clamp01(visibility);
            return Mathf.Clamp01(visibility - DeadFadePerSecond * deltaSeconds);
        }

        /// <summary>
        /// 单位点颜色：按队取色，alpha = <paramref name="visibility"/>
        /// （对应 <c>alpha = mapVisibility*100</c>）。
        /// </summary>
        public static Color DotColor(int teamIndex, float visibility)
        {
            Color c = teamIndex == 0 ? RedTeamColor : BlueTeamColor;
            c.a = Mathf.Clamp01(visibility);
            return c;
        }

        /// <summary>小地图底色（原版为瓦片点阵，本工程平坦竞技场用单色底；**提案/待定**）。</summary>
        public static readonly Color BackgroundColor = new Color(0.06f, 0.09f, 0.13f, 0.72f);

        /// <summary>面板边框色（**提案/待定**）。</summary>
        public static readonly Color BorderColor = new Color(0.55f, 0.62f, 0.7f, 0.9f);
    }
}
