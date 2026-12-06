using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.Rendering.Pixelart
{
    /// <summary>
    /// 机械机关展示场（Level 91）的运行时循环：红警建筑式“场景物体本来的常规行为”。
    /// 这里只做胶水——按节点名找 FBX 里的可动件、记下基础变换，每帧问 <see cref="MechDemoTimeline"/>
    /// 要姿态再写回去。时间线本身是纯函数（无头验证台可跑），和 Blender 侧扫掠审计用的移植有契约测试。
    ///
    /// 【节点坐标系】导入后模型根是单位变换，子节点各自带 (90,0,0) 旋转 + 100 缩放
    /// （网格是 Blender 式 Z-up 厘米，靠这个基础变换立起来）。所以：
    ///   - 位移：`localPosition` 就在父坐标系里加减——父坐标 Y 朝上、Z = Blender y，即 (x, z, y)；
    ///   - 旋转：`localRotation = 父坐标系旋转 × 基础旋转`，绕父轴转，不是绕节点自身轴
    ///     （绕自身轴转等于绕 Blender 的水平轴翻跟头）；
    ///   - 缩放：`localScale = 基础缩放 × 系数`，直接写 Vector3.one 会把节点缩掉 100 倍。
    /// FBX 里每个可动件是独立节点、原点 = 转轴 / 枢轴（`Anim_*` 前缀）。本组件不动模型、不动战斗逻辑。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MechDemoMotion : MonoBehaviour
    {
        /// <summary>
        /// 机关时间轴相对游戏时间的偏移：时间轴读数 = <see cref="Time.time"/> − 本值。
        /// 抓图工具用它把循环钉到确定相位（否则抓到的是场景加载完那一刻的随机相位）；
        /// 正常游玩保持 0。六件全是时间轴读数的纯函数，改偏移不会跳帧出错。
        /// </summary>
        public static float TimeOffset { get; set; }

        /// <summary>一个可动节点 + 它在 FBX 里的基础变换。</summary>
        sealed class Part
        {
            public Transform t;
            public MechDemoPose basis;

            public static Part Of(Transform node)
            {
                if (node == null)
                    return null;
                return new Part
                {
                    t = node,
                    basis = MechDemoPose.Of(node.localPosition, node.localRotation, node.localScale),
                };
            }

            public void Apply(MechDemoPose pose)
            {
                t.localPosition = pose.pos;
                t.localRotation = pose.rot;
                t.localScale = pose.scale;
            }
        }

        readonly Dictionary<string, Part> _parts = new Dictionary<string, Part>();
        readonly Dictionary<string, MechDemoPose> _poses = new Dictionary<string, MechDemoPose>();
        MechDemoRigState _rig;

        void Start()
        {
            foreach (Transform node in GetComponentsInChildren<Transform>(true))
            {
                if (!node.name.StartsWith("Anim_") || node.name == "Anim_Stage")
                    continue;
                Part part = Part.Of(node);
                if (part != null)
                    _parts[node.name] = part;
            }

            MechDemoRigState rig = new MechDemoRigState();
            rig.Ram = Basis("Anim_Press_Ram");
            rig.Billets = Bases("Anim_Press_Billet_", MechDemoRigState.BilletCount);
            rig.PressSteam = Bases("Anim_Press_Steam_", MechDemoRigState.PressSteamCount);
            rig.BunkerDoorBack = Basis("Anim_Bunker_Door_B");
            rig.BunkerDoorFront = Basis("Anim_Bunker_Door_F");
            rig.Turret = Basis("Anim_Bunker_Turret");
            rig.Flash = Basis("Anim_Bunker_Flash");
            rig.BunkerBeacon = Basis("Anim_Bunker_Beacon");
            rig.Slats = Bases("Anim_Factory_Door_", MechDemoRig.FactorySlats);
            rig.Carrier = Basis("Anim_Factory_Carrier");
            rig.Lift = Basis("Anim_Factory_Lift");
            rig.FactoryLamp = Basis("Anim_Factory_Lamp");
            rig.Smoke = Bases("Anim_Factory_Smoke_", MechDemoRigState.SmokeCount);
            rig.Skip = Basis("Anim_Refinery_Skip");
            rig.Drum = Basis("Anim_Refinery_Drum");
            rig.Ore = Bases("Anim_Refinery_Ore_", MechDemoRigState.OreCount);
            rig.Dish = Basis("Anim_Radar_Dish");
            rig.RadarBeacon = Basis("Anim_Radar_Beacon");
            rig.Fan = Basis("Anim_Cooling_Fan");
            rig.CoolingSteam = Bases("Anim_Cooling_Steam_", MechDemoRigState.CoolingSteamCount);
            _rig = rig;

            LogNodes();
        }

        MechDemoPose Basis(string name)
        {
            Part part;
            return _parts.TryGetValue(name, out part) ? part.basis : default(MechDemoPose);
        }

        MechDemoPose[] Bases(string prefix, int count)
        {
            var poses = new MechDemoPose[count];
            for (int i = 0; i < count; i++)
                poses[i] = Basis(prefix + i);
            return poses;
        }

        /// <summary>把所有 Anim_* 节点的局部位置/欧拉角/缩放写进日志：核对 Blender→Unity 的换算。</summary>
        void LogNodes()
        {
            int found = 0;
            foreach (KeyValuePair<string, Part> entry in _parts)
            {
                found++;
                Transform t = entry.Value.t;
                global::CheckersBrawl.Core.Log.Info("[MechDemoMotion] " + t.name
                    + " pos=" + t.localPosition.ToString("F2")
                    + " rot=" + t.localEulerAngles.ToString("F1")
                    + " scale=" + t.localScale.ToString("F2"));
            }
            global::CheckersBrawl.Core.Log.Info("[MechDemoMotion] 可动节点 " + found + " 个");
        }

        void Update()
        {
            if (_rig == null)
                return;
            MechDemoTimeline.Eval(Time.time - TimeOffset, _rig, _poses);
            foreach (KeyValuePair<string, MechDemoPose> entry in _poses)
            {
                Part part;
                if (_parts.TryGetValue(entry.Key, out part))
                    part.Apply(entry.Value);
            }
        }
    }
}
