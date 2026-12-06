using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// 机关展示场时间线的契约：Unity 的 <see cref="MechDemoTimeline"/> 必须和 Blender 侧扫掠审计用的
    /// pose_parts（tools/blender/scene/mechdemo/scene_qa.py）算出同一个动作。
    /// 快照 tools/blender/scene/mechdemo/mech_anim_poses.txt 由 build_anim.py 每次构建重写；
    /// 两边任一处改了时间点 / 行程 / 曲线而没同步，这里就失败——否则会出现“审计通过、游戏里照样穿模”
    /// （门轴移植错、蒸汽曲线不一致这类事故都真发生过）。
    /// </summary>
    public class MechDemoTimelineTests
    {
        const float PosTol = 0.002f;
        const float RotTolDeg = 0.05f;

        [Test]
        public void Eval_MatchesBlenderPoseSnapshot()
        {
            string path = FindSnapshot();
            Assert.NotNull(path, "找不到 mech_anim_poses.txt（仓库根可用环境变量 PC3D_REPO_ROOT 指定）");

            var rest = new Dictionary<string, MechDemoPose>();
            var samples = new List<KeyValuePair<float, Dictionary<string, MechDemoPose>>>();
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#"))
                    continue;
                string[] f = line.Split(' ');
                if (f[0] == "R")
                {
                    Assert.AreEqual(12, f.Length, "静止变换行应为 R 节点 pos(3) quat(4) scale(3)：" + line);
                    rest[f[1]] = MechDemoPose.Of(Vec(f, 2), Quat(f, 5), Vec(f, 9));
                }
                else if (f[0] == "P")
                {
                    Assert.IsTrue(f.Length == 10 || f.Length == 13, "姿态行应为 P t 节点 pos(3) quat(4) [scale(3)]：" + line);
                    float t = Float(f[1]);
                    MechDemoPose basis = rest[f[2]];
                    var pose = MechDemoPose.Of(Vec(f, 3), Quat(f, 6), f.Length == 13 ? Vec(f, 10) : basis.scale);
                    if (samples.Count == 0 || samples[samples.Count - 1].Key != t)
                        samples.Add(new KeyValuePair<float, Dictionary<string, MechDemoPose>>(t, new Dictionary<string, MechDemoPose>()));
                    samples[samples.Count - 1].Value[f[2]] = pose;
                }
                else
                {
                    Assert.Fail("不认识的行：" + line);
                }
            }
            Assert.Greater(rest.Count, 20, "快照里的可动节点太少，文件可能没生成完整");
            Assert.Greater(samples.Count, 50, "快照采样时刻太少，覆盖不了整条循环");

            var rig = new MechDemoRigState();
            foreach (KeyValuePair<string, MechDemoPose> entry in rest)
                PutRig(rig, entry.Key, entry.Value);

            var actual = new Dictionary<string, MechDemoPose>();
            int compared = 0;
            foreach (KeyValuePair<float, Dictionary<string, MechDemoPose>> sample in samples)
            {
                MechDemoTimeline.Eval(sample.Key, rig, actual);
                foreach (KeyValuePair<string, MechDemoPose> node in rest)
                {
                    MechDemoPose expected;
                    if (!sample.Value.TryGetValue(node.Key, out expected))
                        expected = node.Value;                       // 没写 = 等于静止变换
                    string where = "t=" + sample.Key.ToString(CultureInfo.InvariantCulture) + " " + node.Key;
                    MechDemoPose got;
                    Assert.IsTrue(actual.TryGetValue(node.Key, out got), where + " 没有姿态");
                    compared++;
                    Assert.Less(Vector3.Magnitude(expected.pos - got.pos), PosTol, where + " 位置：快照 " + expected.pos.ToString("F4") + " / Unity " + got.pos.ToString("F4"));
                    Assert.Less(Quaternion.Angle(Unit(expected.rot), Unit(got.rot)), RotTolDeg, where + " 旋转：快照 " + expected.rot.ToString("F4") + " / Unity " + got.rot.ToString("F4"));
                    Assert.Less(Vector3.Magnitude(expected.scale - got.scale), PosTol, where + " 缩放：快照 " + expected.scale.ToString("F4") + " / Unity " + got.scale.ToString("F4"));
                }
            }
            Assert.Greater(compared, 1000, "比对的姿态数太少");
        }

        [Test]
        public void SlatPose_RestsClosed_AndWindsIntoItsSlot()
        {
            // 门段闭合：不抬、不压；开到位：停在自己的槽位、压成薄片，且先卷入的段槽位更高
            for (int i = 0; i < MechDemoRig.FactorySlats; i++)
            {
                float rise, squash;
                MechDemoRig.SlatPose(i, 0f, out rise, out squash);
                Assert.AreEqual(0f, rise, 1e-5f, "闭合段 " + i);
                Assert.AreEqual(1f, squash, 1e-5f, "闭合段 " + i);
                MechDemoRig.SlatPose(i, 1f, out rise, out squash);
                Assert.AreEqual(MechDemoRig.FactorySlatSlot0 + MechDemoRig.FactorySlatSlotPitch * i
                    - (MechDemoRig.FactorySlatZ0 + MechDemoRig.FactorySlatPitch * i), rise, 1e-4f, "槽位 " + i);
                Assert.AreEqual(1f - MechDemoRig.FactorySlatWind / MechDemoRig.FactorySlatHeight, squash, 1e-5f, "压扁 " + i);
                if (i > 0)
                {
                    float prevRise, prevSquash;
                    MechDemoRig.SlatPose(i - 1, 1f, out prevRise, out prevSquash);
                    Assert.Greater(MechDemoRig.FactorySlatZ0 + MechDemoRig.FactorySlatPitch * i + rise,
                        MechDemoRig.FactorySlatZ0 + MechDemoRig.FactorySlatPitch * (i - 1) + prevRise,
                        "第 " + i + " 段应卷到比第 " + (i - 1) + " 段更高的槽位");
                }
            }
        }

        static void PutRig(MechDemoRigState rig, string name, MechDemoPose pose)
        {
            int index;
            if (TryIndex(name, "Anim_Press_Billet_", out index)) rig.Billets[index] = pose;
            else if (TryIndex(name, "Anim_Press_Steam_", out index)) rig.PressSteam[index] = pose;
            else if (TryIndex(name, "Anim_Factory_Door_", out index)) rig.Slats[index] = pose;
            else if (TryIndex(name, "Anim_Factory_Smoke_", out index)) rig.Smoke[index] = pose;
            else if (TryIndex(name, "Anim_Refinery_Ore_", out index)) rig.Ore[index] = pose;
            else if (TryIndex(name, "Anim_Cooling_Steam_", out index)) rig.CoolingSteam[index] = pose;
            else if (name == "Anim_Press_Ram") rig.Ram = pose;
            else if (name == "Anim_Bunker_Door_B") rig.BunkerDoorBack = pose;
            else if (name == "Anim_Bunker_Door_F") rig.BunkerDoorFront = pose;
            else if (name == "Anim_Bunker_Turret") rig.Turret = pose;
            else if (name == "Anim_Bunker_Flash") rig.Flash = pose;
            else if (name == "Anim_Bunker_Beacon") rig.BunkerBeacon = pose;
            else if (name == "Anim_Factory_Carrier") rig.Carrier = pose;
            else if (name == "Anim_Factory_Lift") rig.Lift = pose;
            else if (name == "Anim_Factory_Lamp") rig.FactoryLamp = pose;
            else if (name == "Anim_Refinery_Skip") rig.Skip = pose;
            else if (name == "Anim_Refinery_Drum") rig.Drum = pose;
            else if (name == "Anim_Radar_Dish") rig.Dish = pose;
            else if (name == "Anim_Radar_Beacon") rig.RadarBeacon = pose;
            else if (name == "Anim_Cooling_Fan") rig.Fan = pose;
            else Assert.Fail("快照里有时间线不认识的节点：" + name);
        }

        static bool TryIndex(string name, string prefix, out int index)
        {
            index = -1;
            if (!name.StartsWith(prefix, StringComparison.Ordinal))
                return false;
            return int.TryParse(name.Substring(prefix.Length), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out index);
        }

        static Vector3 Vec(string[] f, int at)
        {
            return new Vector3(Float(f[at]), Float(f[at + 1]), Float(f[at + 2]));
        }

        static Quaternion Quat(string[] f, int at)
        {
            return new Quaternion(Float(f[at]), Float(f[at + 1]), Float(f[at + 2]), Float(f[at + 3]));
        }

        static float Float(string s)
        {
            return float.Parse(s, CultureInfo.InvariantCulture);
        }

        /// <summary>归一化：快照里的四元数只有有限位小数，不归一的话 Quaternion.Angle 会凭空算出零点几度。</summary>
        static Quaternion Unit(Quaternion q)
        {
            float n = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return new Quaternion(q.x / n, q.y / n, q.z / n, q.w / n);
        }

        /// <summary>从当前目录往上找仓库根（先认 PC3D_REPO_ROOT）；Unity 里当前目录是工程目录。</summary>
        static string FindSnapshot()
        {
            var roots = new List<string>();
            string env = Environment.GetEnvironmentVariable("PC3D_REPO_ROOT");
            if (!string.IsNullOrEmpty(env))
                roots.Add(env);
            foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                DirectoryInfo dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    roots.Add(dir.FullName);
                    dir = dir.Parent;
                }
            }
            foreach (string root in roots)
            {
                string candidate = Path.Combine(root, "tools", "blender", "scene", "mechdemo", "mech_anim_poses.txt");
                if (File.Exists(candidate))
                    return candidate;
            }
            return null;
        }
    }
}
