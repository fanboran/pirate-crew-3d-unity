// CloudSeaLife 的 FBX 生物/停栖鸥装配、骨架读取与蒙皮缓冲 分片。
// 入口与契约见 CloudSeaLife.cs。

using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.SceneArt.CloudSea
{
    public sealed partial class CloudSeaLife
    {
        /// <summary>
        /// 只遍历自己的子树，按前缀收集水下生物与停栖鸥（前缀契约在 <see cref="CloudSeaPath"/>）。
        /// 生物按物种名分派控制器（<see cref="CloudSeaBrain"/>）；表里没有的物种逐个报错、停在静止姿态——
        /// 那是 Blender 侧与 C# 两侧的物种表对不上，不能悄悄当成别的东西。
        /// </summary>
        void GatherFbxCreatures()
        {
            var creatures = new List<CreatureState>();
            var perches = new List<PerchGullState>();
            Transform[] children = GetComponentsInChildren<Transform>(true);
            // 控制器找落点用的是贴地的那张（脚要踩在真实沙面上）；没烘贴地格就退回净空格。
            CloudSeaBed sampler = null;
            if (HasBedGround)
                sampler = new CloudSeaBed(GroundHeightAt);
            else if (HasBedGrid)
                sampler = new CloudSeaBed(BedHeightAt);
            _bedSampler = sampler;

            for (int i = 0; i < children.Length; i++)
            {
                Transform child = children[i];
                if (child == transform)
                    continue;

                if (creaturesEnabled && child.name.StartsWith(CloudSeaPath.CreaturePrefix, System.StringComparison.Ordinal))
                {
                    string species = null;
                    var profile = default(CloudSeaCreatureSpecies.Profile);
                    bool known = CloudSeaCreatureSpecies.TryParse(child.name, out species)
                        && CloudSeaCreatureSpecies.TryGet(species, out profile);
                    if (!known)
                        Debug.LogError("[CloudSeaLife] 不认识的水下生物 " + child.name
                            + "：物种名不在 CloudSeaCreatureSpecies 的表里，它停在静止姿态。", child);
                    creatures.Add(BuildCreature(child, species ?? child.name,
                        known ? profile : (CloudSeaCreatureSpecies.Profile?)null));
                }

                if (perchSwayEnabled && child.name.StartsWith(CloudSeaPath.GullPerchPrefix, System.StringComparison.Ordinal))
                    perches.Add(BuildPerchGull(child));
            }

            _creatures = creatures.ToArray();
            _perches = perches.ToArray();

            // 缺对象要响亮（FBX 没导入 / 名字改了是烘焙侧契约破裂，不静默）。
            if (creaturesEnabled && _creatures.Length == 0)
            {
                Debug.LogWarning("[CloudSeaLife] 子物体里没找到 " + CloudSeaPath.CreaturePrefix
                    + "*，水下生物层空置。", this);
            }
            if (perchSwayEnabled && _perches.Length == 0)
                Debug.LogWarning("[CloudSeaLife] 子物体里没找到 " + CloudSeaPath.GullPerchPrefix + "*，停栖鸥层空置。", this);
        }

        /// <summary>
        /// 读骨架：对象下名字以 J 开头的空物体 = 关节（J&lt;关节号&gt;_&lt;角色&gt;；有父关节时是
        /// J&lt;关节号&gt;_P&lt;父关节号&gt;_&lt;角色&gt;，烘焙器的 VerifyCreatureJoints 是同一套读法的门禁）。
        /// 静止位置取物体空间的本地位置（导入后是「x 前、y 上、z 侧」、米）。按关节号升序排——父关节号
        /// 一定小于子关节号，所以排完就是「父在子前」。骨架读不成人（父子顺序不对等）时报错并给空骨架。
        /// </summary>
        static CloudSeaRig ReadRig(Transform creature, string species)
        {
            var entries = new List<KeyValuePair<int, Transform>>();
            foreach (Transform child in creature)
            {
                if (!child.name.StartsWith("J", System.StringComparison.Ordinal))
                    continue;
                int underscore = child.name.IndexOf('_');
                int index;
                if (underscore > 1 && int.TryParse(child.name.Substring(1, underscore - 1), out index) && index >= 0)
                    entries.Add(new KeyValuePair<int, Transform>(index, child));
            }
            entries.Sort((a, b) => a.Key.CompareTo(b.Key));

            int count = entries.Count;
            var roles = new string[count];
            var rest = new Vector3[count];
            var parent = new int[count];
            var slot = new int[count];
            for (int j = 0; j < count; j++)
            {
                Transform joint = entries[j].Value;
                string tail = joint.name.Substring(joint.name.IndexOf('_') + 1);
                int parentIndex = -1;
                if (tail.StartsWith("P", System.StringComparison.Ordinal))
                {
                    int next = tail.IndexOf('_');
                    int parentSlot;
                    if (next > 1 && int.TryParse(tail.Substring(1, next - 1), out parentSlot))
                    {
                        parentIndex = entries.FindIndex(entry => entry.Key == parentSlot);
                        tail = tail.Substring(next + 1);
                    }
                }
                roles[j] = tail;
                rest[j] = creature.InverseTransformPoint(joint.position);
                parent[j] = parentIndex;
                slot[j] = entries[j].Key;
            }
            try
            {
                return new CloudSeaRig(species, roles, rest, parent, slot);
            }
            catch (System.ArgumentException e)
            {
                Debug.LogError("[CloudSeaLife] " + creature.name + " 的骨架读不起来，它停在静止姿态：" + e.Message,
                    creature);
                return new CloudSeaRig(species, new string[0], new Vector3[0], new int[0], new int[0]);
            }
        }

        /// <summary>按骨架里最大的关节号建蒙皮缓冲（一个关节三行），先填一遍静止姿态并绑成全局。</summary>
        void CreateJointBuffer()
        {
            int count = 0;
            for (int i = 0; i < _creatures.Length; i++)
            {
                CloudSeaRig rig = _creatures[i].Rig;
                for (int j = 0; j < rig.Count; j++)
                    count = Mathf.Max(count, rig.Slot[j] + 1);
            }
            if (count == 0)
                return;

            _jointRows = new Vector4[count * 3];
            for (int j = 0; j < count; j++)
            {
                _jointRows[j * 3] = new Vector4(1f, 0f, 0f, 0f);
                _jointRows[j * 3 + 1] = new Vector4(0f, 1f, 0f, 0f);
                _jointRows[j * 3 + 2] = new Vector4(0f, 0f, 1f, 0f);
            }
            _jointBuffer = CloudSeaSkin.CreateBuffer(count);
            _jointBuffer.SetData(_jointRows);
            Shader.SetGlobalBuffer(CloudSeaSkin.JointsId, _jointBuffer);
            Shader.SetGlobalFloat(CloudSeaSkin.OnId, 1f);
        }

        void ReleaseJointBuffer()
        {
            if (_jointBuffer != null)
            {
                _jointBuffer.Release();
                _jointBuffer = null;
            }
            _jointRows = null;
            CloudSeaSkin.BindRest();
        }

        /// <summary>
        /// 一只生物：读骨架、建控制器，再按行为族定水平路径的参数。
        /// 上下沿由渲染器包围盒换算——群原点（= 巡游高度基准）不一定在包围盒正中，上下沿各取真实距离。
        /// 【必须用渲染器的世界包围盒】FBX 对象可能自带轴向旋转与缩放，sharedMesh.bounds 是
        /// 网格本地系的数——拿它的 Y 分量去算净空，要么小到贴沙，要么把群的水平半宽当成半高、
        /// 整群被顶出水面。渲染器的 bounds 是世界轴对齐包围盒，换回父空间再用。
        /// </summary>
        CreatureState BuildCreature(Transform child, string species, CloudSeaCreatureSpecies.Profile? profile)
        {
            var state = new CreatureState
            {
                transform = child,
                Rig = ReadRig(child, species),
                centerX = child.localPosition.x,
                centerZ = child.localPosition.z,
                baseY = child.localPosition.y,
            };
            state.Brain = CloudSeaBrain.Create(state.Rig, (float)_rng.NextDouble());
            if (profile == null)
                return state;
            CloudSeaCreatureSpecies.Profile p = profile.Value;

            state.Kind = p.Kind;
            state.bottomExtent = p.Bottom;
            state.ceiling = waterY - surfaceClearance - p.Top;
            state.probeRadius = p.Radius;
            Vector3 origin = child.localPosition;
            float floor = bedYMin;

            switch (p.Kind)
            {
                case CloudSeaCreatureKind.School:
                {
                    MeshRenderer renderer = child.GetComponent<MeshRenderer>();
                    Bounds bounds = renderer != null ? renderer.bounds : new Bounds(child.position, Vector3.zero);
                    Transform frame = child.parent != null ? child.parent : child;
                    Vector3 min = frame.InverseTransformPoint(bounds.min);
                    Vector3 max = frame.InverseTransformPoint(bounds.max);
                    state.bottomExtent = origin.y - min.y;
                    state.ceiling = waterY - surfaceClearance - (max.y - origin.y);
                    // 取样半径取网格水平半宽的一半（大群跨过沙脊时多探几个点，不只有中心一点）。
                    state.probeRadius = Mathf.Max(max.x - min.x, max.z - min.z) * 0.5f;

                    float radius = p.Radius * Range(swimRadiusScaleMin, swimRadiusScaleMax);
                    state.figure8 = Range(0f, 1f) < schoolFigure8Chance;
                    state.radiusX = radius;
                    state.radiusZ = radius * Range(0.75f, 1f);
                    state.phaseZ = Range(0f, Mathf.PI * 2f);
                    state.u = Range(0f, Mathf.PI * 2f);
                    state.angularSpeed = p.Speed * Range(swimSpeedScaleMin, swimSpeedScaleMax)
                        / Mathf.Max(0.5f, radius);
                    state.bobFrequency = Mathf.PI * 2f / Mathf.Max(0.5f, Range(3f, 6f));
                    state.bobPhase = Range(0f, Mathf.PI * 2f);
                    // 开局朝向 = 当前速度方向，不从零度甩过去。
                    state.yaw = CloudSeaCreatureSpecies.HeadingOf(
                        state.radiusX * Mathf.Cos(state.u),
                        state.radiusZ * ZFreq(state) * Mathf.Cos(ZFreq(state) * state.u + state.phaseZ));
                    break;
                }
                case CloudSeaCreatureKind.Swimmer:
                {
                    float radius = p.Radius * Range(swimRadiusScaleMin, swimRadiusScaleMax);
                    state.radius = radius;
                    state.angularSpeed = p.Speed * Range(swimSpeedScaleMin, swimSpeedScaleMax) / radius;
                    state.bank = p.Bank * bankScale;
                    state.bobFrequency = Mathf.PI * 2f / Mathf.Max(0.5f, Range(5f, 8f));
                    state.bobPhase = Range(0f, Mathf.PI * 2f);
                    state.u = Range(0f, Mathf.PI * 2f);
                    state.yaw = CloudSeaCreatureSpecies.HeadingOf(Mathf.Cos(state.u), -Mathf.Sin(state.u));
                    break;
                }
                case CloudSeaCreatureKind.Jelly:
                {
                    // 开局放在巡游带中间；之后的高度由控制器（发放—松弛）接管。
                    floor = HasBedGrid ? BedFloor(origin.x, origin.z, 0.3f, p.Bottom) : bedYMin;
                    state.baseY = (floor + state.ceiling) * 0.5f;
                    state.drift = p.Radius;
                    state.spin = Range(4f, 9f) * (Range(0f, 1f) < 0.5f ? -1f : 1f);
                    state.yaw = Range(0f, 360f);
                    state.tiltPhase = Range(0f, Mathf.PI * 2f);
                    return state;
                }
                case CloudSeaCreatureKind.Bottom:
                {
                    // 对象不动、整只在骨架里挪：渲染器的包围盒放大一圈，走出原始包围盒也不会被剔除
                    // （自定义蒙皮不像 SkinnedMeshRenderer，没人替它更新包围盒）。
                    MeshRenderer renderer = child.GetComponent<MeshRenderer>();
                    if (renderer != null)
                    {
                        Bounds local = renderer.localBounds;
                        local.Expand(p.Radius * 2f);
                        renderer.localBounds = local;
                    }
                    return state;
                }
            }

            floor = HasBedGrid ? BedFloor(origin.x, origin.z, state.probeRadius, state.bottomExtent) : bedYMin;
            // 巡游带以 authored 高度为基准；越界时先夹进带内再扣浮动余量。
            state.bobAmplitude = Mathf.Min(p.Bob, Mathf.Max(0.02f, (state.ceiling - floor) * 0.25f));
            state.baseY = Mathf.Clamp(origin.y, floor + state.bobAmplitude, state.ceiling - state.bobAmplitude);
            return state;
        }
    }
}
