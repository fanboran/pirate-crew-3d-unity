using System.Collections.Generic;
using NUnit.Framework;
using CheckersBrawl.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.Tests.UI
{
    /// <summary>
    /// 战斗 HUD 的防撞契约：折叠后的 <c>BattleRig.prefab</c> 里，同屏可见的顶层部件在布局档（960×540、
    /// 1366×768 的 2×、1080p 的 3×）下两两不相叠；降级档（1080p 的 4×，玩家调高时已被告知可读性下降）
    /// 只要求可点件之间不相叠、可点件都落在画布内——指示件相叠不算事故。烘焙自检只告警，这里落成会红的断言。
    /// </summary>
    public sealed class HudLayoutTiersTests
    {
        const string RigPrefab = "Assets/Prefabs/CheckersBrawl/Battle/BattleRig.prefab";
        const string CanvasPath = "BattleCanvas";

        static CanvasTier[] Tiers => CanvasTiers.All;

        [Test]
        public void TopParts_DoNotOverlapPerTierRule([ValueSource(nameof(Tiers))] CanvasTier tier)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(RigPrefab);
            try
            {
                Transform canvas = root.transform.Find(CanvasPath);
                Assert.IsNotNull(canvas, "预制体里找不到 " + CanvasPath);

                var parts = new List<RectTransform>();
                HudOverlapRules.CollectTopParts(canvas.Find("HudLayout"), parts);
                HudOverlapRules.CollectTopParts(canvas, parts);

                Vector2 referenceSize = new Vector2(tier.Width, tier.Height);
                List<string> overlaps = HudOverlapRules.FindOverlaps(parts, referenceSize);
                if (!tier.Strict)
                {
                    // 降级档：只留「两边都可点」的相叠对。
                    overlaps.RemoveAll(pair => !IsClickablePair(parts, pair));
                }

                Assert.IsEmpty(overlaps, tier.Name + " 下 HUD 顶层部件相叠：" + string.Join("；", overlaps));

                // 可点件在每一档都必须够得着（整只在画布内）。
                foreach (RectTransform part in parts)
                {
                    if (!IsClickable(part))
                        continue;

                    Assert.IsTrue(HudOverlapRules.Inside(HudOverlapRules.FromRectTransform(part, referenceSize), tier),
                        tier.Name + " 下可点件出画布：" + part.name);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static bool IsClickablePair(List<RectTransform> parts, string pair)
        {
            int cut = pair.IndexOf(" × ", System.StringComparison.Ordinal);
            RectTransform a = parts.Find(p => p.name == pair.Substring(0, cut));
            RectTransform b = parts.Find(p => p.name == pair.Substring(cut + 3));
            return IsClickable(a) && IsClickable(b);
        }

        /// <summary>"可点" = 有可交互、且目标图开射线（真能接住点击）的 Selectable。
        /// 提示盘 / 状态钮这类纯指示件虽然挂了按钮皮，但 Image 关了 raycast，不算可点件。</summary>
        static bool IsClickable(RectTransform part)
        {
            if (part == null)
                return false;

            foreach (Selectable selectable in part.GetComponentsInChildren<Selectable>(true))
            {
                if (!selectable.IsInteractable())
                    continue;

                Graphic target = selectable.targetGraphic;
                if (target != null && target.raycastTarget)
                    return true;
            }

            return false;
        }
    }
}
