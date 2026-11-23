// 伤害数字独立预览采样器：直接引用本仓 DamageNumberRules/DamageNumberArt 源码，
// 输出逐帧运动数据 + pixelfx 质感贴图（base64 RGBA，SetPixels32 约定），不启动 Unity。
using System.Text.Json;
using PirateCrew.Fx;
using UnityEngine;

readonly record struct Hit(float T, float Damage, int MaxHealth, int Seed);

static class Program
{
    static void Main()
    {
        Hit[] hits =
        {
            new(0.20f, 12f, 100, 7),
            new(1.00f, 20f, 100, 19),
            new(1.80f, 60f, 100, 31),
        };

        const float fps = 30f;
        const float duration = 3.2f;
        const float simDt = 1f / 120f;
        int frameCount = Mathf.CeilToInt(duration * fps);

        var textures = new Dictionary<string, object>();
        foreach (Hit hit in hits)
        {
            string text = DamageNumberRules.Label(hit.Damage);
            DamageTier tier = DamageNumberRules.TierFor(hit.Damage, hit.MaxHealth);
            string key = text + "|" + (int)tier;
            if (textures.ContainsKey(key))
                continue;

            Color32[] pixels = DamageNumberArt.Render(text, DamageNumberRules.ArtScale, out int w, out int h);
            var bytes = new byte[pixels.Length * 4];
            for (int i = 0; i < pixels.Length; i++)
            {
                bytes[i * 4 + 0] = pixels[i].r;
                bytes[i * 4 + 1] = pixels[i].g;
                bytes[i * 4 + 2] = pixels[i].b;
                bytes[i * 4 + 3] = pixels[i].a;
            }

            textures[key] = new
            {
                text,
                tier = (int)tier,
                w,
                h,
                worldHeight = DamageNumberRules.BaseHeight * DamageNumberRules.TierScale(tier),
                pixels = Convert.ToBase64String(bytes),
            };
        }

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

                DamageNumberMotion motion = DamageNumberRules.Launch(hit.Seed);
                int steps = Mathf.Min(Mathf.RoundToInt(age / simDt), 200);
                for (int s = 0; s < steps; s++)
                    motion.Step(simDt);
                if (motion.Expired)
                    continue;

                string text = DamageNumberRules.Label(hit.Damage);
                DamageTier tier = DamageNumberRules.TierFor(hit.Damage, hit.MaxHealth);
                numbers.Add(new
                {
                    key = text + "|" + (int)tier,
                    age,
                    hitX = 0f,
                    x = motion.X,
                    y = motion.Y + motion.Lift,
                    sx = motion.ScaleX,
                    sy = motion.ScaleY,
                    alpha = motion.Alpha,
                });
            }

            frames.Add(new { t, numbers });
        }

        File.WriteAllText("frames.json", JsonSerializer.Serialize(
            new { fps, duration, frameCount, textures, frames },
            new JsonSerializerOptions { WriteIndented = false }));
        Console.WriteLine($"frames.json: {frameCount} frames @ {fps}fps, {textures.Count} textures");
    }
}
