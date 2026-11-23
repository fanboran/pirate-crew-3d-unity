using System.Collections.Generic;
using PirateCrew.Battle;
using PirateCrew.Core;
using UnityEngine;

namespace PirateCrew.Fx
{
    /// <summary>
    /// 伤害数字生成器：订阅 <c>crew_damaged</c>，按本仓旧 <c>DamageNumberFx</c> 的口径
    /// 在世界空间弹**程序化点阵数字**（billboard sprite），随像素化管线一起被像素化。
    ///
    /// 【表现口径】（旧实现原样：世界空间 + 3×5 点阵 + 竖直上浮）
    ///   · 出字点 = 角色原点 + 1.5（命中点约胸口 0.9 + 基础高度 0.6）；
    ///   · 初始尺寸 1.25 倍 → 线性回到 1.0；上浮 1.7 世界单位；0.9s 内 alpha 1→0；
    ///   · 四档配色/字号按「伤害/最大生命」占比切（<see cref="DamageNumberRules.TierFor"/>）；
    ///   · 3×5 点阵 + 1 格描边（#2A2A2A），每字形像素 4 纹理像素，Point 过滤。
    ///
    /// 【为什么不用 TMP/UI 字体】旧实现的版权/耦合纪律：数字只依赖自绘点阵；且 Art Bible §7.2
    /// 要求世界空间文字走像素化层——billboard 在世界里，随场景一起被像素化后处理。
    /// 【接线】由 <see cref="PirateCrew.UI.BattleHud"/> 在 Awake 里创建并注入 BattleController，
    /// 不新增场景/Prefab 接线（运行期只造内容）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DamageNumberSpawner : MonoBehaviour
    {
        /// <summary>出字点相对角色原点的抬高（世界单位）：胸口 ≈0.9 + 基础高度 0.6。</summary>
        const float SpawnHeight = 1.5f;

        /// <summary>排序：压在场景物件与常规特效之上。</summary>
        const int SortingOrder = 50;

        /// <summary>同屏数字上限（超出销毁最老的一条）。</summary>
        const int MaxActive = 64;

        /// <summary>贴图缓存上限（旧 DamageNumberCache 同值 64）。</summary>
        const int MaxCachedSprites = 64;

        sealed class Entry
        {
            public GameObject Object;
            public SpriteRenderer Renderer;
            public Vector3 Origin;
            public Color BaseColor;
            public float Age;
        }

        static DamageNumberSpawner _instance;

        BattleController _battle;
        Camera _camera;
        readonly List<Entry> _active = new List<Entry>(MaxActive);
        readonly Dictionary<string, Sprite> _spriteCache = new Dictionary<string, Sprite>();
        readonly Queue<string> _cacheOrder = new Queue<string>();

        /// <summary>
        /// 由 <see cref="PirateCrew.UI.BattleHud"/> 调用：创建独立根节点（随场景卸载销毁）。
        /// 重复安装安全。
        /// </summary>
        public static DamageNumberSpawner Install(BattleController battle)
        {
            if (_instance != null)
                return _instance;

            var go = new GameObject("DamageNumberSpawner");
            var spawner = go.AddComponent<DamageNumberSpawner>();
            spawner._battle = battle;
            spawner._camera = battle != null ? battle.BattleCamera : null;
            EventBus.Subscribe(BattleEvents.CrewDamaged, spawner.OnCrewDamaged);
            _instance = spawner;
            return spawner;
        }

        void OnDestroy()
        {
            EventBus.Unsubscribe(BattleEvents.CrewDamaged, OnCrewDamaged);
            if (_instance == this)
                _instance = null;
        }

        void OnCrewDamaged(CrewDamagedPayload damaged)
        {
            PirateBase pirate = FindPirate(damaged.PirateId);
            if (pirate == null)
                return;

            Spawn(
                pirate.transform.position + Vector3.up * SpawnHeight,
                damaged.Damage,
                damaged.MaxHealth);
        }

        /// <summary>在世界点弹一个伤害数字（供后续治疗/调试直接复用）。</summary>
        public void Spawn(Vector3 worldPosition, float damage, int maxHealth)
        {
            DamageTier tier = DamageNumberRules.TierFor(damage, maxHealth);
            Sprite sprite = GetSprite(DamageNumberRules.Label(damage), tier);
            if (sprite == null)
                return;

            if (_active.Count >= MaxActive)
                DestroyEntry(0);

            var go = new GameObject("DamageNumber");
            go.transform.SetParent(transform, false);
            go.transform.position = worldPosition;

            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = SortingOrder;

            Color32 fill = DamageNumberRules.TierColor(tier);
            var entry = new Entry
            {
                Object = go,
                Renderer = renderer,
                Origin = worldPosition,
                BaseColor = new Color(fill.r / 255f, fill.g / 255f, fill.b / 255f, 1f),
                Age = 0f,
            };
            renderer.color = entry.BaseColor;
            _active.Add(entry);
        }

        /// <summary>
        /// 取（文本 + 档位）对应的点阵 sprite（带缓存，上限 64；超出销毁最老一张）。
        /// sprite 高度 = 基础高度 × 档位倍率（ppu 反推），缩放只走 transform.localScale。
        /// </summary>
        Sprite GetSprite(string text, DamageTier tier)
        {
            string key = text + "|" + (int)tier;
            if (_spriteCache.TryGetValue(key, out Sprite cached) && cached != null)
                return cached;

            Color32[] pixels = DamageNumberGlyph.CreatePixels(
                text,
                DamageNumberRules.PixelsPerGlyphPixel,
                DamageNumberRules.GlyphOutline,
                DamageNumberRules.TierColor(tier),
                DamageNumberRules.OutlineColor,
                out int w, out int h);
            if (w <= 0 || h <= 0)
                return null;

            var texture = new Texture2D(w, h, TextureFormat.RGBA32, mipChain: false)
            {
                name = "DamageNumber_" + text,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);

            float worldHeight = DamageNumberRules.BaseHeight * DamageNumberRules.TierScale(tier);
            var sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, w, h),
                new Vector2(0.5f, 0.5f),
                pixelsPerUnit: h / worldHeight,
                extrude: 0,
                meshType: SpriteMeshType.FullRect);

