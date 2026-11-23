using System.Collections.Generic;
using PirateCrew.Battle;
using PirateCrew.Core;
using PirateCrew.Fx;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PirateCrew.UI
{
    /// <summary>
    /// 伤害跳字表现层：订阅 <c>crew_damaged</c>，把 [1] 的三阶段曲线（命中大字收缩 →
    /// 沿受力方向飘动/上浮 → 淡出）画到屏幕空间。
    ///
    /// 【为什么屏幕空间】跳字是世界坐标出发的 2D 反馈，但项目 HUD 是 ScreenSpaceOverlay 的
    /// 像素 UI 栈；用屏幕空间 + 世界→屏幕投影，能直接复用像素字体（FusionPixel 12/16 原生档）、
    /// 顶点像素对齐（<see cref="PixelSnapText"/>）与 Canvas 缩放档，无需世界空间画布与 billboard。
    /// 【接入方式】由 <see cref="BattleHud"/> 在 Awake 里创建并注入 <see cref="BattleController"/>，
    /// 不新增场景接线、不触折叠态契约（运行期只造内容）。
    /// 【数据来源】曲线/方向/字号映射全部在 <see cref="DamageNumberRules"/>（纯 C#，可无头测试）；
    /// 本类只做投影、池与排版。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DamageNumberLayer : MonoBehaviour
    {
        // ------------------------------------------------------------------
        // 口径常量
        // ------------------------------------------------------------------

        /// <summary>出字点相对角色原点的抬高（≈ 头顶）。</summary>
        const float HeadOffset = 1.35f;

        /// <summary>画布排序：压在 HUD（通常 0）之上。</summary>
        const int CanvasSortingOrder = 300;

        /// <summary>普通/暴击字号（均为 FusionPixel 原生档：12 / 16）。</summary>
        const int NormalFontSize = 12;
        const int CritFontSize = 16;

        /// <summary>
        /// 暴击启发式：载荷暂无暴击位，先按「伤害 ≥ 最大生命的 25%」判定。
        /// 载荷扩展出暴击标记后删掉本常量即可，其余逻辑不变。
        /// </summary>
        const float CritDamageRatio = 0.25f;

        /// <summary>同时在场的跳字上限（超出回收最老的一条）。</summary>
        const int MaxActive = 48;

        static readonly Color NormalColor = new Color(1f, 1f, 1f, 1f);
        static readonly Color CritColor = new Color32(225, 184, 95, 255); // theme 选中金

        // ------------------------------------------------------------------
        // 运行时状态
        // ------------------------------------------------------------------

        sealed class Entry
        {
            public RectTransform Rect;
            public TextMeshProUGUI Text;
            public DamageNumberPreset Preset;
            public Vector3 Origin;
            public Vector3 Direction;
            public Vector2 Jitter;
            public float DamageScale;
            public float Age;
            public Color BaseColor;
        }

        static DamageNumberLayer _instance;

        BattleController _battle;
        Canvas _canvas;
        RectTransform _root;
        float _scaleFactor = 2f;

        // 按种类分池：字号档 = 字体原生档（12 / 16），池内复用不得改 fontSize，
        // 否则 FusionPixel12 会被拉到 16（违反「原生档不放大缩小」纪律）。
        readonly Stack<TextMeshProUGUI> _normalPool = new Stack<TextMeshProUGUI>();
        readonly Stack<TextMeshProUGUI> _critPool = new Stack<TextMeshProUGUI>();
        readonly List<Entry> _active = new List<Entry>(MaxActive);

        /// <summary>
        /// 由 <see cref="BattleHud"/> 调用：创建独立根节点（挂在场景里，随场景卸载销毁）。
        /// 重复安装安全（同一场景内已有实例时直接返回）。
        /// </summary>
        public static DamageNumberLayer Install(BattleController battle)
        {
            if (_instance != null)
                return _instance;

            var go = new GameObject("DamageNumberLayer", typeof(RectTransform));
            var layer = go.AddComponent<DamageNumberLayer>();
            layer.Initialize(battle);
            _instance = layer;
            return layer;
        }

        void Initialize(BattleController battle)
        {
            _battle = battle;

            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = CanvasSortingOrder;

            _scaleFactor = Mathf.Max(1, PixelScaleService.AppliedUnit);
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = _scaleFactor;

            _root = GetComponent<RectTransform>();

            EventBus.Subscribe(BattleEvents.CrewDamaged, OnCrewDamaged);
        }

        void OnDestroy()
        {
            EventBus.Unsubscribe(BattleEvents.CrewDamaged, OnCrewDamaged);
            if (_instance == this)
                _instance = null;
        }

        void OnCrewDamaged(CrewDamagedPayload damaged)
        {
            if (damaged.Damage <= 0.01f)
                return;

            PirateBase pirate = FindPirate(damaged.PirateId);
            if (pirate == null)
                return;

            bool crit = damaged.MaxHealth > 0
                        && damaged.Damage / damaged.MaxHealth >= CritDamageRatio;
            Spawn(
                pirate.transform.position + Vector3.up * HeadOffset,
                damaged.Damage,
                crit ? DamageNumberKind.Crit : DamageNumberKind.Normal,
                // 种子 = 角色 id + 结算后血量：同一次命中的抖动/方向稳定可复现。
                seed: damaged.PirateId * 397 + damaged.Health);
        }

        /// <summary>出字接口（供后续治疗/元素等扩展直接复用）。</summary>
        public void Spawn(Vector3 worldOrigin, float damage, DamageNumberKind kind, int seed)
        {
            if (_active.Count >= MaxActive)
                Release(0);

            DamageNumberPreset preset = DamageNumberRules.Preset(kind);
            TextMeshProUGUI text = Rent(kind);
            text.text = DamageNumberRules.Label(damage);

            var entry = new Entry
            {
                Rect = text.rectTransform,
                Text = text,
                Preset = preset,
                Origin = worldOrigin,
                Direction = DamageNumberRules.DriftDirection(Vector3.zero, seed),
                Jitter = DamageNumberRules.Jitter(seed),
                DamageScale = DamageNumberRules.DamageSize(damage, preset),
                Age = 0f,
                BaseColor = kind == DamageNumberKind.Crit ? CritColor : NormalColor,
            };

            text.color = entry.BaseColor;
            _active.Add(entry);
        }

        TextMeshProUGUI Rent(DamageNumberKind kind)
        {
            Stack<TextMeshProUGUI> pool = kind == DamageNumberKind.Crit ? _critPool : _normalPool;
            if (pool.Count > 0)
            {
                TextMeshProUGUI pooled = pool.Pop();
                pooled.gameObject.SetActive(true);
                pooled.rectTransform.localScale = Vector3.one;
                return pooled;
            }

            int fontSize = kind == DamageNumberKind.Crit ? CritFontSize : NormalFontSize;
            TextMeshProUGUI text = UiKit.CreateText(
                "DamageNumber",
                _root,
                string.Empty,
                fontSize,
                TextAlignmentOptions.Center,
                NormalColor,
                null,
                raycast: false,
                wrap: false);

            RectTransform rect = text.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(96f, 32f);
            return text;
        }

        void LateUpdate()
        {
            if (_active.Count == 0)
                return;

            Camera camera = _battle != null ? _battle.BattleCamera : null;
            float unit = Mathf.Max(1f, _scaleFactor);

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                Entry entry = _active[i];
                entry.Age += Time.deltaTime;

                if (DamageNumberRules.IsExpired(entry.Preset, entry.Age))
                {
                    Release(i);
                    continue;
                }

                float alpha = DamageNumberRules.AlphaAt(entry.Preset, entry.Age);
                Color color = entry.BaseColor;
                color.a = alpha;
                entry.Text.color = color;

                // 曲线缩放（UI juice 与 UiMotion.Punch 同口径：允许瞬时非整数缩放）。
                float scale = entry.DamageScale * DamageNumberRules.ScaleAt(entry.Preset, entry.Age);
                entry.Rect.localScale = new Vector3(scale, scale, 1f);

                if (camera == null)
                {
                    entry.Text.enabled = false;
                    continue;
                }

                Vector3 world = entry.Origin + DamageNumberRules.OffsetAt(
                    entry.Preset, entry.Age, entry.Direction, entry.Jitter);
                Vector3 screen = camera.WorldToScreenPoint(world);

                if (screen.z <= 0f)
                {
                    entry.Text.enabled = false;
                    continue;
                }

                entry.Text.enabled = true;

                // 画布 = 屏幕 ÷ scaleFactor；锚在左下角 → 直接 anchoredPosition，整数吸附保像素。
                entry.Rect.anchoredPosition = new Vector2(
                    Mathf.Round(screen.x / unit),
                    Mathf.Round(screen.y / unit));
            }
        }

        void Release(int index)
        {
            Entry entry = _active[index];
            _active.RemoveAt(index);
            entry.Text.gameObject.SetActive(false);
            Stack<TextMeshProUGUI> pool = entry.Preset.Kind == DamageNumberKind.Crit ? _critPool : _normalPool;
            pool.Push(entry.Text);
        }

        PirateBase FindPirate(int pirateId)
        {
            if (_battle == null)
                return null;

            IReadOnlyList<PirateBase> all = _battle.AllPirates;
            for (int i = 0; i < all.Count; i++)
            {
                PirateBase pirate = all[i];
                if (pirate != null && pirate.PirateId == pirateId)
                    return pirate;
            }

            return null;
        }
    }
}
