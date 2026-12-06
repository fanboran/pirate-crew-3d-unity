using System.Collections.Generic;
using CheckersBrawl.Visual;
using CheckersBrawl.Rendering;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 单位表现绑定器：收集角色全部部件 renderer，用 <see cref="MaterialPropertyBlock"/> 逐部件写
    /// 阵营色 <c>_BaseColor</c>（红/蓝队身份）与受击白闪。
    /// 描边由 PostLine 的屏后描边承担，本类不写描边状态。
    ///
    /// 【为什么用 MaterialPropertyBlock 而不是 renderer.material】
    ///   <c>renderer.material</c> 会为每个单位克隆一份材质实例（12 个单位 = 12 份克隆，
    ///   退出 play mode 时还会留下泄露的实例）；MPB 是逐渲染器的属性覆盖，
    ///   共享材质资产本身不被改脏。代价是该渲染器会退出 SRP Batcher 批次，
    ///   对全场十余个单位量级没有实际影响。
    ///
    /// 【部件收集】自行 <c>GetComponentsInChildren&lt;Renderer&gt;(true)</c> 全量扫描，
    ///   不读 <see cref="CrewVisualRig.OutlineRenderers"/> 的懒加载缓存——那个列表一旦在
    ///   "部件尚未装配完"的时刻被读过，就会把**不完整的集合**固化下来且没有任何告警。
    ///   收集为空会显式报错（不静默空转）；手工接线只填 <see cref="targetRenderer"/> 的单 renderer 结构也会兜底收进来。
    ///
    /// 【阵营色】只有 <c>Body</c>（阵营色圆台柱）写队伍色 <c>_BaseColor</c>；
    ///   <c>Head</c> 是木色**不得**被染成队伍色（docs/设计/美术.md §9 单位造型）。
    ///   拿不到任何阵营色部件时**绝不**回落到"整只染色"（那会把头也染成队伍色）——只有单立方体结构
    ///   （无 rig、只有一个 renderer）才保持整只染色行为，保证既有阵营色表现不回归。
    ///
    /// 【为什么阵营色部件走显式引用】部件上的 <see cref="CrewTeamTintPart"/> 标记脚本与
    ///   <c>CrewVisualRig</c> 同处一个 .cs，而 Unity 只给"类名 == 文件名"的类生成 MonoScript，
    ///   所以预制体里这些标记全部存成了 missing script（实测 7 个预制体共 26 处）、运行时收不到 →
    ///   阵营色一个 renderer 都没写到，蓝队会顶着红队底色。现由
    ///   <c>CrewVisualPrefabBuilder</c> 在建预制体时把"该染色的 renderer 列表"直接写进
    ///   <see cref="teamTintRenderers"/>，并用运行时标记作为回落（兼容手工装配的旧预制体）。
    ///
    /// 【受击白闪】<see cref="SetColorFlash"/> 由 <c>CrewVisualAnimator</c> 驱动：
    ///   受击 0.08s 内把 <c>_BaseColor</c> 乘 (1+flash)，复位时写回材质原色。
    ///   白闪也在本类的 MPB 通道里完成，避免两个组件各写一份 MPB 互相覆盖。
    ///
    /// 【自检】收集为空**显式报错**；部件材质缺 <c>_BaseColor</c> 时一次性列出问题部件；
    ///   周期性抽检阵营色 MPB 是否被外部成分（对象池复用/别的组件整块覆盖）清掉，命中即整只重写并告警一次。
    /// </summary>
    [RequireComponent(typeof(CrewBase))]
    public sealed class UnitOutlineBinder : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID(RenderGlobals.MaterialProps.BaseColor);

        /// <summary>MPB 抽检间隔（帧）。抽检只读 1 个 renderer 的 PropertyBlock，成本可忽略。</summary>
        const int VerifyIntervalFrames = 30;

        /// <summary>
        /// 已打印过部件清单的预制体名（同一类预制体只打一次，避免 12 个单位刷屏）。
        /// 静态字段在关域重载的编辑器会话里会跨 Play 保留——清单本身是静态接线，重打无新信息。
        /// </summary>
        static readonly HashSet<string> LoggedPartInventories = new HashSet<string>();

        [Header("渲染目标")]
        [Tooltip("留空则自动收集全部子 renderer（部件化角色）；仅旧单立方体结构才需要手填。")]
        [SerializeField] Renderer targetRenderer;

        [Header("阵营色部件（由 CrewVisualPrefabBuilder 建预制体时写入）")]
        [Tooltip("只对这些 renderer 写队伍色 _BaseColor（肤色/铁/木/骨部件不得被污染）。\n" +
                 "留空时回落到运行时 CrewTeamTintPart 标记；两者都拿不到则一个都不染（不回落到整只染色）。")]
        [SerializeField] Renderer[] teamTintRenderers = new Renderer[0];

        [Header("自检")]
        [Tooltip("周期性抽检阵营色部件的 MPB 是否仍带着本类写过的 _BaseColor；\n" +
                 "被对象池复用/外部组件整块覆盖时强制重写并告警一次。")]
        [SerializeField] bool verifyAppliedState = true;

        [Header("队伍本体着色（仅表现，用于区分红/蓝队）")]
        [SerializeField] bool tintByTeam = true;

        [Tooltip("红队阵营色 #FF3A29。")]
        [SerializeField] Color teamRedTint = new Color(1.000f, 0.228f, 0.161f, 1f);

        [Tooltip("蓝队阵营色 #3366FF（静态文档:721）；默认值与 CrewVisualCatalog.TeamBlue 同一出处。")]
        [SerializeField] Color teamBlueTint = CrewVisualCatalog.TeamBlue;

        CrewBase _crew;
        MaterialPropertyBlock _block;
        Renderer[] _partRenderers;                    // null = 尚未收集（懒收集，见 EnsureCollected）
        readonly HashSet<Renderer> _tintRenderers = new HashSet<Renderer>();
        bool _tintAllRenderers;
        bool _dirty = true;                           // 下次 LateUpdate 重写全部部件
        bool _appliedTint;
        float _appliedFlash = -1f;
        bool _appliedFlashActive;
        bool _warnedMissingBaseColor;
        bool _warnedEmptyCollection;
        bool _warnedClobbered;
        int _verifyCountdown = VerifyIntervalFrames;

        /// <summary>阵营色部件 renderer 数量（调试/测试自证用；未收集时现收一次）。</summary>
        public int TeamTintRendererCount
        {
            get
            {
                EnsureCollected();
                return _tintAllRenderers ? _partRenderers.Length : _tintRenderers.Count;
            }
        }

        /// <summary>强制下一次 <c>LateUpdate</c> 重写全部部件的 MPB（自检失败、外部改动后调用）。</summary>
        public void MarkDirty()
        {
            _dirty = true;
        }

        void Awake()
        {
            _crew = GetComponent<CrewBase>();
            _block = new MaterialPropertyBlock();
            EnsureCollected();
            WarnIfMissingBaseColor();
        }

        void OnEnable()
        {
            // 重复进出对象池 / 被重新启用时重扫一次，避免沿用旧的 renderer 快照。
            RefreshRenderers();
        }

        /// <summary>
        /// 丢弃已收集的 renderer 快照并立刻重扫（对象池复用、运行时挂/卸部件后调用）。
        /// 同时把阵营色状态置脏，保证下一次 <c>LateUpdate</c> 会重写全部部件。
        /// </summary>
        public void RefreshRenderers()
        {
            _partRenderers = null;
            _dirty = true;
            _warnedEmptyCollection = false;
            _verifyCountdown = VerifyIntervalFrames;
            EnsureCollected();
            WarnIfMissingBaseColor();
        }

        void EnsureCollected()
        {
            if (_partRenderers != null)
                return;
            CollectRenderers();
        }

        /// <summary>
        /// 收集全部角色部件 renderer 与阵营色 renderer（子集）。
        /// 自行全量扫描、不读 <see cref="CrewVisualRig.OutlineRenderers"/> 的缓存。
        /// </summary>
        void CollectRenderers()
        {
            Renderer[] all = GetComponentsInChildren<Renderer>(true);
            var list = new List<Renderer>(all.Length + 1);
            for (int i = 0; i < all.Length; i++)
            {
                Renderer r = all[i];
                if (r == null)
                    continue;
                list.Add(r);
            }

            // 手工接线兜底：只填了 targetRenderer 的单 renderer 结构（或挂在不属于子层级的 renderer）也要收进来。
            if (targetRenderer != null && !list.Contains(targetRenderer))
                list.Add(targetRenderer);

            _partRenderers = list.ToArray();

            // ---- 阵营色部件子集 ----
            _tintRenderers.Clear();
            _tintAllRenderers = false;

            var rig = GetComponentInChildren<CrewVisualRig>(true);

            // ① 显式表（CrewVisualPrefabBuilder 建预制体时写入）优先——这是唯一可靠的口径。
            if (teamTintRenderers != null && teamTintRenderers.Length > 0)
            {
                for (int i = 0; i < teamTintRenderers.Length; i++)
                {
                    if (teamTintRenderers[i] != null)
                        _tintRenderers.Add(teamTintRenderers[i]);
                }
            }
            else if (rig != null)
            {
                // ② 回落：运行时标记组件（手工装配 / 旧预制体）。
                IReadOnlyList<Renderer> marked = rig.TeamTintRenderers;
                for (int i = 0; i < marked.Count; i++)
                {
                    if (marked[i] != null)
                        _tintRenderers.Add(marked[i]);
                }
            }

                // ③ 单立方体结构：没有 rig、只有一个 renderer —— 保持"整只染色"行为。
            if (rig == null && _partRenderers.Length <= 1)
                _tintAllRenderers = true;

            LogPartInventoryOnce();
        }

        /// <summary>
        /// 首次收集后打一份**部件清单**（渲染器 → 材质 → 是否带 <c>_BaseColor</c>；阵营色部件另标）。
        ///
        /// 【为什么在运行时打而不是只在编辑器】协调者的视觉闭环跑的是**构建出的播放器**
        /// （`PlayerArtCapture`），那里没有 Console 面板但 <c>Player.log</c> 会落盘这份日志；
        /// 编辑器会话打开本工程时同样能看到。故门槛设在"编辑器或 Development 构建"，正式包不打。
        /// 每个预制体只打一次（按 GameObject 名去重），一处缺属性的部件会被单列出来。
        /// </summary>
        void LogPartInventoryOnce()
        {
            if (!Application.isEditor && !Debug.isDebugBuild)
                return;
            if (_partRenderers == null || !LoggedPartInventories.Add(name))
                return;

            var sb = new System.Text.StringBuilder(512);
            sb.Append("[UnitOutlineBinder] 部件清单 ").Append(name)
              .Append("：部件 renderer ").Append(_partRenderers.Length)
              .Append(" 个，阵营色 renderer ").Append(TeamTintRendererCount).Append(" 个");

            int missing = 0;
            for (int i = 0; i < _partRenderers.Length; i++)
            {
                Renderer r = _partRenderers[i];
                if (r == null)
                {
                    sb.Append("\n  · <已销毁>");
                    continue;
                }

                Material shared = r.sharedMaterial;
                bool ok = shared != null && shared.HasProperty(BaseColorId);
                if (!ok)
                    missing++;

                sb.Append("\n  · ").Append(r.name)
                  .Append(" | 材质=").Append(shared != null ? shared.name : "<空>")
                  .Append(" | _BaseColor=").Append(ok ? "有" : "缺");
                if (_tintAllRenderers || _tintRenderers.Contains(r))
                    sb.Append(" | 阵营色");
            }

            sb.Append("\n  → 缺 _BaseColor 的部件数：").Append(missing);
            if (missing > 0)
                global::CheckersBrawl.Core.Log.Warn(sb.ToString());
            else
                global::CheckersBrawl.Core.Log.Info(sb.ToString());
        }

        void LateUpdate()
        {
            if (_crew == null)
                return;

            EnsureCollected();
            if (_partRenderers.Length == 0)
            {
                WarnIfMissingBaseColor();
                return;
            }

            if (!_dirty && _appliedTint == tintByTeam)
            {
                VerifyAppliedTint();
                return;
            }

            Apply();
        }

        /// <summary>
        /// 抽检：本类写完 MPB 后，若别的成分（对象池复用、外部组件整块 <c>SetPropertyBlock</c>）
        /// 把这个 renderer 的块覆盖掉，阵营色会**静默丢失**（材质属性还在，只是没人写了）。
        /// 每 <see cref="VerifyIntervalFrames"/> 帧只读一个阵营色部件的块做抽查，命中即整只重写并告警一次。
        /// </summary>
        void VerifyAppliedTint()
        {
            if (!verifyAppliedState || !tintByTeam)
                return;

            if (--_verifyCountdown > 0)
                return;
            _verifyCountdown = VerifyIntervalFrames;

            Renderer probe = null;
            if (_tintAllRenderers)
            {
                for (int i = 0; i < _partRenderers.Length; i++)
                {
                    if (_partRenderers[i] != null)
                    {
                        probe = _partRenderers[i];
                        break;
                    }
                }
            }
            else
            {
                foreach (Renderer r in _tintRenderers)
                {
                    if (r != null)
                    {
                        probe = r;
                        break;
                    }
                }
            }
            if (probe == null)
                return;
            if (_block == null)
                _block = new MaterialPropertyBlock();   // 同 Apply：域重载后兜底

            probe.GetPropertyBlock(_block);
            Color expected = ExpectedTeamColor();
            if (Approximately(_block.GetColor(BaseColorId), expected))
                return;

            MarkDirty();
            Apply();

            if (_warnedClobbered)
                return;
            _warnedClobbered = true;
            global::CheckersBrawl.Core.Log.Warn("[UnitOutlineBinder] " + name + " 的 MPB 在外部被改写过（" + probe.name
                + " 上的 _BaseColor 与本类期望的 " + expected + " 不一致），已强制重写。"
                + "若是对象池复用/外来组件整块 SetPropertyBlock，请在那之后调用 RefreshRenderers()。");
        }

        Color ExpectedTeamColor()
        {
            Color tint = _crew.TeamIndex == 0 ? teamRedTint : teamBlueTint;
            return _appliedFlash > 0.001f ? tint * (1f + _appliedFlash) : tint;
        }

        static bool Approximately(Color a, Color b)
        {
            return Mathf.Approximately(a.r, b.r) && Mathf.Approximately(a.g, b.g)
                && Mathf.Approximately(a.b, b.b) && Mathf.Approximately(a.a, b.a);
        }

        /// <summary>
        /// 设置受击白闪强度（0-1）。值未变化时不重复写 MPB。
        /// 由 <c>CrewVisualAnimator</c> 在受击 0.08s 内逐帧调用，结束后传 0 复位。
        /// </summary>
        public void SetColorFlash(float strength)
        {
            float clamped = Mathf.Clamp01(strength);
            if (Mathf.Approximately(_appliedFlash, clamped))
                return;

            _appliedFlash = clamped;
            _dirty = true;   // 置脏，强制下一次 LateUpdate 重写
        }

        void Apply()
        {
            // 【域重载兜底】播放中改脚本触发重编译时，非序列化字段被清空且 Awake 不会再跑；
            // _block 为 null 会让下面的 GetPropertyBlock 每帧抛 ArgumentNullException。
            if (_block == null)
                _block = new MaterialPropertyBlock();

            Color tint = _crew.TeamIndex == 0 ? teamRedTint : teamBlueTint;
            bool flashActive = _appliedFlash > 0.001f;

            for (int i = 0; i < _partRenderers.Length; i++)
            {
                Renderer r = _partRenderers[i];
                if (r == null)
                    continue;

                r.GetPropertyBlock(_block);

                if (tintByTeam && (_tintAllRenderers || _tintRenderers.Contains(r)))
                {
                    _block.SetColor(BaseColorId, flashActive ? tint * (1f + _appliedFlash) : tint);
                }
                else if (flashActive || _appliedFlashActive)
                {
                    // 非阵营色部件：白闪期间乘基础色，复位时写回材质原色（等效清除覆盖）。
                    Color baseColor = r.sharedMaterial != null && r.sharedMaterial.HasProperty(BaseColorId)
                        ? r.sharedMaterial.GetColor(BaseColorId)
                        : Color.white;
                    _block.SetColor(BaseColorId, flashActive ? baseColor * (1f + _appliedFlash) : baseColor);
                }

                r.SetPropertyBlock(_block);
            }

            _dirty = false;
            _appliedTint = tintByTeam;
            _appliedFlashActive = flashActive;
        }

        /// <summary>
        /// 材质不含 <c>_BaseColor</c> 时阵营色/白闪会被静默忽略（MPB 对不存在的属性不报错），
        /// 所以这里**逐 renderer**核对并一次性列出问题部件，避免"看不出问题但就是没染上色"。
        /// 收集结果为空同样是**错误级**，否则"一个 renderer 都没收到"会被当成正常空转。
        /// </summary>
        void WarnIfMissingBaseColor()
        {
            if (_partRenderers == null)
                return;

            if (_partRenderers.Length == 0)
            {
                if (_warnedEmptyCollection)
                    return;
                _warnedEmptyCollection = true;
                global::CheckersBrawl.Core.Log.Error("[UnitOutlineBinder] " + name + " 一个部件 renderer 都没收集到"
                    + "（子层级里没有 Renderer）。阵营色/白闪不会生效——请检查预制体的 Visual 层级。");
                return;
            }

            if (_warnedMissingBaseColor)
                return;

            string bad = null;
            int badCount = 0;
            for (int i = 0; i < _partRenderers.Length; i++)
            {
                Renderer r = _partRenderers[i];
                if (r == null)
                    continue;
                Material shared = r.sharedMaterial;
                if (shared != null && shared.HasProperty(BaseColorId))
                    continue;
                badCount++;
                if (bad == null)
                    bad = r.name + (shared != null ? "（" + shared.name + "）" : "（材质为空）");
            }

            if (bad == null)
                return;

            _warnedMissingBaseColor = true;
            global::CheckersBrawl.Core.Log.Warn("[UnitOutlineBinder] " + name + " 有 " + badCount + "/"
                + _partRenderers.Length + " 个部件的材质不含 _BaseColor 属性，"
                + "阵营色/白闪不会被应用，首个：" + bad
                + "。请确认单位材质走像素化物体 shader（配方见 PixelartMaterialFactory）。");
        }
    }
}
