using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.Rendering.Pixelart
{
    /// <summary>一个可动节点在某时刻的姿态（父坐标系，绝对值）。</summary>
    public struct MechDemoPose
    {
        public Vector3 pos;
        public Quaternion rot;
        public Vector3 scale;

        public static MechDemoPose Of(Vector3 pos, Quaternion rot, Vector3 scale)
        {
            return new MechDemoPose { pos = pos, rot = rot, scale = scale };
        }
    }

    /// <summary>
    /// 机关展示场全部可动节点在 FBX 里的基础变换（纯数据，不引用 Unity 对象）。
    /// 机构常量（站位 / 行程 / 枢轴）在 <see cref="MechDemoRig"/>（Blender 构建生成的同一组数）。
    /// </summary>
    public sealed class MechDemoRigState
    {
        public const int BilletCount = 4;
        public const int PressSteamCount = 2;
        public const int SmokeCount = 2;
        public const int OreCount = 3;
        public const int CoolingSteamCount = 4;

        public MechDemoPose Ram, Turret, Flash, BunkerBeacon, BunkerDoorBack, BunkerDoorFront;
        public MechDemoPose Carrier, Lift, FactoryLamp;
        public MechDemoPose Skip, Drum, Dish, RadarBeacon, Fan;
        public MechDemoPose[] Billets = new MechDemoPose[BilletCount];
        public MechDemoPose[] PressSteam = new MechDemoPose[PressSteamCount];
        public MechDemoPose[] Slats = new MechDemoPose[MechDemoRig.FactorySlats];
        public MechDemoPose[] Smoke = new MechDemoPose[SmokeCount];
        public MechDemoPose[] Ore = new MechDemoPose[OreCount];
        public MechDemoPose[] CoolingSteam = new MechDemoPose[CoolingSteamCount];
    }

    /// <summary>
    /// 机关展示场（Level 91）循环时间线的纯函数面：给时刻 t 和节点的基础变换，算出每个可动节点的姿态。
    /// 没有任何 Unity 对象依赖——无头验证台能直接跑，<see cref="MechDemoTimelineTests"/> 拿 Blender
    /// 导出的姿态快照逐帧比对，保证游戏里演的动作和扫掠审计查的是同一个。
    ///
    /// 每件机关一条时间线（不是正弦来回晃）：
    ///   冲压线：辊道步进送料（新料箱从料仓落下）→ 滑块加速砸下（料箱跟随滑块底面压扁）→ 停留 → 抬起
    ///   开合碉堡：双开盖后掀（前扇对折到后扇上）→ 炮塔从井里升起 → 左右扫射两发（后坐 + 炮口闪光）→ 缩回 → 关盖
    ///   战车工厂：卷帘门分段卷进门楣上的卷帘箱 → 运兵车开出 → 车尾驶离后门才关 → 升降台整车沉入甲板
    ///   精炼厂：矿块从侧面料仓经溜槽滑进车 → 车沿陡轨上升 → 绕前下棱翻成斜槽卸矿 → 回正下降；炉筒回转
    ///   雷达塔：碟面扫描 + 顶灯闪烁；冷却塔：六叶风扇 + 周期蒸汽
    ///
    /// 时间点与曲线和 tools/blender/scene/mechdemo/scene_qa.py 的 pose_parts 一一对应，改一边必须改另一边。
    /// </summary>
    public static class MechDemoTimeline
    {
        /// <summary>隐藏件用的缩放系数（乘在基础缩放上）。</summary>
        public const float Hidden = 0.001f;

        // 单轴旋转按轴角直接构造（纯 C#）：Quaternion.Euler 是 Unity 原生调用，无头验证台跑不了
        static Quaternion RotX(float deg)
        {
            float r = deg * Mathf.Deg2Rad * 0.5f;
            return new Quaternion(Mathf.Sin(r), 0f, 0f, Mathf.Cos(r));
        }

        static Quaternion RotY(float deg)
        {
            float r = deg * Mathf.Deg2Rad * 0.5f;
            return new Quaternion(0f, Mathf.Sin(r), 0f, Mathf.Cos(r));
        }

        static Quaternion RotZ(float deg)
        {
            float r = deg * Mathf.Deg2Rad * 0.5f;
            return new Quaternion(0f, 0f, Mathf.Sin(r), Mathf.Cos(r));
        }

        static float Tween(float t, float t0, float t1)
        {
            return Mathf.Clamp01((t - t0) / (t1 - t0));
        }

        static float Ease(float t)
        {
            return t * t * (3f - 2f * t);
        }

        /// <summary>加速曲线：重物下落 / 沉降用。</summary>
        static float EaseIn(float t)
        {
            return t * t;
        }

        static void Put(Dictionary<string, MechDemoPose> poses, string name, Vector3 pos, Quaternion rot,
                        Vector3 scale)
        {
            poses[name] = MechDemoPose.Of(pos, rot, scale);
        }

        static void Hide(Dictionary<string, MechDemoPose> poses, string name, MechDemoPose basis)
        {
            Put(poses, name, basis.pos, basis.rot, basis.scale * Hidden);
        }

        /// <summary>算出时刻 time 全部可动节点的姿态（键 = 节点名）。poses 会被清空重填。</summary>
        public static void Eval(float time, MechDemoRigState rig, Dictionary<string, MechDemoPose> poses)
        {
            poses.Clear();
            EvalPress(time, rig, poses);
            EvalBunker(time, rig, poses);
            EvalFactory(time, rig, poses);
            EvalRefinery(time, rig, poses);
            EvalRadar(time, rig, poses);
            EvalCooling(time, rig, poses);
        }

        // 冲压线 5.2 s：0～0.5 步进 → 0.45～0.75 新料箱从料仓落到进料站（上一块走开之后）→ 1.0～1.35 砸下
        //   （料箱跟随滑块底面压扁）
        //   → 2.0～3.3 抬起（料箱回弹）→ 停；到出料站的料箱 0.5～0.8 落进出料井
        static void EvalPress(float time, MechDemoRigState rig, Dictionary<string, MechDemoPose> poses)
        {
            int cycle = Mathf.FloorToInt(time / MechDemoRig.PressPeriod);
            float t = time - cycle * MechDemoRig.PressPeriod;
            float step = Ease(Tween(t, 0f, 0.5f));
            Vector3 line = rig.Billets[0].pos;                // 第一块料箱的静止位 = 进料站

            float drop = EaseIn(Tween(t, 1f, 1.35f)) - Ease(Tween(t, 2f, 3.3f));
            float ramBottom = rig.Ram.pos.y + MechDemoRig.PressRamBottom - MechDemoRig.PressRamDrop * drop;
            float top0 = line.y + MechDemoRig.BilletHeight;   // 没压扁的料箱顶
            // 料箱顶始终比滑块底面低 5 mm：压缩量跟着滑块走，滑块永远压不进料箱
            float squash = Mathf.Clamp01((top0 - ramBottom + 0.005f)
                                         / (MechDemoRig.BilletHeight * (1f - MechDemoRig.BilletSquashY)));
            Put(poses, "Anim_Press_Ram", rig.Ram.pos + Vector3.up * (-MechDemoRig.PressRamDrop * drop),
                rig.Ram.rot, rig.Ram.scale);

            for (int i = 0; i < rig.Billets.Length; i++)
            {
                string name = "Anim_Press_Billet_" + i;
                MechDemoPose basis = rig.Billets[i];
                int k = (i + cycle) % 5;
                Vector3 pos;
                if (k == 4)
                {
                    // 上一周期落进出料井的那块 → 这周期等上一块走开后，从料仓口掉到进料站
                    if (t < 0.45f)
                    {
                        Hide(poses, name, basis);
                        continue;
                    }
                    float f = EaseIn(Tween(t, 0.45f, 0.75f));
                    pos = line + Vector3.up * (MechDemoRig.PressHopperRise * (1f - f));
                }
                else
                {
                    pos = line + Vector3.Lerp(MechDemoRig.PressStations[k], MechDemoRig.PressStations[k + 1], step);
                    if (k == 3)
                    {
                        float f = EaseIn(Tween(t, 0.5f, 0.8f));
                        pos += Vector3.down * (MechDemoRig.PressWellDrop * f);
                        if (f >= 1f)
                        {
                            Hide(poses, name, basis);
                            continue;
                        }
                    }
                }
                float q = (k == 2 || k == 3) ? 1f : (k == 1 ? squash : 0f);
                Put(poses, name, pos, basis.rot, new Vector3(1f + 0.3f * q,
                    1f - (1f - MechDemoRig.BilletSquashY) * q, 1f + 0.3f * q));
            }

            for (int i = 0; i < rig.PressSteam.Length; i++)
            {
                string name = "Anim_Press_Steam_" + i;
                MechDemoPose basis = rig.PressSteam[i];
                float p = (t - 1.35f - i * 0.08f) / 0.7f;
                if (p < 0f || p > 1f)
                {
                    Hide(poses, name, basis);
                    continue;
                }
                Vector3 drift = i == 0 ? new Vector3(0f, 0.9f * p, -0.4f * p)
                    : new Vector3(0.3f * p, 0.9f * p, 0f);
                Put(poses, name, basis.pos + drift, basis.rot,
                    basis.scale * (Mathf.Sin(p * Mathf.PI) * (0.8f + 0.6f * p)));
            }
        }

        // 碉堡 10.4 s：2.5～3.7 开盖 → 3.9～4.9 升起 → 4.9～8.1 扫射两发 → 8.1～9.1 缩回 → 9.2～10.4 关盖
        //   开盖 = 开度前 60% 前扇对折 180° 叠到后扇上，后 70% 两扇一起绕后铰链向后掀到竖直
        static void EvalBunker(float time, MechDemoRigState rig, Dictionary<string, MechDemoPose> poses)
        {
            float t = Mathf.Repeat(time, MechDemoRig.BunkerPeriod);
            float open = Ease(Tween(t, 2.5f, 3.7f)) - Ease(Tween(t, 9.2f, 10.4f));
            // 两扇都绕父坐标 X 掀：+θ 让自由边（朝 -Z）向上、向后。前扇的位姿 = 后扇的掀 × 折页
            float fold = Ease(Tween(open, 0f, 0.6f));
            float swing = Ease(Tween(open, 0.3f, 1f));
            Quaternion rotB = RotX(MechDemoRig.BunkerDoorOpen * swing);
            Quaternion rotF = RotX(MechDemoRig.BunkerDoorFold * fold);
            Vector3 hingeB = rig.BunkerDoorBack.pos;
            Vector3 hingeF = rig.BunkerDoorFront.pos;
            Put(poses, "Anim_Bunker_Door_B", hingeB, rotB * rig.BunkerDoorBack.rot,
                rig.BunkerDoorBack.scale);
            Put(poses, "Anim_Bunker_Door_F", hingeB + rotB * (hingeF - hingeB),
                rotB * rotF * rig.BunkerDoorFront.rot, rig.BunkerDoorFront.scale);

            float rise = Ease(Tween(t, 3.9f, 4.9f)) - Ease(Tween(t, 8.1f, 9.1f));
            float u = (t - 4.9f) / 3.2f;
            float sweep = 0f;
            float shot = 0f;
            if (u >= 0f && u <= 1f)
            {
                sweep = -Mathf.Sin(u * Mathf.PI * 2f) * MechDemoRig.BunkerSweep;
                for (int i = 0; i < 2; i++)
                {
                    float p = (u - (0.2f + i * 0.45f)) / 0.12f;
                    if (p >= 0f && p <= 1f)
                        shot = Mathf.Max(shot, Mathf.Sin(p * Mathf.PI));
                }
            }
            Quaternion aim = RotY(sweep);
            Vector3 turretPos = rig.Turret.pos + Vector3.up * (MechDemoRig.BunkerRise * rise)
                + aim * Vector3.forward * (0.15f * shot);   // 炮管朝 -Z，后坐往 +Z
            Put(poses, "Anim_Bunker_Turret", turretPos, aim * rig.Turret.rot, rig.Turret.scale);
            // 闪光原点在炮口正前方：跟着炮塔轴心平移，并绕炮塔轴心转
            Vector3 muzzle = rig.Flash.pos - rig.Turret.pos;
            Put(poses, "Anim_Bunker_Flash", turretPos + aim * muzzle, aim * rig.Flash.rot,
                rig.Flash.scale * Mathf.Max(Hidden, shot * 1.2f));

            bool alert = t > 2.5f && t < 10f;
            Put(poses, "Anim_Bunker_Beacon", rig.BunkerBeacon.pos, rig.BunkerBeacon.rot,
                rig.BunkerBeacon.scale * (alert ? (Mathf.Repeat(time, 0.5f) < 0.25f ? 1.4f : 0.5f) : 0.7f));
        }

        // 战车工厂 16 s：1～2.2 开门 → 2.4～5.4 出车（车尾 4.6 驶出门洞）→ 4.7～6.7 关门 → 8～10 沉降
        //   → 10.5 车“送走”（井底看不见时回厂房）→ 11～12.6 空台回升
        static void EvalFactory(float time, MechDemoRigState rig, Dictionary<string, MechDemoPose> poses)
        {
            float t = Mathf.Repeat(time, MechDemoRig.FactoryPeriod);
            float door = Ease(Tween(t, 1f, 2.2f)) - Ease(Tween(t, 4.7f, 6.7f));
            for (int i = 0; i < rig.Slats.Length; i++)
            {
                float rise, squash;
                MechDemoRig.SlatPose(i, door, out rise, out squash);
                MechDemoPose basis = rig.Slats[i];
                Put(poses, "Anim_Factory_Door_" + i, basis.pos + Vector3.up * rise, basis.rot,
                    new Vector3(basis.scale.x, basis.scale.y * squash, basis.scale.z));
            }
            float drive = Ease(Tween(t, 2.4f, 5.4f));
            float lower = Tween(t, 8f, 10f);
            lower = lower * lower;
            float liftDown = lower - Ease(Tween(t, 11f, 12.6f));
            Vector3 liftPos = rig.Lift.pos + Vector3.down * (MechDemoRig.FactoryLiftDrop * liftDown);
            Put(poses, "Anim_Factory_Lift", liftPos, rig.Lift.rot, rig.Lift.scale);
            Vector3 carrierPos = rig.Carrier.pos;
            if (t < 10.5f)
            {
                // 车开到台面中心 → 跟着台面一起沉到井底（井够深，车顶也在视线以下）
                carrierPos = Vector3.Lerp(rig.Carrier.pos, rig.Lift.pos, drive);
                carrierPos.y = rig.Carrier.pos.y - MechDemoRig.FactoryLiftDrop * lower;
            }
            Put(poses, "Anim_Factory_Carrier", carrierPos, rig.Carrier.rot, rig.Carrier.scale);

            for (int i = 0; i < rig.Smoke.Length; i++)
            {
                string name = "Anim_Factory_Smoke_" + i;
                MechDemoPose basis = rig.Smoke[i];
                float p = Mathf.Repeat(time + i * 1.2f, 2.4f) / 2.4f;
                float s = p < 0.15f ? p / 0.15f : (p > 0.8f ? (1f - p) / 0.2f : 1f);
                Put(poses, name, basis.pos + new Vector3(0.5f * p, 1.6f * p, 0.3f * p), basis.rot,
                    basis.scale * Mathf.Max(Hidden, s * (0.6f + 0.5f * p)));
            }
            bool lampAlert = t > 0.8f && t < 7f;
            Put(poses, "Anim_Factory_Lamp", rig.FactoryLamp.pos, rig.FactoryLamp.rot,
                rig.FactoryLamp.scale * (lampAlert ? (Mathf.Repeat(time, 0.4f) < 0.2f ? 1f : 0.5f) : 0.7f));
        }

        // 精炼厂 8 s：0.3～0.6 装好的车平移到坡底 → 0.8～2.8 上升 → 2.8～3.4 绕前下棱翻 90°
        //   → 3.4～3.95 矿块沿槽滑出、落进漏斗（最后 0.055 s 在漏斗里缩没）→ 3.9～4.5 回正 → 4.8～6.2 下降
        //   → 6.4～6.8 平移回装车位 → 7.0 起矿块从装矿仓落进车
        static void EvalRefinery(float time, MechDemoRigState rig, Dictionary<string, MechDemoPose> poses)
        {
            // 翻斗车全程骑在陡轨上：上升 → 绕前下棱翻 90° 卸矿 → 回正 → 下降；
            // 回到底站位后矿块依次从侧面料仓经溜槽滑出、越过车帮、落进车里
            float t = Mathf.Repeat(time, MechDemoRig.RefineryPeriod);
            float up = Ease(Tween(t, 0.6f, 2.6f)) - Ease(Tween(t, 4.6f, 6.6f));
            float tip = MechDemoRig.RefineryTip * (Ease(Tween(t, 2.6f, 3.2f)) - Ease(Tween(t, 3.7f, 4.3f)));
            Quaternion rot = RotX(tip);       // 绕父坐标 X：+θ 让车尾一侧抬起来
            Quaternion topRot = RotX(MechDemoRig.RefineryTip);
            Vector3 node = SkipNode(rig, up, rot);
            Vector3 topNode = SkipNode(rig, 1f, topRot);
            Put(poses, "Anim_Refinery_Skip", node, rot * rig.Skip.rot, rig.Skip.scale);
            Put(poses, "Anim_Refinery_Drum", rig.Drum.pos,
                RotX(time * 28f) * rig.Drum.rot, rig.Drum.scale);
            Vector3 chuteFrom = rig.Skip.pos + MechDemoRig.ChuteFrom;
            Vector3 chuteTo = rig.Skip.pos + MechDemoRig.ChuteTo;

            for (int i = 0; i < rig.Ore.Length; i++)
            {
                string name = "Anim_Refinery_Ore_" + i;
                MechDemoPose basis = rig.Ore[i];
                Vector3 offset = MechDemoRig.OreOffsets[i];
                if (t < 3.2f)
                {
                    Put(poses, name, node + rot * offset, rot * basis.rot, basis.scale);
                }
                else if (t < 3.75f)
                {
                    // 翻倒到底后脱手：沿槽平移出去，再落进漏斗口
                    float w = (t - 3.2f) / 0.55f;
                    Vector3 p0 = topNode + topRot * offset;
                    Vector3 move;
                    if (w < 0.35f)
                    {
                        move = MechDemoRig.DumpSlide * (w / 0.35f);
                    }
                    else
                    {
                        float f = (w - 0.35f) / 0.65f;
                        move = MechDemoRig.DumpSlide + MechDemoRig.DumpFall * (f * f);
                    }
                    Put(poses, name, p0 + move, topRot * basis.rot,
                        basis.scale * Mathf.Max(Hidden, 1f - Tween(w, 0.9f, 1f)));
                }
                else
                {
                    // 重新装车：矿块从料仓口沿溜槽滑出（0.25 s）→ 越过车帮（0.15 s）→ 落进车里（0.15 s）
                    float t0 = 6.9f + i * 0.2f;
                    float w = t - t0;
                    if (w < 0f)
                    {
                        Hide(poses, name, basis);
                        continue;
                    }
                    Vector3 seat = rig.Skip.pos + offset;
                    Vector3 over = new Vector3(seat.x, rig.Skip.pos.y + MechDemoRig.RefineryReloadHeight, seat.z);   // 车底上方 ReloadHeight，水平位置同座位
                    Vector3 pos;
                    if (w < 0.25f)
                    {
                        pos = Vector3.Lerp(chuteFrom, chuteTo, Ease(w / 0.25f));
                    }
                    else if (w < 0.40f)
                    {
                        pos = Vector3.Lerp(chuteTo, over, Ease((w - 0.25f) / 0.15f));
                    }
                    else
                    {
                        pos = Vector3.Lerp(over, seat, EaseIn(Mathf.Clamp01((w - 0.40f) / 0.15f)));
                    }
                    Put(poses, name, pos, basis.rot, basis.scale);
                }
            }
        }

        static Vector3 SkipNode(MechDemoRigState rig, float up, Quaternion rot)
        {
            Vector3 pivot = MechDemoRig.SkipPivot;
            return rig.Skip.pos + MechDemoRig.SkipTravel * up + pivot + rot * -pivot;
        }

        static void EvalRadar(float time, MechDemoRigState rig, Dictionary<string, MechDemoPose> poses)
        {
            Put(poses, "Anim_Radar_Dish", rig.Dish.pos, RotY(time * 22f) * rig.Dish.rot,
                rig.Dish.scale);
            Put(poses, "Anim_Radar_Beacon", rig.RadarBeacon.pos, rig.RadarBeacon.rot,
                rig.RadarBeacon.scale * (Mathf.Repeat(time, 1.2f) < 0.6f ? 1.2f : 0.5f));
        }

        static void EvalCooling(float time, MechDemoRigState rig, Dictionary<string, MechDemoPose> poses)
        {
            Put(poses, "Anim_Cooling_Fan", rig.Fan.pos, RotY(time * 150f) * rig.Fan.rot,
                rig.Fan.scale);
            for (int i = 0; i < rig.CoolingSteam.Length; i++)
            {
                string name = "Anim_Cooling_Steam_" + i;
                MechDemoPose basis = rig.CoolingSteam[i];
                float p = Mathf.Repeat(time + i * 0.8f, MechDemoRig.SteamPeriod) / MechDemoRig.SteamPeriod;
                float s = Mathf.Sin(Mathf.Min(p * 1.15f, 1f) * Mathf.PI) * (0.5f + 0.7f * p);
                Put(poses, name, basis.pos + new Vector3(0f, 1.8f * p, -0.8f * p), basis.rot,
                    basis.scale * Mathf.Max(Hidden, s));
            }
        }
    }
}
