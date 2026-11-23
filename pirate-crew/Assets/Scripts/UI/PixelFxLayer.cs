using System.Collections.Generic;
using PirateCrew.Battle;
using PirateCrew.Core;
using PirateCrew.Fx;
using UnityEngine;

namespace PirateCrew.UI
{
    /// <summary>
    /// pixelfx 素材的表现层：把「生成管线产出的精灵表」在战斗里放出来。
    ///
    /// 【管线闭环】<c>node tools/render.mjs &lt;effect&gt; --sheet</c> →
    /// <c>Assets/Art/Textures/Pixel/Fx/Resources/PixelFx/**</c>（像素目录，导入后 Point/无 mip）
    /// → <see cref="Resources.Load"/> → <see cref="PixelFxSheet"/> 切帧
    /// → <see cref="PixelFxPlayer"/> 按 fps 播放。
    ///
    /// 【接线】由 <see cref="BattleHud"/> 在 Awake 里创建（运行期只造内容，不触折叠态场景）：
    ///   · <c>projectile_detonated</c> → 爆心播 <c>small-explosion</c>；
    ///   · <c>crew_damaged</c> → 受击者头顶播 <c>hit-spark</c>（暴击按伤害比例放大）。
    /// 素材缺失时只告警一次并安静降级，不影响战斗。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PixelFxLayer : MonoBehaviour
    {
        const string ExplosionSheet = "PixelFx/explosions/small-explosion";
        const string HitSparkSheet = "PixelFx/impacts/hit-spark";

        const float ExplosionWorldHeight = 4.2f;
        const float HitSparkWorldHeight = 1.2f;

        sealed class SheetAsset
        {
            public Sprite[] Sprites;
            public float Fps;
            public bool Loop;
        }

        static PixelFxLayer _instance;

        BattleController _battle;
        readonly Dictionary<string, SheetAsset> _cache = new Dictionary<string, SheetAsset>();
        readonly HashSet<string> _warned = new HashSet<string>();

        public static PixelFxLayer Install(BattleController battle)
        {
            if (_instance != null)
                return _instance;

            var go = new GameObject("PixelFxLayer");
            var layer = go.AddComponent<PixelFxLayer>();
            layer._battle = battle;
            layer.Subscribe();
            _instance = layer;
            return layer;
        }

        void Subscribe()
        {
            EventBus.Subscribe(BattleEvents.ProjectileDetonated, OnProjectileDetonated);
            EventBus.Subscribe(BattleEvents.CrewDamaged, OnCrewDamaged);
        }

        void OnDestroy()
        {
            EventBus.Unsubscribe(BattleEvents.ProjectileDetonated, OnProjectileDetonated);
            EventBus.Unsubscribe(BattleEvents.CrewDamaged, OnCrewDamaged);
            if (_instance == this)
                _instance = null;
        }

        void OnProjectileDetonated(ProjectileDetonatedPayload detonated)
        {
            PlayAt(ExplosionSheet, detonated.Position + Vector3.up * 0.15f, ExplosionWorldHeight);
        }

        void OnCrewDamaged(CrewDamagedPayload damaged)
        {
            if (damaged.Damage <= 0.01f)
                return;

            PirateBase pirate = FindPirate(damaged.PirateId);
            if (pirate == null)
                return;

            float ratio = damaged.MaxHealth > 0f ? Mathf.Clamp01(damaged.Damage / damaged.MaxHealth) : 0f;
            PlayAt(HitSparkSheet,
                pirate.transform.position + Vector3.up * 0.9f,
                HitSparkWorldHeight * (1f + 0.8f * ratio));
        }

        /// <summary>在世界点播一个 pixelfx 精灵表（资源路径相对 Resources，无扩展名）。</summary>
        public void PlayAt(string resourcePath, Vector3 worldPosition, float worldHeight)
        {
            SheetAsset asset = GetOrLoad(resourcePath);
            if (asset == null)
                return;

            var go = new GameObject("PixelFx_" + resourcePath);
            go.transform.position = worldPosition;
            go.transform.rotation = Quaternion.identity;

            var player = go.AddComponent<PixelFxPlayer>();
            player.Play(asset.Sprites, asset.Fps, asset.Loop, worldHeight, Color.white);
        }

        SheetAsset GetOrLoad(string resourcePath)
        {
            if (_cache.TryGetValue(resourcePath, out SheetAsset cached))
                return cached;

            var texture = Resources.Load<Texture2D>(resourcePath);
            var json = Resources.Load<TextAsset>(resourcePath);
            if (texture == null || json == null)
            {
                if (_warned.Add(resourcePath))
                {
                    Log.Warn("[PixelFxLayer] 素材缺失：" + resourcePath
                             + "（PNG/JSON 应位于 Assets/Art/Textures/Pixel/Fx/Resources/PixelFx/ 下，"
                             + "由 node tools/render.mjs <effect> --sheet 生成）");
                }

                _cache[resourcePath] = null;
                return null;
            }

            PixelFxSheet sheet = PixelFxSheet.Parse(json.text);
            if (sheet == null)
            {
                if (_warned.Add(resourcePath))
                    Log.Warn("[PixelFxLayer] JSON 解析失败：" + resourcePath);
                _cache[resourcePath] = null;
                return null;
            }

            // 切图 ppu = 帧高：sprite 高 = 1 世界单位，播放时用 localScale 定实际尺寸。
            Sprite[] sprites = sheet.CreateSprites(texture, sheet.FrameHeight);
            var asset = new SheetAsset
            {
                Sprites = sprites,
                Fps = sheet.Fps,
                Loop = sheet.Loop,
            };
            _cache[resourcePath] = asset;
            return asset;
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
