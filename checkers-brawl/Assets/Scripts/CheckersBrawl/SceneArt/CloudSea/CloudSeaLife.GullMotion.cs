// CloudSeaLife 的 飞行海鸥轨迹 / 拍翅 / 俯冲每帧驱动 分片。
// 入口与契约见 CloudSeaLife.cs。

using UnityEngine;

namespace CheckersBrawl.SceneArt.CloudSea
{
    public sealed partial class CloudSeaLife
    {
        // ---- 飞行海鸥 ----

        /// <summary>全局俯冲调度：每 8-15s 随机挑一只不在俯冲的海鸥入水掠一次。</summary>
        void TickDiveScheduler(float dt)
        {
            if (!diveEnabled)
                return;

            _diveCountdown -= dt;
            if (_diveCountdown > 0f)
                return;

            _diveCountdown = Range(diveIntervalMin, diveIntervalMax);

            int start = _rng.Next(_gulls.Length);
            for (int k = 0; k < _gulls.Length; k++)
            {
                FlyingGullState candidate = _gulls[(start + k) % _gulls.Length];
                if (!candidate.diving)
                {
                    candidate.diving = true;
                    candidate.diveT = 0f;
                    return;
                }
            }
        }

        /// <summary>海鸥在时刻 t（含俯冲包络）的本地位置——俯冲只改这条路径的 Y 参数。</summary>
        Vector3 EvaluateGull(FlyingGullState g, float t)
        {
            float u = g.phase + g.angularSpeed * t;
            float zFreq = g.figure8 ? 2f : 1f;
            float x = g.centerX + g.radiusX * Mathf.Sin(u);
            float z = g.centerZ + g.radiusZ * Mathf.Sin(zFreq * u + g.phaseZ);
            float cruiseY = g.baseY + g.bobAmplitude * Mathf.Sin(t * g.bobFrequency + g.bobPhase);

            float y = cruiseY;
            if (g.diving)
            {
                float p = Mathf.Clamp01(g.diveT / Mathf.Max(0.1f, diveDuration));
                y = Mathf.Lerp(cruiseY, diveY, SmoothBell(p));
            }
            return new Vector3(x, y, z);
        }

        // 实例方法：拍翅/滑翔/俯冲参数是序列化实例字段。
        void TickGull(FlyingGullState g, float dt)
        {
            g.time += dt;

            // 滑翔节奏：飞一阵停拍一阵（停在双翼微抬的姿态）。
            if (g.gliding)
            {
                g.glideRemaining -= dt;
                if (g.glideRemaining <= 0f)
                {
                    g.gliding = false;
                    g.glideCountdown = Range(4f, 11f);
                }
            }
            else
            {
                g.glideCountdown -= dt;
                if (g.glideCountdown <= 0f)
                {
                    g.gliding = true;
                    g.glideRemaining = Range(1f, 2.5f);
                }
            }

            if (g.diving)
            {
                g.diveT += dt;
                if (g.diveT >= diveDuration)
                    g.diving = false;
            }

            Vector3 position = EvaluateGull(g, g.time);
            // 朝向 = 路径速度（含俯冲的竖直分量，自然低头/抬头）；差分步长固定，无分配。
            Vector3 velocity = (EvaluateGull(g, g.time + 0.03f) - position) / 0.03f;

            g.root.localPosition = position;
            if (velocity.sqrMagnitude > 1e-8f)
                g.root.localRotation = Quaternion.LookRotation(velocity);

            // 拍翅：正弦目标角；滑翔时目标角换成停拍姿态，wingAngle 指数趋近（帧率无关）。
            float target;
            if (g.gliding)
            {
                target = gullGlideAngleDegrees;
            }
            else
            {
                g.flapPhase += dt * Mathf.PI * 2f * g.flapHz;
                target = Mathf.Sin(g.flapPhase) * gullFlapAmplitudeDegrees;
            }
            g.wingAngle += (target - g.wingAngle) * (1f - Mathf.Exp(-12f * dt));
            // 右翼（+X）抬 = 绕 +Z 正角；左翼镜像，取反。
            g.wingRight.localRotation = Quaternion.Euler(0f, 0f, g.wingAngle);
            g.wingLeft.localRotation = Quaternion.Euler(0f, 0f, -g.wingAngle);
        }

        /// <summary>钟形包络：0→1→0 平滑（俯冲下扎—贴水—拉起）。</summary>
        static float SmoothBell(float p)
        {
            float up = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(p / 0.42f));
            float down = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((p - 0.58f) / 0.42f));
            return up * down;
        }
    }
}
