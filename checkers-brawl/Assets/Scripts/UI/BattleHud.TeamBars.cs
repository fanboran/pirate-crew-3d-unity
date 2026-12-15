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
    /// 视图子结构（TeamBarView/UnitSegmentView）、装配自检、运行时分段 刷新、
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

        /// <summary>顶栏一队的合成血条（按单位分段）。</summary>
        [Serializable]
        public sealed class TeamBarView
        {
            public GameObject root;
            public RectTransform segmentRoot;
            public UnitSegmentView[] segments = new UnitSegmentView[MaxSegmentsPerTeam];
        }

        /// <summary>一名单位的血条段（fill + 白色残影 ghost）。</summary>
        [Serializable]
        public sealed class UnitSegmentView
        {
            public GameObject root;
            public Image fill;
            public Image ghost;
            public Button button;
        }


        /// <summary>段索引 → 单位（两队各一份）。</summary>
        readonly Dictionary<int, BattleUnitView> _unitBySegment = new Dictionary<int, BattleUnitView>();

        /// <summary>双队血条是否接好（填充、残影与点击定位）。</summary>
        public bool HasTeamBarWiring
        {
            get
            {
                return TeamBarWired(teamBarRed) && TeamBarWired(teamBarBlue);
            }
        }

        static bool TeamBarWired(TeamBarView bar)
        {
            if (bar == null || bar.root == null || bar.segmentRoot == null)
                return false;
            if (bar.segments == null || bar.segments.Length != MaxSegmentsPerTeam)
                return false;

            for (int i = 0; i < MaxSegmentsPerTeam; i++)
            {
                UnitSegmentView segment = bar.segments[i];
                if (segment == null || segment.root == null || segment.fill == null || segment.ghost == null || segment.button == null)
                    return false;
            }
            return true;
        }



        // ------------------------------------------------------------------
        // 顶栏双队血条（每名单位一段）
        // ------------------------------------------------------------------

        void BuildTeamBars()
        {
            _unitBySegment.Clear();

            if (!BattleApi.IsBound)
                return;

            BuildOneTeamBar(teamBarRed, BattleApi.Team(0), 0);
            BuildOneTeamBar(teamBarBlue, BattleApi.Team(1), 1);
        }

        void BuildOneTeamBar(TeamBarView bar, BattleTeamView team, int teamIndex)
        {
            if (bar == null)
                return;

            int count = 0;
            if (team.IsBound)
            {
                // 分段是装配期按 MaxSegmentsPerTeam 预建的：超编时多出的单位没有段，必须吵醒装配侧。
                if (team.UnitCount > MaxSegmentsPerTeam)
                    Log.Warn("[BattleHud] 队伍人数 " + team.UnitCount + " 超过血条段数上限 "
                             + MaxSegmentsPerTeam + "，多出的单位不会出现在顶栏血条（检查关卡编队或扩段数）。");
                for (int i = 0; i < team.UnitCount && count < MaxSegmentsPerTeam; i++)
                {
                    BattleUnitView crew = team.UnitAt(i);
                    if (!crew.IsValid)
                        continue;

                    int slot = count;
                    _unitBySegment[SegmentKey(teamIndex, slot)] = crew;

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

                    // 点击跳转：BuildTeamBars 可能随战斗重启多次进入，先清后绑保幂等
                    //（lambda 序列化不进场景，监听只能运行时挂——装配器只负责建 Button 组件）。
                    if (segment != null && segment.button != null)
                    {
                        int capturedSlot = slot;
                        segment.button.onClick.RemoveAllListeners();
                        segment.button.onClick.AddListener(() => OnSegmentClicked(teamIndex, capturedSlot));
                    }

                    count++;
                }
            }

            // 隐藏多余段。
            for (int i = count; i < MaxSegmentsPerTeam; i++)
            {
                if (bar.segments != null && i < bar.segments.Length && bar.segments[i] != null
                    && bar.segments[i].root != null)
                    bar.segments[i].root.SetActive(false);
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

        }

    /// <summary>段间距 / 段区**两端**内边距（画布像素；与 BattleHudBuilder 同源=1——
    /// 平涂槽 1 格缝即分段读感，两端各缩 1 露暗槽）。</summary>
    const float SegmentGap = 1f;
    const float SegmentInset = 1f;

    /// <summary>标准段长 33 画布像素（每单位一段）；
    /// 与 Editor 侧 BattleHudZones.TeamBarSegmentLength 同源。</summary>
    const float SegmentLength = 33f;

        static int SegmentKey(int teamIndex, int slot) => teamIndex * 100 + slot;

        /// <summary>点血条分段只移动相机，保持当前选择。</summary>
        void OnSegmentClicked(int teamIndex, int slot)
        {
            if (!_unitBySegment.TryGetValue(SegmentKey(teamIndex, slot), out BattleUnitView crew)
                || !crew.IsValid)
                return;

            EventBus.Publish(BattleEvents.CameraFocusRequested, crew.Focus);

        }

        /// <summary>全量刷两队（回合切换时）。</summary>
        void RefreshTeamBars()
        {
            if (!BattleApi.IsBound)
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
                if (!_unitBySegment.TryGetValue(SegmentKey(teamIndex, slot), out BattleUnitView crew)
                    || !crew.IsValid)
                    continue;

                ApplySegmentHealth(bar, slot, crew.Alive ? crew.Health : 0, crew.MaxHealth);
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
                if (!_unitBySegment.TryGetValue(SegmentKey(teamIndex, slot), out BattleUnitView crew)
                    || !crew.IsValid || crew.CrewId != crewId)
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
