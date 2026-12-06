using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Data;
using UnityEngine;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data.Levels;

namespace CheckersBrawl.SceneArt
{
    /// <summary>
    /// 既有关卡数据里的件种类表：值被关卡资产与 golden JSON 冻结（cloud_walk 用 1），
    /// **不可改值**。件 id 只要求关卡内唯一——新套件的件 id 由该套件的烘焙器登记
    /// （<c>SceneKitBakerAttribute.PieceIds</c>），经套件清单解析到 prefab，**不往本枚举里加值**。
    /// 本枚举只登记既有件种类，不承担新套件的件 id 注册。
    /// </summary>
    public enum ShowcasePieceId
    {
        /// <summary>低模云场（第 1 关「云端漫步」主景）。</summary>
        CloudField = 1,
    }

    /// <summary>一件烘焙陈设的摆位（纯数据）。prefab 原点 = 几何烘焙原点（云场=构图中心，其余=竞技场原点）。</summary>
    public readonly struct ShowcasePiecePlacement
    {
        /// <summary>件 id（正整数，关卡内唯一）：由套件清单按「关卡号 + 件 id」解析到 prefab。</summary>
        public readonly int PieceId;

        /// <summary>实例世界位置。</summary>
        public readonly Vector3 Position;

        /// <summary>绕 Y 朝向（度）。</summary>
        public readonly float YawDegrees;

        /// <summary>实例名（层级可读性，非逻辑键）。</summary>
        public readonly string InstanceName;

        public ShowcasePiecePlacement(int pieceId, Vector3 position, float yawDegrees, string instanceName)
        {
            PieceId = pieceId;
            Position = position;
            YawDegrees = yawDegrees;
            InstanceName = instanceName;
        }
    }

    /// <summary>关卡数据层的**读口**（数据本身在关卡资产里，不在代码里）：编成 / luck / 武器池 /
    /// 逻辑高度场 / 烘焙件摆位全部来自 <see cref="LevelDefinition"/> 资产（`Assets/Data/Levels/*.asset`，
    /// 文本锚点 = `_golden/*.json`）。改数据请改 golden JSON 再跑迁移器，见
    /// <c>docs/技术/架构/关卡数据资产.md</c>；各关的设计依据在 `docs/设计/关卡/` 的各关文档。
    ///
    /// 【架构口径】高度场是**不可见的逻辑地形**，只承担两件玩家看不见的事：
    ///   1) 单位站位高度——<c>BattleController.SpawnTeams</c> 用 <c>HeightfieldGrid.SurfaceWorldY</c>；
    ///   2) AI 落点评估——<c>AiTerrain</c> 按采样格判实心/落水。
    /// 渲染层由套件 prefab 按摆位表实例化（RuntimeSceneArt），与逻辑层共用同一份高度场资产对齐。
    ///
    /// 【尺度】数值全米：块高 0.5 m、水面 y = −0.4 m；运行时地形按 2 m 采样
    /// （<see cref="LevelGeometry.SampleCellSize"/>，只是数据粒度）。
    ///
    /// 【WidthCells / DepthCells 为何还在】它们是 2 m 采样口径下的格数（20×15），
    /// 是场景装配 / 水面资产构建等编辑器工具的对齐口径；资产与玩法数值一律用米。
    /// </summary>
    public static class ShowcaseLevels
    {
        /// <summary>场地宽度</summary>
        public const int WidthCells = 20;

        /// <summary>场地纵深（采样格数，= 30 m / 2 m）。</summary>
        public const int DepthCells = 15;

        /// <summary>样板关的出战数据；无对应资产时返回 null。</summary>
        public static LevelData? BuildLevelData(int levelNumber)
        {
            if (!LevelAssetLibrary.TryGetLevel(levelNumber, out LevelAssetPayload payload))
                return null;
            return payload.ToLevelData();
        }

        /// <summary>
        /// 样板关的逻辑地形（唯一栅格语义；读资产里的高度场）。
        /// 资产栅格不自洽时返回全平网格——由内容门禁把坏数据拦在构建期。
        /// </summary>
        public static HeightfieldGrid BuildLogicGrid(int levelNumber)
        {
            LevelAssetLibrary.TryGetLevel(levelNumber, out LevelAssetPayload payload);
            return LevelRasterFromAsset.Build(payload);
        }

        /// <summary>
        /// 某关的烘焙件摆位表（<see cref="RuntimeSceneArt"/> 实例化消费）。
        /// 件 id 经套件清单（<see cref="LevelSceneKitCatalog"/>）解析到 prefab；本方法只出数据，不认 prefab。
        /// 换这里的数 = 换摆位，不需要重新烘焙。
        ///
        /// 【号段】校验器不要求号段连续；新地图的编号等地图做完再定。
        /// </summary>
        public static List<ShowcasePiecePlacement> BakedPlacements(int levelNumber)
        {
            var list = new List<ShowcasePiecePlacement>();
            if (!LevelAssetLibrary.TryGetLevel(levelNumber, out LevelAssetPayload payload))
                return list;

            List<BakedPieceEntry> entries = payload.bakedPieces;
            for (int i = 0; i < entries.Count; i++)
            {
                BakedPieceEntry e = entries[i];
                list.Add(new ShowcasePiecePlacement(
                    e.pieceId,
                    new Vector3(e.x, e.y, e.z),
                    e.yawDeg,
                    e.instanceName));
            }
            return list;
        }
    }
}
