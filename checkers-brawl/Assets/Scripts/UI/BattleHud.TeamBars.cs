using System;
using System.Collections;
using System.Collections.Generic;
using CheckersBrawl.Campaign;
using CheckersBrawl.Core;
using CheckersBrawl.CrewManagement;
using CheckersBrawl.Audio;
using CheckersBrawl.Battle;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// 战斗 HUD 的**顶栏双队血条**分区（<see cref="BattleHud"/> 的 partial 之一）：
    /// 视图子结构（TeamBarView/UnitSegmentView/UnitPipView）、装配自检、运行时段/pip 刷新、
    /// 单位头顶血条挂接与 28 帧血量比例口径。
    /// </summary>
    public sealed partial class BattleHud
    {
        /// <summary>血条总帧数（28 帧，长度 = 1 + ceil(27·hp/max)；<b>【提案/待定】</b>）。</summary>
        const int HealthBarFrames = 28;

        /// <summary>每队最多段数（当前关卡上限 6v6；装配侧按此建段）。</summary>
        const int MaxSegmentsPerTeam = 6;

        // ------------------------------------------------------------------
        // 视图子结构（装配脚本按字段名回写）
        // ------------------------------------------------------------------

        /// <summary>顶栏一队的合成血条（段容器 + pip 容器）。</summary>
        [Serializable]
        public sealed class TeamBarView
        {
            public GameObject root;
            public RectTransform segmentRoot;
            public RectTransform pipRoot;
            public UnitSegmentView[] segments = new UnitSegmentView[MaxSegmentsPerTeam];
            public UnitPipView[] pips = new UnitPipView[MaxSegmentsPerTeam];
        }

        /// <summary>一名单位的血条段（fill + 白色残影 ghost）。</summary>
        [Serializable]
        public sealed class UnitSegmentView
        {
            public GameObject root;
            public Image fill;
            public Image ghost;
        }

        /// <summary>一名单位的 pip（文字占位：存活空格 / 阵亡「×」+ 彩色格底）。</summary>
        [Serializable]
        public sealed class UnitPipView
        {
            public GameObject root;
            public TextMeshProUGUI label;
            public Image frame;

            /// <summary>
            /// 点击跳转（装配器建 Button 写进场景；运行时 <see cref="BuildOneTeamBar"/> 绑回调）。
            /// 点击 = 相机对焦该单位。
            /// </summary>
            public Button button;

            /// <summary>阵亡标记（写入阵亡文案时同步置位；幂等判断判位不比对文案）。</summary>
            public bool isDead;
        }


        /// <summary>段索引 → 单位（两队各一份）。</summary>
        readonly Dictionary<int, CrewBase> _crewBySegment = new Dictionary<int, CrewBase>();

        /// <summary>双队血条是否接好（段 + pips 全链）。</summary>
        public bool HasTeamBarWiring
        {
            get
            {
                return TeamBarWired(teamBarRed) && TeamBarWired(teamBarBlue);
            }
        }

        static bool TeamBarWired(TeamBarView bar)
        {
            if (bar == null || bar.root == null || bar.segmentRoot == null || bar.pipRoot == null)
                return false;
            if (bar.segments == null || bar.segments.Length != MaxSegmentsPerTeam)
                return false;
            if (bar.pips == null || bar.pips.Length != MaxSegmentsPerTeam)
                return false;

            for (int i = 0; i < MaxSegmentsPerTeam; i++)
            {
                UnitSegmentView segment = bar.segments[i];
                if (segment == null || segment.root == null || segment.fill == null || segment.ghost == null)
                    return false;
                UnitPipView pip = bar.pips[i];
                if (pip == null || pip.root == null || pip.label == null || pip.frame == null
                    || pip.button == null)
                    return false;
            }
            return true;
        }



        // ------------------------------------------------------------------
        // 顶栏双队血条（段 = 存活单位；pip = 单位状态方块）
        // ------------------------------------------------------------------

        void BuildTeamBars()
        {
            _crewBySegment.Clear();

            if (battle == null)
                return;

            BuildOneTeamBar(teamBarRed, battle.GetTeam(0), 0);
            BuildOneTeamBar(teamBarBlue, battle.GetTeam(1), 1);
        }

        void BuildOneTeamBar(TeamBarView bar, BattleTeam team, int teamIndex)
        {
            if (bar == null)
                return;

            int count = 0;
            if (team != null)
            {
                var characters = team.Characters;
                // 分段是装配期按 MaxSegmentsPerTeam 预建的：超编时多出的单位没有段，必须吵醒装配侧。
                if (characters.Count > MaxSegmentsPerTeam)
                    Log.Warn("[BattleHud] 队伍人数 " + characters.Count + " 超过血条段数上限 "
                             + MaxSegmentsPerTeam + "，多出的单位不会出现在顶栏血条（检查关卡编队或扩段数）。");
                for (int i = 0; i < characters.Count && count < MaxSegmentsPerTeam; i++)
                {
                    CrewBase crew = characters[i];
                    if (crew == null)
                        continue;

                    int slot = count;
                    _crewBySegment[SegmentKey(teamIndex, slot)] = crew;

                    UnitSegmentView segment = bar.segments != null && slot < bar.segments.Length
                        ? bar.segments[slot]
                        : null;
                    if (segment != null && segment.root != null)
                    {
                        segment.root.SetActive(true);
                        // 段填充贴图（红/蓝队档）在装配期定死，运行时只推比例——
                        // 不给 fill 乘队色（像素件禁令）。
                        if (segment.ghost != null)
                            _motion.SnapFillPair(segment.fill, segment.ghost,
                                crew.Alive ? HealthRatio(crew.Health, crew.MaxHealth) : 0f);
                    }

                    UnitPipView pip = bar.pips != null && slot < bar.pips.Length ? bar.pips[slot] : null;
                    if (pip != null && pip.root != null)
                    {
                        pip.root.SetActive(true);
                        bool alive = crew.Alive;
                        SetPipDimmed(pip.root, !alive);
                        if (pip.frame != null)
                        {
                            pip.frame.sprite = PawnPortraitAnimator.GetOrCreateMiniPawnSprite(teamIndex);
                            pip.frame.color = Color.white;
                        }
                        if (pip.label != null)
                        {
                            // 存活 = 空格（显示微型棋子小图标），阵亡 = 「×」压暗。
                            pip.label.text = alive ? string.Empty : UiStrings.DeadMark;
                            pip.label.color = alive
                                ? (Color)PixelSkin.PaperWhite
                                : UiSkin.WithAlpha(UiSkin.DeadGray, 0.9f);
                            pip.isDead = !alive;
                        }
                    }

                    // 点击跳转：BuildTeamBars 可能随战斗重启多次进入，先清后绑保幂等
                    //（lambda 序列化不进场景，监听只能运行时挂——装配器只负责建 Button 组件）。
                    if (pip != null && pip.button != null)
                    {
                        int capturedSlot = slot;
                        pip.button.onClick.RemoveAllListeners();
                        pip.button.onClick.AddListener(() => OnPipClicked(teamIndex, capturedSlot));
                    }

                    count++;
                }
            }

            // 隐藏多余段 / pips。
            for (int i = count; i < MaxSegmentsPerTeam; i++)
            {
                if (bar.segments != null && i < bar.segments.Length && bar.segments[i] != null
                    && bar.segments[i].root != null)
                    bar.segments[i].root.SetActive(false);
                if (bar.pips != null && i < bar.pips.Length && bar.pips[i] != null
                    && bar.pips[i].root != null)
                    bar.pips[i].root.SetActive(false);
            }

            // 段按实际人数重排：每单位一段**标准段长**,条总长 = 两端 inset + n×段长
            // + (n-1)×缝,随人数伸缩（固定缘不动:红条 pivot 右 / 蓝条 pivot 左,向各自
            // 外侧伸展）。标准段长 33 画布像素;公式与 BattleHudBuilder.BuildOneTeamBar
            // 同式,常量同源（Editor 侧 BattleHudZones.TeamBarSegmentLength/SegmentGap/SegmentInset）
            // ——改一处必改两处。
            if (count > 0 && bar.segments != null && bar.segmentRoot != null)
            {
                float segmentWidth = Mathf.Floor(SegmentLength);
                float trackWidth = 2f * SegmentInset + count * segmentWidth + (count - 1) * SegmentGap;
                bar.segmentRoot.sizeDelta = new Vector2(trackWidth, bar.segmentRoot.sizeDelta.y);
                for (int i = 0; i < count && i < bar.segments.Length; i++)
                {
                    var rect = bar.segments[i] != null
                        ? bar.segments[i].root.transform as RectTransform
                        : null;
                    if (rect == null)
                        continue;

                    rect.sizeDelta = new Vector2(segmentWidth, rect.sizeDelta.y);
                    rect.anchoredPosition = new Vector2(SegmentInset + i * (segmentWidth + SegmentGap), 0f);
                }
            }

            // pips 容器同步按实际人数缩宽（与 BattleHudBuilder 同源=8/2）：
            // 红方 pivot(1,1) 贴 -80、蓝方 pivot(0,1) 贴 +80，缩宽后双侧以小地图中轴严格镜像对称。
            if (count > 0 && bar.pipRoot != null)
            {
                float pipWidth = count * PipSize + (count - 1) * PipGap;
                bar.pipRoot.sizeDelta = new Vector2(pipWidth, bar.pipRoot.sizeDelta.y);
            }
        }

    /// <summary>段间距 / 段区**两端**内边距（画布像素；与 BattleHudBuilder 同源=1——
    /// 平涂槽 1 格缝即分段读感，两端各缩 1 露暗槽）。</summary>
    const float SegmentGap = 1f;
    const float SegmentInset = 1f;

    /// <summary>标准段长 33 画布像素（每单位一段）；
    /// 与 Editor 侧 BattleHudZones.TeamBarSegmentLength 同源。</summary>
    const float SegmentLength = 33f;

    const float PipSize = 8f;
    const float PipGap = 2f;

        /// <summary>阵亡 pip 压暗：CanvasGroup alpha（不烘黑图、不给像素件乘色）。</summary>
        static void SetPipDimmed(GameObject pipRoot, bool dimmed)
        {
            if (pipRoot == null)
                return;

            var group = pipRoot.GetComponent<CanvasGroup>();
            if (group != null)
                group.alpha = dimmed ? 0.55f : 1f;
        }

        static int SegmentKey(int teamIndex, int slot) => teamIndex * 100 + slot;

        /// <summary>
        /// 点击血条下的角色方块：**相机跳到对应单位**（发既有 <c>BattleEvents.CameraFocusRequested</c>
        /// 频道，<c>BattleCameraDriver</c> 接管切特写）。
        ///
        /// 【为什么只对焦、不调 <c>battle.SelectCharacter</c>】选中是瞄准链的状态（本队存活 +
        /// 行动阶段才有意义）；点敌方或阵亡单位的方块只是"看一眼"，走选中会把对方单位写进
        /// 本队选中状态、污染投掷流程。对焦是无状态的观察动作，两条语义不混。
        /// </summary>
        void OnPipClicked(int teamIndex, int slot)
        {
            if (!_crewBySegment.TryGetValue(SegmentKey(teamIndex, slot), out CrewBase crew)
                || crew == null)
                return;

            EventBus.Publish(BattleEvents.CameraFocusRequested, crew.transform);

            TeamBarView bar = teamIndex == 0 ? teamBarRed : teamBarBlue;
            UnitPipView pip = bar != null && bar.pips != null && slot < bar.pips.Length
                ? bar.pips[slot]
                : null;
            if (_motion != null && pip != null && pip.frame != null)
                _motion.Punch(pip.frame, UiMotionRules.PunchSeconds);   // 点击反馈（像素件不做变色过渡）
        }

        /// <summary>全量刷两队（回合切换时）。</summary>
        void RefreshTeamBars()
        {
            if (battle == null)
                return;

            RefreshOneTeam(teamBarRed, 0);
            RefreshOneTeam(teamBarBlue, 1);
        }

        void RefreshOneTeam(TeamBarView bar, int teamIndex)
        {
            if (bar == null)
                return;

            for (int slot = 0; slot < MaxSegmentsPerTeam; slot++)
            {
                if (!_crewBySegment.TryGetValue(SegmentKey(teamIndex, slot), out CrewBase crew)
                    || crew == null)
                    continue;

                ApplySegmentHealth(bar, slot, crew.Alive ? crew.Health : 0, crew.MaxHealth);
                if (!crew.Alive)
                    MarkPipDead(teamIndex, crew.CrewId);   // 幂等（已死跳过）
            }
        }

        /// <summary>按事件更新单段（受击 / 死亡）。</summary>
        void UpdateUnitSegment(int teamIndex, int crewId, int health, int maxHealth)
        {
            TeamBarView bar = teamIndex == 0 ? teamBarRed : teamBarBlue;
            if (bar == null)
                return;

            for (int slot = 0; slot < MaxSegmentsPerTeam; slot++)
            {
                if (!_crewBySegment.TryGetValue(SegmentKey(teamIndex, slot), out CrewBase crew)
                    || crew == null || crew.CrewId != crewId)
                    continue;

                ApplySegmentHealth(bar, slot, health > 0 ? health : 0, maxHealth);
                return;
            }
        }

        void ApplySegmentHealth(TeamBarView bar, int slot, int health, int maxHealth)
        {
            UnitSegmentView segment = bar.segments != null && slot < bar.segments.Length
                ? bar.segments[slot]
                : null;
            if (segment == null)
                return;

            float ratio = HealthRatio(health, maxHealth);
            if (_motion != null)
                _motion.SetFillPairTarget(segment.fill, segment.ghost, ratio);
            else if (segment.fill != null)
                segment.fill.rectTransform.anchorMax = new Vector2(ratio, 1f);
        }

        void MarkPipDead(int teamIndex, int crewId)
        {
            TeamBarView bar = teamIndex == 0 ? teamBarRed : teamBarBlue;
            if (bar == null)
                return;

            for (int slot = 0; slot < MaxSegmentsPerTeam; slot++)
            {
                if (!_crewBySegment.TryGetValue(SegmentKey(teamIndex, slot), out CrewBase crew)
                    || crew == null || crew.CrewId != crewId)
                    continue;

                UnitPipView pip = bar.pips != null && slot < bar.pips.Length ? bar.pips[slot] : null;
                if (pip == null)
                    return;

                bool alreadyDead = pip.isDead;
                if (alreadyDead)
                    return;

                SetPipDimmed(pip.root, true);
                if (pip.label != null)
                {
                    pip.label.text = UiStrings.DeadMark;
                    pip.label.color = UiSkin.WithAlpha(UiSkin.DeadGray, 0.9f);
                    pip.isDead = true;
                }
                if (_motion != null && pip.frame != null)
                    _motion.Punch(pip.frame, UiMotionRules.PunchSeconds);
                return;
            }
        }

        // 血量读数只走顶栏合成血条；不在单位头顶挂世界空间血条（非像素件）。

        // ------------------------------------------------------------------
        // 血量比例（28 帧口径，【提案/待定】）
        // ------------------------------------------------------------------

        /// <summary>长度 = 1 + ceil(27·hp/max)，折算 0-1。</summary>
        public static float HealthRatio(int health, int maxHealth)
        {
            if (maxHealth <= 0 || health <= 0)
                return 0f;

            int frames = 1 + Mathf.CeilToInt(27f * Mathf.Clamp(health, 0, maxHealth) / maxHealth);
            return Mathf.Clamp01((float)frames / HealthBarFrames);
        }
    }
}
