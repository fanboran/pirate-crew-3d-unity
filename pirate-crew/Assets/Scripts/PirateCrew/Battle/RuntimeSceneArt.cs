using System.Collections.Generic;
using PirateCrew.Data;
using PirateCrew.SceneArt;
using UnityEngine;

namespace PirateCrew.Battle
{
    /// <summary>
    /// 场景美术的**运行时装配**：各关卡的静态陈设由**编辑器烘焙 prefab** 提供
    /// （<c>SceneArtBaker</c> 产出：几何 → 按材质组合并网格 → prefab），本类只做两件事：
    /// 按关卡号取摆位表（<see cref="ShowcaseLevels.BakedPlacements"/>，只有「件 id + 摆位」），
    /// 再经套件清单（<see cref="LevelSceneKitCatalog"/>）把每个件的 id 解析成 prefab 后实例化。
    ///
    /// ==================================================================
    /// 【糖豆人式资产架构（管线合并任务书）】
    /// ==================================================================
    /// 几何生成退出运行时：云场合成 / 岛壳合成 / 材质合并 / 网格落盘全部发生在编辑器烘焙期
    /// （Assets/Editor/SceneArtBaker.cs），同输入重跑逐顶点一致（确定性测试钉住）。
    /// 多样性来自"更多预制变体"而非运行时随机，运行时零成本换装。
    ///
    /// 【为什么只持有清单一个引用】件 id 只要求**关卡内唯一**：一关有哪些件、各自的 prefab 都在
    /// 该关的套件资产里（`Assets/Data/Levels/SceneKits/`）。新增关卡 = 新增套件并重烘清单，
    /// 本类与场景接线都不动；本类里没有「件种类 → prefab」的分支。
    ///
    /// 【超美空岛】是场景内静态物（FloatingIslandShowcaseMenu.PlaceIntoBattleCenter 烘进
    /// Battle.unity），本类只按关卡号开关（只有第 2 关激活）。
    ///
    /// 【件解析不到怎么办】清单未接线、或某个件 id 在清单里查不到可用 prefab 时告警（缺失件按 id
    /// 汇成一条）、该件留空，不影响地形与玩法——先跑装配链（BattleSceneSetup 重建时接线，
    /// 第 ③ 步烘套件填清单）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RuntimeSceneArt : MonoBehaviour
    {
        // ------------------------------------------------------------------
        // 序列化接线（由 BattleSceneSetup / SceneArtBaker 写入）
        // ------------------------------------------------------------------

        [Tooltip("生成物的父节点；为空时用本物体 transform（SceneArt 根）。")]
        [SerializeField] Transform sceneryRoot;

        [Tooltip("套件清单：按「关卡号 + 件 id」查 prefab。装配链把它接进 BattleRig，第 ③ 步烘完套件后填充；"
            + "资产在 Assets/Data/Levels/SceneKitCatalog.asset。")]
        [SerializeField] LevelSceneKitCatalog sceneKitCatalog;

        [Tooltip("超美空岛根（场景内静态物，由 FloatingIslandShowcaseMenu.PlaceIntoBattleCenter 烘进场景）。"
            + "只有第 2 关激活，其余关卡隐藏。")]
        [SerializeField] GameObject skyIslandRoot;

        // 运行时实例（每次重建先删后建；只删自己的，不动 Ambient 等同级子节点）。
        readonly List<GameObject> _instances = new List<GameObject>(8);

        /// <summary>最近一次重建的关卡号（未重建过为 0）。</summary>
        public int LastLevelNumber { get; private set; }

        /// <summary>
        /// 陈设件的 renderer（本次实例化的烘焙件 + 场景静态空岛）：顶视出图圈定「内容包围盒」用。
        /// **只含陈设**——SceneArt 根下还挂着水面圆盘等运行期环境件（SetupBattleEnvironment 以
        /// 本 transform 为父节点），它们是背景不是内容，进盒会把取景中心拉偏、跨度撑爆
        /// （实测 centerZ=-16 / spanZ=107 两次事故）。
        /// </summary>
        public System.Collections.Generic.IEnumerable<Renderer> EnumeratePieceRenderers()
        {
            foreach (GameObject inst in _instances)
            {
                if (inst == null)
                    continue;
                foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(false))
                    yield return r;
            }

            if (skyIslandRoot != null && skyIslandRoot.activeSelf)
            {
                foreach (Renderer r in skyIslandRoot.GetComponentsInChildren<Renderer>(false))
                    yield return r;
            }
        }

        /// <summary>
        /// 场景内静态空岛根（只读口：顶视出图等编辑器/采集工具按它圈定「陈设层级」——
        /// 小地图内容盒只算陈设件，环境件（水面/远景）不参与取景）。
        /// </summary>
        public GameObject SkyIslandRoot => skyIslandRoot;

