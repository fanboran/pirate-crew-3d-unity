using System;
using System.Collections.Generic;

namespace CheckersBrawl.Audio
{
    /// <summary>只读已导入的正式片段。不读取外部磁盘、不拷贝、不生成素材。</summary>
    internal static class AudioClipLookup
    {
        // 保留现有正式录音的文件命名契约。变奏是否存在由加载结果决定。
        internal static int VariantCount(SfxId id)
        {
            switch (id)
            {
                case SfxId.ThrowWhoosh:
                    return 4;
                case SfxId.Explosion:
                case SfxId.FleshHit:
                case SfxId.CrewDown:
                    return 3;
                case SfxId.WoodCrack:
                    return 2;
                default:
                    return 1;
            }
        }

        internal static T[] Load<T>(SfxId id, System.Func<string, T> readClip) where T : class
        {
            string stem = SfxCatalog.AssetLoadPrefix + SfxCatalog.AssetFileName(id);
            T main = readClip(stem);
            int count = VariantCount(id);
            if (count == 1)
                return main != null ? new[] { main } : Array.Empty<T>();

            List<T> clips = main != null ? new List<T>(count) { main } : null;
            for (int i = 2; i <= count; i++)
            {
                T clip = readClip(stem + "_" + i);
                if (clip == null)
                    continue;

                if (clips == null)
                    clips = new List<T>(count);
                clips.Add(clip);
            }

            return clips != null ? clips.ToArray() : Array.Empty<T>();
        }
    }
}
