using System.Collections;
using CheckersBrawl.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace CheckersBrawl.Tests
{
    public sealed class UiMotionLifetimeTests
    {
        [UnityTest]
        public IEnumerator FinalUiFrameMayOutliveTheRewardCard()
        {
            var host = new GameObject("UI lifetime", typeof(UiMotion));
            var motion = host.GetComponent<UiMotion>();
            try
            {
                // 具体复现：末帧已插值到 1，协程仍停在 yield；领取重建了同一批子控件。
                yield return null;
                var card = new GameObject("Reward", typeof(RectTransform), typeof(Image));
                card.transform.SetParent(host.transform, false);
                var icon = new GameObject("Badge", typeof(RectTransform), typeof(Image));
                icon.transform.SetParent(card.transform, false);
                const float finalTick = 0.000001f;
                motion.Punch(icon.GetComponent<Image>(), finalTick);
                motion.HidePanel(card, finalTick);
                Object.Destroy(card);
                yield return null;
                yield return null;
                Assert.IsTrue(card == null && icon == null);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                Object.Destroy(host);
            }
        }
    }
}