        /// <summary>生成物父节点（为空回落自身）。</summary>
        Transform Root => sceneryRoot != null ? sceneryRoot : transform;

        // ------------------------------------------------------------------
        // 入口
        // ------------------------------------------------------------------

        /// <summary>
        /// 按关卡号重建全部静态陈设（幂等：先删上次实例）。由 <c>BattleController.Awake</c> 调用。
        /// 关卡号没有对应关卡资产时留空并告警；有资产则按摆位表经套件清单取 prefab 实例化。
        /// </summary>
        public void RebuildFor(int levelNumber)
        {
            Clear();

            // 场景内静态空岛：只有第 2 关可见（其余关一律隐藏）。
            if (skyIslandRoot != null && skyIslandRoot.activeSelf != (levelNumber == 2))
                skyIslandRoot.SetActive(levelNumber == 2);

            if (!LevelAssetLibrary.TryGetLevel(levelNumber, out _))
            {
                global::PirateCrew.Core.Log.Warn("[RuntimeSceneArt] 关卡 " + levelNumber
                    + " 没有关卡资产，静态陈设留空。");
                LastLevelNumber = levelNumber;
                return;
            }

            // 清单是「关卡号 + 件 id → prefab」的唯一解析口：没接线就一件也实例化不了。
            if (sceneKitCatalog == null)
            {
                global::PirateCrew.Core.Log.Warn("[RuntimeSceneArt] 套件清单未接线（sceneKitCatalog 为空），"
                    + "静态陈设留空；先跑装配链（BattleSceneSetup 重建 BattleRig 时接线，第 ③ 步烘套件填清单）。");
                LastLevelNumber = levelNumber;
                return;
            }

            // 【烘焙件实例化】摆位表是数据层（件 id + 摆位），几何/种子已固定在 prefab 里。
            List<ShowcasePiecePlacement> placements = SceneArt.ShowcaseLevels.BakedPlacements(levelNumber);
            int instantiated = 0;
            var missing = new List<string>();
            for (int i = 0; i < placements.Count; i++)
            {
                ShowcasePiecePlacement placement = placements[i];
                GameObject prefab;
                if (!sceneKitCatalog.TryFindPiece(levelNumber, placement.PieceId, out prefab))
                {
                    // 同一件 id 可能被摆多次：按 id 去重，缺失清单只报种类。
                    string pieceId = placement.PieceId.ToString();
                    if (!missing.Contains(pieceId))
                        missing.Add(pieceId);
                    continue;
                }

                InstantiatePiece(prefab, placement);
                instantiated++;
            }

            if (missing.Count > 0)
            {
                global::PirateCrew.Core.Log.Warn("[RuntimeSceneArt] 关卡 " + levelNumber
                    + " 有摆位件的件 id 在套件清单里查不到可用 prefab：" + string.Join("、", missing)
                    + "（本局这些件不渲染）。先跑 PirateCrew/烘焙/套件注册表（全部重烘）补齐清单。");
            }

            LastLevelNumber = levelNumber;
            global::PirateCrew.Core.Log.Info("[RuntimeSceneArt] 关卡 " + levelNumber + " 烘焙陈设实例化 "
                + instantiated + "/" + placements.Count + " 件（prefab 经套件清单解析）。");
        }

        /// <summary>删除本组件上次生成的实例（幂等重建用；prefab 网格是资产，只销毁实例物体）。</summary>
        public void Clear()
        {
            for (int i = 0; i < _instances.Count; i++)
            {
                if (_instances[i] != null)
                    DestroyInstanceObject(_instances[i]);
            }
            _instances.Clear();
        }

        // ------------------------------------------------------------------
        // 烘焙件实例化
        // ------------------------------------------------------------------

        void InstantiatePiece(GameObject prefab, in ShowcasePiecePlacement placement)
        {
            // 【yaw 与预制自带旋转复合，不许替换】Instantiate 的显式旋转重载会**覆盖**预制根节点
            // 自带的旋转——FBX 导入件（化工厂整场）的根上挂着轴向约定转换（+90°X，Blender Z-up→
            // Unity Y-up），被替换后整场模型立起来（创始人 2026-09-29 实测「地面垂直了」）。
            // 编辑器烘的预制（云场/空岛）根旋转恒 identity，复合对它们是无操作；FBX 件则保命。
            // yaw 语义不变：绕**世界** Y 轴的朝向，作用于模型自身姿态之后。
            Quaternion rotation = Quaternion.Euler(0f, placement.YawDegrees, 0f)
                * prefab.transform.localRotation;
            GameObject instance = Instantiate(prefab, placement.Position, rotation, Root);
            instance.name = placement.InstanceName;
            _instances.Add(instance);
        }

        static void DestroyInstanceObject(Object target)
        {
            if (target == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(target);
            else
                Object.DestroyImmediate(target);
        }
    }
}
