// CloudSeaLife 的 出图诊断（生物关节坐标落盘） 分片。
// 入口与契约见 CloudSeaLife.cs。

using CheckersBrawl.Rendering;
using UnityEngine;

namespace CheckersBrawl.SceneArt.CloudSea
{
    public sealed partial class CloudSeaLife
    {
        // 出图诊断：环境变量 PC3D_CLOUDSEA_POSE_DUMP=<文件路径> 时，模拟时间过 PC3D_CLOUDSEA_POSE_TIME
        // （默认 8 秒）的那一帧把全部生物的关节坐标落盘一次。步态对不对先读这份坐标，不从画面反推。
        const string PoseDumpPathKey = "PC3D_CLOUDSEA_POSE_DUMP";
        const string PoseDumpTimeKey = "PC3D_CLOUDSEA_POSE_TIME";
        string _poseDumpPath;
        float _poseDumpTime;
        bool _poseDumped;
        float _dtMax;

        /// <summary>
        /// 出图诊断：把每只生物的关节坐标落盘（物体空间的静止位置与当前位置，外加对象位姿、脚下的沙面高度、
        /// 到这一帧为止的最大帧长）。只在设了 <see cref="PoseDumpPathKey"/> 时生效，整局只落一次。
        /// </summary>
        void DumpCreaturePoses(float time, float dt)
        {
            if (_poseDumpPath == null)
            {
                _poseDumpPath = System.Environment.GetEnvironmentVariable(PoseDumpPathKey) ?? string.Empty;
                _poseDumpTime = float.TryParse(System.Environment.GetEnvironmentVariable(PoseDumpTimeKey), out float t)
                    ? t
                    : 8f;
            }
            if (_poseDumped || _poseDumpPath.Length == 0)
                return;
            if (dt > _dtMax)
                _dtMax = dt;
            if (time < _poseDumpTime)
                return;
            _poseDumped = true;

            var sb = new System.Text.StringBuilder();
            sb.Append("time ").Append(time.ToString("F3")).Append(" dt ").Append(dt.ToString("F4"))
                .Append(" dtMax ").Append(_dtMax.ToString("F4")).Append('\n');
            // 海面下发的全局也落一行：岛影交界线不动时，先看波参数到底发出去没有。
            sb.Append("surface shadowWave ").Append(Shader.GetGlobalVector(Shader.PropertyToID("_CloudSeaShadowWave")))
                .Append(" dir ").Append(Shader.GetGlobalVector(Shader.PropertyToID("_CloudSeaShadowWaveDir")))
                .Append(" waterY ").Append(Shader.GetGlobalFloat(RenderGlobals.WaterYId).ToString("F3"))
                .Append(" lightDir ").Append(Shader.GetGlobalVector(RenderGlobals.LightDirId)).Append('\n');
            foreach (CreatureState s in _creatures)
            {
                CloudSeaRig rig = s.Rig;
                if (rig == null)
                    continue;
                Vector3 p = s.transform.localPosition;
                sb.Append("creature ").Append(s.transform.name)
                    .Append(" pos ").Append(p.ToString("F4"))
                    .Append(" yaw ").Append(s.transform.localEulerAngles.y.ToString("F2"))
                    .Append(" bed ").Append(HasBedGrid ? _bedSampler(p.x, p.z).ToString("F3") : "none")
                    .Append(" kind ").Append(s.Kind).Append('\n');
                for (int j = 0; j < rig.Count; j++)
                {
                    sb.Append("joint ").Append(rig.Roles[j]).Append(' ')
                        .Append(rig.Rest[j].ToString("F4")).Append(' ')
                        .Append(rig.Pose[j].Apply(rig.Rest[j]).ToString("F4")).Append('\n');
                }
            }
            try
            {
                string dir = System.IO.Path.GetDirectoryName(_poseDumpPath);
                if (dir.Length > 0)
                    System.IO.Directory.CreateDirectory(dir);
                System.IO.File.WriteAllText(_poseDumpPath, sb.ToString());
                Debug.Log("[CloudSeaLife] 生物关节坐标已落盘：" + _poseDumpPath);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[CloudSeaLife] 生物关节坐标落盘失败：" + e.Message);
            }
        }
    }
}
