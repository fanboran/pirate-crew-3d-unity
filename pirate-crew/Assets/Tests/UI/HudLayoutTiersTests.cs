using System.Collections.Generic;
using NUnit.Framework;
using PirateCrew.UI;
using UnityEditor;
using UnityEngine;

namespace PirateCrew.Tests.UI
{
    /// <summary>
    /// 战斗 HUD 的防撞契约：折叠后的 <c>BattleRig.prefab</c> 里，同屏可见的顶层部件在每一档画布下
    /// 两两不相叠。烘焙自检只告警，这里落成会红的断言。
    /// </summary>
    public sealed class HudLayoutTiersTests
    {
        const string RigPrefab = "Assets/Prefabs/PirateCrew/Battle/BattleRig.prefab";
        const string CanvasPath = "BattleCanvas";

        static CanvasTier[] Tiers => CanvasTiers.All;

        [Test]
        public void VisibleTopParts_DoNotOverlapOnAnyTier([ValueSource(nameof(Tiers))] CanvasTier tier)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(RigPrefab);
            try
            {
                Transform canvas = root.transform.Find(CanvasPath);
                Assert.IsNotNull(canvas, "预制体里找不到 " + CanvasPath);

                var parts = new List<RectTransform>();
                HudOverlapRules.CollectTopParts(canvas.Find("HudLayout"), parts);
                HudOverlapRules.CollectTopParts(canvas, parts);

                List<string> overlaps = HudOverlapRules.FindOverlaps(parts, new Vector2(tier.Width, tier.Height));
                Assert.IsEmpty(overlaps, tier.Name + " 下 HUD 顶层部件相叠：" + string.Join("；", overlaps));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
