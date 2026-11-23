using System.Collections.Generic;
using PirateCrew.Battle;
using PirateCrew.Core;
using UnityEngine;

namespace PirateCrew.Fx
{
    /// <summary>
    /// 伤害数字生成器：订阅 <c>crew_damaged</c>，按 dnfx-godot `05-modern-indie` 的
    /// Stardew Valley 弹跳口径，在世界空间弹**程序化 8×8 粗体点阵数字**（billboard sprite），
    /// 随像素化管线一起被像素化。
    ///
    /// 【表现口径】
    ///   · 出字点 = 角色原点 + 1.5 世界单位（命中点≈胸口 0.9 + 基础高度 0.6）；
    ///   · 起跳 5.5–6.2 px/帧、重力 0.4 px/帧²、水平 -1/0/+1 px/帧；
    ///   · 碰停靠线（出字点高度）反弹 ×2/3、横速减半，最多 2 次；停 0.4s 后淡出；
    ///   · 离停靠线越高字越大（1–2 倍）；整条数字跟随目标（命中后移动/击退不脱节）；
    ///   · 世界坐标按像素网格吸附（round 到 0.04 世界单位）。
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
            public PirateBase Target;
            public Vector3 Origin;
            public Vector3 LastTargetPosition;
            public DamageNumberMotion Motion;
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
            spawner.Initialize(battle != null ? battle.BattleCamera : null);
            EventBus.Subscribe(BattleEvents.CrewDamaged, spawner.OnCrewDamaged);
            _instance = spawner;
            return spawner;
        }

        /// <summary>注入投影相机（实验室/调试场景直接调用；战斗内由 Install 自动注入）。</summary>
        public void Initialize(Camera camera)
        {
            _camera = camera;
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
                pirate,
                pirate.transform.position + Vector3.up * SpawnHeight,
                damaged.Damage,
                damaged.MaxHealth,
                // 种子 = 角色 id + 结算后血量：同一次命中的起跳速度/方向稳定可复现。
                seed: damaged.PirateId * 397 + damaged.Health);
        }

        /// <summary>在世界点弹一个伤害数字（供后续治疗/调试直接复用）。</summary>
        public void Spawn(PirateBase target, Vector3 worldPosition, float damage, int maxHealth, int seed)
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

            _active.Add(new Entry
            {
                Object = go,
                Renderer = renderer,
                Target = target,
                Origin = worldPosition,
                LastTargetPosition = target != null ? target.transform.position : worldPosition,
                Motion = DamageNumberRules.Launch(seed),
            });
        }

        /// <summary>
        /// 取（文本 + 档位）对应的点阵 sprite（带缓存，上限 64；超出销毁最老一张）。
        /// sprite 高度 = 基础高度 × 档位倍率（ppu 反推）；运动缩放只走 transform.localScale。
        /// </summary>
        Sprite GetSprite(string text, DamageTier tier)
        {
            string key = text + "|" + (int)tier;
            if (_spriteCache.TryGetValue(key, out Sprite cached) && cached != null)
                return cached;

            // 美术 = pixelfx damage-number 的 drawWord 质感（红渐变/受光边/暗边/描边/投影）。
            Color32[] pixels = DamageNumberArt.Render(text, DamageNumberRules.ArtScale, out int w, out int h);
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
                new Vector2(0.5f, 0f),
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

            float dt = Time.deltaTime;

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                Entry entry = _active[i];

                // 跟随目标：把目标位移叠加到出字点（命中后移动/击退不脱节）。
                if (entry.Target != null)
                {
                    Vector3 targetPosition = entry.Target.transform.position;
                    entry.Origin += targetPosition - entry.LastTargetPosition;
                    entry.LastTargetPosition = targetPosition;
                }

                entry.Motion.Step(dt);
                if (entry.Motion.Expired)
                {
                    DestroyEntry(i);
                    continue;
                }

                // 世界坐标按像素网格吸附，保住像素字的整数像素观感。
                Vector3 raw = entry.Origin + new Vector3(
                    entry.Motion.X, entry.Motion.Y + entry.Motion.Lift, 0f);
                float grid = DamageNumberRules.WorldPerPixel;
                entry.Object.transform.position = new Vector3(
                    Mathf.Round(raw.x / grid) * grid,
                    Mathf.Round(raw.y / grid) * grid,
                    raw.z);

                // 世界空间 billboard：与世界相机同朝向。
                if (_camera != null)
                    entry.Object.transform.rotation = _camera.transform.rotation;

                // 弹簧缩放 + 落地压扁/下落拉伸（pixelfx damage-number 同款）。
                entry.Object.transform.localScale = new Vector3(
                    entry.Motion.ScaleX, entry.Motion.ScaleY, 1f);

                Color color = Color.white;
                color.a = entry.Motion.Alpha;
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
