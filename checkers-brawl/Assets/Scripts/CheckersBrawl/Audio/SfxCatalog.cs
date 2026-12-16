using System;

namespace CheckersBrawl.Audio
{
    /// <summary>音频槽位的播放参数，与具体录音来源解耦。</summary>
    public readonly struct SfxRecipe
    {
        /// <summary>音效 id。</summary>
        public readonly SfxId Id;

        /// <summary>总线分类。</summary>
        public readonly AudioCategory Category;

        /// <summary>一次性播放的并发预算时长（秒）。</summary>
        public readonly double DurationSeconds;

        /// <summary>是否循环（Ambient 的 Waves/Wind 为 true）。</summary>
        public readonly bool Loop;

        /// <summary>空间化模式。</summary>
        public readonly SpatialMode Spatial;

        /// <summary>默认相对音量（0–1，总线之上再做分类缩放的「素材平衡」）。</summary>
        public readonly float DefaultVolume;

        /// <summary>3D 最小距离（米）；小于它不衰减。</summary>
        public readonly float MinDistance;

        /// <summary>3D 最大距离（米）；大于它静音。</summary>
        public readonly float MaxDistance;

        public SfxRecipe(
            SfxId id,
            AudioCategory category,
            double durationSeconds,
            bool loop,
            SpatialMode spatial,
            float defaultVolume,
            float minDistance,
            float maxDistance)
        {
            Id = id;
            Category = category;
            DurationSeconds = durationSeconds;
            Loop = loop;
            Spatial = spatial;
            DefaultVolume = defaultVolume;
            MinDistance = minDistance;
            MaxDistance = maxDistance;
        }
    }

    /// <summary>音频槽位的播放参数与资源命名契约。</summary>
    public static class SfxCatalog
    {
        /// <summary>
        /// 音频资产所在 Resources 子目录名——音频域路径字符串的唯一来源：
        /// 资产根目录 <see cref="AssetFolder"/> 与运行时加载前缀 <see cref="AssetLoadPrefix"/>
        /// 都由它常量拼接派生（编译期展开，不产生运行时开销）。
        /// </summary>
        public const string AssetFolderName = "CheckersBrawlAudio";

        /// <summary>音频资产平铺目录（相对于 Unity 工程）。</summary>
        public const string AssetFolder = "Assets/Resources/" + AssetFolderName;

        /// <summary>运行时 <c>Resources.Load</c> 路径前缀＝ <see cref="AssetFolderName"/> + <c>/</c>。</summary>
        public const string AssetLoadPrefix = AssetFolderName + "/";

        /// <summary>3D 默认最小距离（米）；竞技场相机距离约 30 m（美术风格指南 §1.1）。
        /// 取 6 m：格距 2 m 下保持"同一格数处响度相同"的空间衰减。</summary>
        public const float DefaultMinDistance = 6f;

        /// <summary>3D 默认最大距离（米）：100 = 格距 2 m 下的 50 格。</summary>
        public const float DefaultMaxDistance = 100f;

