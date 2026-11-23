// 伤害跳字独立预览采样器：直接引用本仓 DamageNumberRules 源码，输出逐帧数据（不启动 Unity）。
using System.Text.Json;
using PirateCrew.Fx;
using UnityEngine;

readonly record struct Hit(float T, float Damage, DamageNumberKind Kind, int Seed);

static class Program
{
    static void Main()
    {
        // 一段演示：普通命中 → 普通命中 → 暴击（时间轴秒）。
        Hit[] hits =
        {
            new(0.20f, 12f, DamageNumberKind.Normal, 7),
            new(1.00f, 8f,  DamageNumberKind.Normal, 19),
            new(1.80f, 37f, DamageNumberKind.Crit, 31),
        };

        const float fps = 30f;
        const float duration = 2.7f;
        int frameCount = Mathf.CeilToInt(duration * fps);
        var frames = new List<object>(frameCount);

        for (int i = 0; i < frameCount; i++)
        {
            float t = i / fps;
            var numbers = new List<object>();
            foreach (Hit hit in hits)
            {
                float age = t - hit.T;
                if (age < 0f)
                    continue;

                DamageNumberPreset preset = DamageNumberRules.Preset(hit.Kind);
                if (DamageNumberRules.IsExpired(preset, age))
                    continue;

                // 与游戏内一致：载荷无方向 → 种子确定性伪随机方向 + 抖动。
                Vector3 dir = DamageNumberRules.DriftDirection(Vector3.zero, hit.Seed);
                Vector2 jitter = DamageNumberRules.Jitter(hit.Seed);
                Vector3 offset = DamageNumberRules.OffsetAt(preset, age, dir, jitter);

                numbers.Add(new
                {
                    text = DamageNumberRules.Label(hit.Damage),
                    x = offset.x,
                    y = offset.y,
                    scale = DamageNumberRules.DamageSize(hit.Damage, preset)
                            * DamageNumberRules.ScaleAt(preset, age),
                    alpha = DamageNumberRules.AlphaAt(preset, age),
                    crit = hit.Kind == DamageNumberKind.Crit,
                });
            }

            frames.Add(new { t, numbers });
        }

        var payload = new { fps, duration, frameCount, frames };
        File.WriteAllText("frames.json",
            JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = false }));
        Console.WriteLine($"frames.json: {frameCount} frames @ {fps}fps");
    }
}
