// CloudSeaLife 的 水下生物每帧位移与控制器步进 分片。
// 入口与契约见 CloudSeaLife.cs。

using UnityEngine;

namespace CheckersBrawl.SceneArt.CloudSea
{
    public sealed partial class CloudSeaLife
    {
        // ---- 水下生物 ----

        /// <summary>朝向以有限角速度追随目标角：掉头是转过去，不是瞬间跳到新朝向。</summary>
        static float TurnToward(float yaw, float target, float maxStep)
        {
            return yaw + Mathf.Clamp(Mathf.DeltaAngle(yaw, target), -maxStep, maxStep);
        }

        static float ZFreq(CreatureState s)
        {
            return s.figure8 ? 2f : 1f;
        }

        /// <summary>
        /// 一只生物的一帧：先按行为族挪对象（解析路径），再把位姿与速度装进帧信息交给控制器解骨架，
        /// 关节矩阵写进蒙皮缓冲。贴底生物对象不动（整只的位移在骨架里做）。
        /// 水母的升沉由控制器给（它这一步推出来的高度），这里只把结果套到对象上。
        /// </summary>
        void TickCreature(CreatureState s, float dt, float time)
        {
            s.time += dt;
            Vector3 before = s.transform.localPosition;
            float yawBefore = s.yaw;

            float floor = 0f;
            float ceiling = -1f;                 // 上沿低于下沿 = 不设限
            switch (s.Kind)
            {
                case CloudSeaCreatureKind.School:
                    MoveSchool(s, dt);
                    break;
                case CloudSeaCreatureKind.Swimmer:
                    MoveSwimmer(s, dt);
                    break;
                case CloudSeaCreatureKind.Jelly:
                    MoveJelly(s, dt);
                    if (HasBedGrid)
                    {
                        Vector3 here = s.transform.localPosition;
                        floor = BedFloor(here.x, here.z, 0.3f, s.bottomExtent);
                        ceiling = s.ceiling;
                    }
                    break;
            }

            Vector3 position = s.transform.localPosition;
            CloudSeaFrame frame = new CloudSeaFrame
            {
                Time = time,
                Position = position,
                Rotation = ToAffine(s.transform.localRotation),
                Velocity = (position - before) / dt,
                YawRate = Mathf.DeltaAngle(yawBefore, s.yaw) * Mathf.Deg2Rad / dt,
                Bed = _bedSampler,
                FloorY = floor,
                CeilingY = ceiling,
            };
            s.Brain.Step(dt, frame);
            s.Rig.Compose(_jointRows);

            if (s.Kind == CloudSeaCreatureKind.Jelly && s.Brain.DrivesAltitude)
            {
                position.y = s.Brain.AltitudeY;
                s.transform.localPosition = position;
            }
        }

        /// <summary>四元数 → 帧信息里的三行旋转（对象 → 父空间）。</summary>
        static CloudSeaAffine ToAffine(Quaternion rotation)
        {
            Matrix4x4 m = Matrix4x4.Rotate(rotation);
            return new CloudSeaAffine
            {
                R0 = new Vector4(m.m00, m.m01, m.m02, 0f),
                R1 = new Vector4(m.m10, m.m11, m.m12, 0f),
                R2 = new Vector4(m.m20, m.m21, m.m22, 0f),
            };
        }