        static readonly SfxRecipe[] Entries =
        {
            // ================= 战斗 =================
            new SfxRecipe(SfxId.Explosion, AudioCategory.Sfx, 1.60d, false, SpatialMode.ThreeD, 0.90f, 8f, 120f),

            new SfxRecipe(SfxId.WoodCrack, AudioCategory.Sfx, 0.60d, false, SpatialMode.ThreeD, 0.80f, 6f, 90f),

            new SfxRecipe(SfxId.FleshHit, AudioCategory.Sfx, 0.24d, false, SpatialMode.ThreeD, 0.70f, 4f, 70f),

            new SfxRecipe(SfxId.WaterSplash, AudioCategory.Sfx, 0.70d, false, SpatialMode.ThreeD, 0.75f, 6f, 100f),

            new SfxRecipe(SfxId.ThrowWhoosh, AudioCategory.Sfx, 0.42d, false, SpatialMode.TwoD, 0.65f, 4f, 80f),

            new SfxRecipe(SfxId.Bounce, AudioCategory.Sfx, 0.16d, false, SpatialMode.ThreeD, 0.60f, 4f, 60f),

            new SfxRecipe(SfxId.StoneRoll, AudioCategory.Sfx, 1.40d, false, SpatialMode.ThreeD, 0.55f, 6f, 80f),

            new SfxRecipe(SfxId.CrewDown, AudioCategory.Sfx, 0.70d, false, SpatialMode.TwoD, 0.62f, 4f, 60f),

            // ================= 环境 =================
            new SfxRecipe(SfxId.WavesLoop, AudioCategory.Ambient, 6.00d, true, SpatialMode.TwoD, 0.50f, 0f, 0f),

            new SfxRecipe(SfxId.SeagullCry1, AudioCategory.Ambient, 0.90d, false, SpatialMode.TwoD, 0.42f, 0f, 0f),

            new SfxRecipe(SfxId.SeagullCry2, AudioCategory.Ambient, 1.10d, false, SpatialMode.TwoD, 0.42f, 0f, 0f),

            new SfxRecipe(SfxId.SeagullCry3, AudioCategory.Ambient, 0.75d, false, SpatialMode.TwoD, 0.42f, 0f, 0f),

            new SfxRecipe(SfxId.WindLoop, AudioCategory.Ambient, 8.00d, true, SpatialMode.TwoD, 0.38f, 0f, 0f),

            // ================= 反馈 =================
            new SfxRecipe(SfxId.UnitSelect, AudioCategory.Sfx, 0.16d, false, SpatialMode.TwoD, 0.55f, 0f, 0f),

            new SfxRecipe(SfxId.WeaponSwitch, AudioCategory.Sfx, 0.22d, false, SpatialMode.TwoD, 0.60f, 0f, 0f),

            new SfxRecipe(SfxId.TurnStart, AudioCategory.Sfx, 0.70d, false, SpatialMode.TwoD, 0.62f, 0f, 0f),

            new SfxRecipe(SfxId.TurnEnd, AudioCategory.Sfx, 0.55d, false, SpatialMode.TwoD, 0.55f, 0f, 0f),

            new SfxRecipe(SfxId.DangerWarning, AudioCategory.Sfx, 0.60d, false, SpatialMode.TwoD, 0.66f, 0f, 0f),

            // ================= UI =================
            new SfxRecipe(SfxId.UiClick, AudioCategory.Sfx, 0.09d, false, SpatialMode.TwoD, 0.50f, 0f, 0f),

            new SfxRecipe(SfxId.UiPanelOpen, AudioCategory.Sfx, 0.36d, false, SpatialMode.TwoD, 0.50f, 0f, 0f),

            new SfxRecipe(SfxId.UiError, AudioCategory.Sfx, 0.32d, false, SpatialMode.TwoD, 0.55f, 0f, 0f),

            // ================= 结果 =================
            new SfxRecipe(SfxId.VictoryJingle, AudioCategory.Music, 4.00d, false, SpatialMode.TwoD, 0.70f, 0f, 0f),

            new SfxRecipe(SfxId.DefeatJingle, AudioCategory.Music, 3.60d, false, SpatialMode.TwoD, 0.66f, 0f, 0f),

            // ================= 环境底床 =================
            new SfxRecipe(SfxId.BedPad, AudioCategory.Ambient, 22.00d, true, SpatialMode.TwoD, 0.34f, 0f, 0f),
        };

        static readonly SfxRecipe[] ById = BuildById();

        /// <summary>全表数量。</summary>
        public static int Count => Entries.Length;

        /// <summary>按顺序访问全表（测试遍历用；不要修改返回数组内容）。</summary>
        public static SfxRecipe[] All => Entries;

        /// <summary>取某音效的播放参数；未知 id 抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
        public static SfxRecipe Get(SfxId id)
        {
            int index = (int)id;
            if (index < 0 || index >= ById.Length)
                throw new ArgumentOutOfRangeException(nameof(id), "未登记的 SfxId: " + id);
            return ById[index];
        }

        /// <summary>该槽位播放时是否循环。</summary>
        public static bool IsLoop(SfxId id)
        {
            return Get(id).Loop;
        }

        /// <summary>
        /// wav 资产文件名（不含目录与扩展名）。沿用枚举名，按分类加前缀避免跨目录重名歧义。
        /// 例：<c>AmbientWavesLoop</c>、<c>MusicVictoryJingle</c>、<c>SfxExplosion</c>。
        /// </summary>
        public static string AssetFileName(SfxId id)
        {
            return CategoryPrefix(Get(id).Category) + id.ToString();
        }

        /// <summary>分类 → 资产文件名前缀。</summary>
        public static string CategoryPrefix(AudioCategory category)
        {
            switch (category)
            {
                case AudioCategory.Ambient:
                    return "Ambient";
                case AudioCategory.Music:
                    return "Music";
                default:
                    return "Sfx";
            }
        }

        static SfxRecipe[] BuildById()
        {
            // 用 Id 的最大值 +1 建索引，保证 Get 是 O(1) 且能查出漏登记
            int max = 0;
            for (int i = 0; i < Entries.Length; i++)
            {
                int id = (int)Entries[i].Id;
                if (id > max)
                    max = id;
            }

            var table = new SfxRecipe[max + 1];
            for (int i = 0; i < table.Length; i++)
                table[i] = default; // default 的 Id 为 Explosion；下面用 seen 标记真正的漏项

            var seen = new bool[max + 1];
            for (int i = 0; i < Entries.Length; i++)
            {
                int id = (int)Entries[i].Id;
                table[id] = Entries[i];
                seen[id] = true;
            }

            // 漏登记的 id 用「零时长」标记，测试会断言全表无零时长项
            for (int i = 0; i < table.Length; i++)
            {
                if (!seen[i])
                    table[i] = new SfxRecipe((SfxId)i, AudioCategory.Sfx, 0d, false, SpatialMode.TwoD, 0f, 0f, 0f);
            }

            return table;
        }
    }
}