            _spriteCache[key] = sprite;
            _cacheOrder.Enqueue(key);
            while (_cacheOrder.Count > MaxCachedSprites)
            {
                string evict = _cacheOrder.Dequeue();
                if (_spriteCache.TryGetValue(evict, out Sprite old) && old != null)
                {
                    Texture2D oldTexture = old.texture;
                    Destroy(old);
                    if (oldTexture != null)
                        Destroy(oldTexture);
                }
                _spriteCache.Remove(evict);
            }

            return sprite;
        }

        void LateUpdate()
        {
            if (_active.Count == 0)
                return;

            // 相机只在首帧缺省时兜底取一次（BattleCamera 由 BattleHud 注入的 BattleController 提供）。
            if (_camera == null && _battle != null)
                _camera = _battle.BattleCamera;

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                Entry entry = _active[i];
                entry.Age += Time.deltaTime;

                if (DamageNumberRules.IsExpired(entry.Age))
                {
                    DestroyEntry(i);
                    continue;
                }

                // 世界空间 billboard：与世界相机同朝向（旧 FxSpriteFx 同口径）。
                if (_camera != null)
                    entry.Object.transform.rotation = _camera.transform.rotation;

                entry.Object.transform.position = entry.Origin
                    + Vector3.up * DamageNumberRules.RiseAt(entry.Age);

                float size = DamageNumberRules.SizeAt(entry.Age);
                entry.Object.transform.localScale = new Vector3(size, size, 1f);

                Color color = entry.BaseColor;
                color.a = DamageNumberRules.AlphaAt(entry.Age);
                entry.Renderer.color = color;
            }
        }

        void DestroyEntry(int index)
        {
            Entry entry = _active[index];
            _active.RemoveAt(index);
            if (entry.Object != null)
                Destroy(entry.Object);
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