        /// <summary>
        /// 鱼群：绕锚点走圆或 8 字，群头（群的本地 +X）对准速度方向。
        /// 不穿海面 / 海床是几何保证：上沿 = 群内最高的鱼不越过巡游带上沿，下沿 = 脚下沙丘 + 净空；
        /// 沙丘高到巡游带里时以「不出水」优先。
        /// </summary>
        void MoveSchool(CreatureState s, float dt)
        {
            s.u += s.angularSpeed * dt;

            float x = s.centerX + s.radiusX * Mathf.Sin(s.u);
            float z = s.centerZ + s.radiusZ * Mathf.Sin(ZFreq(s) * s.u + s.phaseZ);
            float y = s.baseY + s.bobAmplitude * Mathf.Sin(s.time * s.bobFrequency + s.bobPhase);
            float floor = HasBedGrid ? BedFloor(x, z, s.probeRadius, s.bottomExtent) : bedYMin;
            s.transform.localPosition = new Vector3(x, Mathf.Clamp(y, Mathf.Min(floor, s.ceiling), s.ceiling), z);

            float yaw = CloudSeaCreatureSpecies.HeadingOf(
                s.radiusX * Mathf.Cos(s.u),
                s.radiusZ * ZFreq(s) * Mathf.Cos(ZFreq(s) * s.u + s.phaseZ));
            s.yaw = TurnToward(s.yaw, yaw, turnRateDegPerSec * dt);
            s.transform.localRotation = Quaternion.Euler(0f, s.yaw, 0f);
        }

        /// <summary>
        /// 大型游泳者：绕锚点画圆。朝向追速度；升降给俯仰（升则抬头），转弯给侧倾（朝圈内侧压）。
        /// 河豚鼓起来以后推不动水：路径的角速度乘控制器给的速度倍率。
        /// 物体本地 x = 前、y = 上、z = 侧，所以侧倾是绕 x 的旋转、俯仰是绕 z 的旋转，偏航最后套。
        /// </summary>
        void MoveSwimmer(CreatureState s, float dt)
        {
            float angular = s.angularSpeed * s.Brain.SpeedScale;
            s.u += angular * dt;

            float sinU = Mathf.Sin(s.u);
            float cosU = Mathf.Cos(s.u);
            float x = s.centerX + s.radius * sinU;
            float z = s.centerZ + s.radius * cosU;
            float floor = HasBedGrid ? BedFloor(x, z, s.probeRadius, s.bottomExtent) : bedYMin;
            float y = Mathf.Clamp(
                s.baseY + s.bobAmplitude * Mathf.Sin(s.time * s.bobFrequency + s.bobPhase),
                Mathf.Min(floor, s.ceiling), s.ceiling);
            s.transform.localPosition = new Vector3(x, y, z);

            s.yaw = TurnToward(s.yaw, CloudSeaCreatureSpecies.HeadingOf(cosU, -sinU),
                turnRateDegPerSec * dt);
            float rise = s.bobAmplitude * s.bobFrequency * Mathf.Cos(s.time * s.bobFrequency + s.bobPhase);
            float pitch = Mathf.Atan2(rise, Mathf.Max(0.05f, s.radius * angular));
            s.pitch += (pitch - s.pitch) * Mathf.Min(1f, 6f * dt);

            // 圈心相对鱼的那一侧：本地 +Z 方向上的分量符号（圆周运动里恒定，一整圈不翻）。
            float sideX = Mathf.Sin(s.yaw * Mathf.Deg2Rad);
            float sideZ = Mathf.Cos(s.yaw * Mathf.Deg2Rad);
            float side = Mathf.Sign(-sinU * sideX - cosU * sideZ);
            float bank = side * s.bank * s.radius * angular * angular;
            s.transform.localRotation = Quaternion.Euler(bank, s.yaw, s.pitch * Mathf.Rad2Deg);
        }

        /// <summary>水母：水平慢漂、缓缓自转、轻微摇摆。升沉不在这里（控制器推出来，TickCreature 套上）。</summary>
        void MoveJelly(CreatureState j, float dt)
        {
            float x = j.centerX + j.drift * Mathf.Sin(j.time * 0.11f + j.yaw * Mathf.Deg2Rad);
            float z = j.centerZ + j.drift * Mathf.Sin(j.time * 0.09f + j.tiltPhase * 3f);
            Vector3 p = j.transform.localPosition;
            j.transform.localPosition = new Vector3(x, p.y, z);

            float tilt = 4f * Mathf.Sin(j.time * 0.4f + j.tiltPhase);
            j.transform.localRotation = Quaternion.Euler(tilt, j.yaw + j.spin * j.time, tilt * 0.6f);
        }
    }
}
