using System.Collections.Generic;
using System.Reflection;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.Tests.UI
{
    /// <summary>
    /// 保留烘焙件的防撞检查。顶栏在对局开始及改画幅时还会按真实地图与席位重排，
    /// 因此用运行时上半截给加载的 prefab 定尺，再验实际能点到的部件。
    /// </summary>
    public sealed class HudLayoutTiersTests
    {
        const string RigPrefab = "Assets/Prefabs/CheckersBrawl/Battle/BattleRig.prefab";
        const string LevelCatalogPath = "Assets/Data/Levels/Resources/LevelCatalog.asset";
        const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;
        static CanvasTier[] Tiers => CanvasTiers.All;

        [Test]
        public void TopParts_DoNotOverlapPerTierRule([ValueSource(nameof(Tiers))] CanvasTier tier)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(RigPrefab);
            var viewport = new GameObject("LayoutReferenceOnly", typeof(RectTransform));
            try
            {
                var canvas = root.transform.Find("BattleCanvas");
                Assert.IsNotNull(canvas);
                var layout = canvas.Find("HudLayout");
                Assert.IsNotNull(layout);
                var map = canvas.Find("MinimapPanel") as RectTransform;
                Assert.IsNotNull(map);

                var hud = root.GetComponentInChildren<BattleHud>(true);
                Assert.IsNotNull(hud);
                Assert.IsTrue(hud.HasTeamBarWiring);
                var red = Field<BattleHud.TeamBarView>(hud, "teamBarRed");
                var blue = Field<BattleHud.TeamBarView>(hud, "teamBarBlue");

                // Isolate the sizing input from Editor's actual desktop GameView. The original
                // rects/anchors/children are still the serialized ones; only normal top code can move them.
                var reference = new Vector2(tier.Width, tier.Height);
                var field = (RectTransform)viewport.transform;
                field.anchorMin = field.anchorMax = Vector2.zero;
                field.sizeDelta = reference;
                PrivateField("_fieldViewport").SetValue(hud, field);
                PrivateField("_mapFrame").SetValue(hud, map);
                var counts = Field<int[]>(hud, "_fieldCount");
                counts[0] = red.segments.Length;
                counts[1] = blue.segments.Length;

                var catalog = AssetDatabase.LoadAssetAtPath<LevelCatalog>(LevelCatalogPath);
                Assert.IsNotNull(catalog);
                Assert.IsNotEmpty(catalog.Levels);
                foreach (var level in catalog.Levels)
                {
                    Assert.IsNotNull(level);
                    var source = MinimapFramingRules.ForArena(level.Data.sizeX, level.Data.sizeZ);
                    map.sizeDelta = new Vector2(source.PanelWidth, source.PanelHeight);
                    hud.ShiftTopBand(source.TopBandShift);
                    // At these four widths and heights, both rack reservations give the same top-map
                    // height budget. The lower racks/guide stay uninitialized, as they aren't under test.
                    CallTop(hud, "FitTopMap", (float)tier.Width, (float)tier.Height, false);
                    CallTop(hud, "ArrangeSide", red, 0);
                    CallTop(hud, "ArrangeSide", blue, 1);

                    string caption = tier.Name + " / " + level.DisplayName;
                    CheckTopParts(canvas, layout, reference, tier, caption);
                    CheckSeats(red, reference, tier, caption);
                    CheckSeats(blue, reference, tier, caption);
                }
            }
            finally
            {
                Object.DestroyImmediate(viewport);
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static FieldInfo PrivateField(string name)
        {
            var field = typeof(BattleHud).GetField(name, InstanceFields);
            Assert.IsNotNull(field, "BattleHud." + name);
            return field;
        }

        static T Field<T>(BattleHud hud, string name) => (T)PrivateField(name).GetValue(hud);

        static void CallTop(BattleHud hud, string name, params object[] args)
        {
            var method = typeof(BattleHud).GetMethod(name, InstanceFields);
            Assert.IsNotNull(method, "BattleHud." + name);
            method.Invoke(hud, args);
        }

        static void CheckTopParts(Transform canvas, Transform layout, Vector2 reference, CanvasTier tier, string label)
        {
            var parts = new List<RectTransform>();
            HudOverlapRules.CollectTopParts(layout, parts);
            HudOverlapRules.CollectTopParts(canvas, parts);

            List<string> overlaps = HudOverlapRules.FindOverlaps(parts, reference);
            if (!tier.Strict) overlaps.RemoveAll(pair => !IsClickablePair(parts, pair));

            Assert.IsEmpty(overlaps, label + " 下 HUD 顶层部件相叠：" + string.Join("；", overlaps));
            foreach (RectTransform part in parts)
            {
                if (!IsClickable(part)) continue;
                var bounds = HudOverlapRules.FromRectTransform(part, reference);
                Assert.IsTrue(HudOverlapRules.Inside(bounds, tier), label + " 下可点件出画布：" + part.name + " " + bounds);
            }
        }

        static void CheckSeats(BattleHud.TeamBarView bar, Vector2 reference, CanvasTier tier, string label)
        {
            RectTransform root = bar.segmentRoot;
            var outer = HudOverlapRules.FromRectTransform(root, reference);
            var size = new Vector2(outer.XMax - outer.XMin, outer.YMax - outer.YMin);
            var boxes = new List<HudOverlapRules.Rect>();
            foreach (var seat in bar.segments)
            {
                var rect = seat.root.transform as RectTransform;
                string context = label + " / " + root.name + "/" + seat.root.name;
                Assert.IsTrue(rect.gameObject.activeSelf && IsClickable(rect), context + " 不可点");
                var local = HudOverlapRules.FromRectTransform(rect, size);
                var bounds = new HudOverlapRules.Rect(outer.XMin + local.XMin, outer.YMin + local.YMin,
                    outer.XMin + local.XMax, outer.YMin + local.YMax);
                Assert.IsTrue(HudOverlapRules.Inside(bounds, tier) && HudOverlapRules.Contains(outer, bounds),
                    context + " 座位越界 " + bounds);
                foreach (var prior in boxes)
                    Assert.IsFalse(HudOverlapRules.Intersects(prior, bounds), context + " 座位相叠");
                boxes.Add(bounds);
            }
        }

        static bool IsClickablePair(List<RectTransform> parts, string pair)
        {
            int cut = pair.IndexOf(" × ", System.StringComparison.Ordinal);
            RectTransform a = parts.Find(p => p.name == pair.Substring(0, cut));
            RectTransform b = parts.Find(p => p.name == pair.Substring(cut + 3));
            return IsClickable(a) && IsClickable(b);
        }

        static bool IsClickable(RectTransform part)
        {
            if (part == null) return false;
            foreach (Selectable selectable in part.GetComponentsInChildren<Selectable>(true))
                if (selectable.IsInteractable() && selectable.targetGraphic != null && selectable.targetGraphic.raycastTarget)
                    return true;
            return false;
        }
    }
}
