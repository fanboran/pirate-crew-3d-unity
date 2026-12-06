// CloudSeaLife 的 停栖海鸥状态与摆动 分片。
// 入口与契约见 CloudSeaLife.cs。

using UnityEngine;

namespace CheckersBrawl.SceneArt.CloudSea
{
    public sealed partial class CloudSeaLife
    {
        PerchGullState BuildPerchGull(Transform child)
        {
            float amplitude = Range(perchAmplitudeMin, perchAmplitudeMax);
            float period = Mathf.Max(0.5f, Range(perchPeriodMin, perchPeriodMax));
            return new PerchGullState
            {
                transform = child,
                // 脚底即原点：纯旋转组合，脚底顶点不动（原点契约由 FBX 侧保证）。
                baseRotation = child.localRotation,
                amplitude = amplitude,
                frequency = Mathf.PI * 2f / period,
                yawRatio = 0.7f,
                rollRatio = 0.5f,
                yawDetune = 1.13f,
                rollDetune = 0.87f,
                phasePitch = Range(0f, Mathf.PI * 2f),
                phaseYaw = Range(0f, Mathf.PI * 2f),
                phaseRoll = Range(0f, Mathf.PI * 2f),
            };
        }

        // ---- 停栖鸥 ----

        static void TickPerch(PerchGullState p, float dt)
        {
            p.time += dt;
            float pitch = p.amplitude * Mathf.Sin(p.time * p.frequency + p.phasePitch);
            float yaw = p.amplitude * p.yawRatio * Mathf.Sin(p.time * p.frequency * p.yawDetune + p.phaseYaw);
            float roll = p.amplitude * p.rollRatio * Mathf.Sin(p.time * p.frequency * p.rollDetune + p.phaseRoll);
            p.transform.localRotation = p.baseRotation * Quaternion.Euler(roll, yaw, pitch);
        }
    }
}
