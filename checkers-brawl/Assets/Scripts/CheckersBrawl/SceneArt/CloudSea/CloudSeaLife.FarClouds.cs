// CloudSeaLife 的 远景云团自转与升沉 分片。
// 入口与契约见 CloudSeaLife.cs。

using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.SceneArt.CloudSea
{
    public sealed partial class CloudSeaLife
    {
        /// <summary>远景云团（Start 按前缀收集：Cloud_Far_SW/SE/NW/NE/Tower）。</summary>
        readonly List<Transform> _farClouds = new List<Transform>();
        readonly List<float> _farCloudBaseY = new List<float>();
        readonly List<float> _farCloudPhase = new List<float>();
        readonly List<float> _farCloudSpin = new List<float>();

        /// <summary>
        /// 收集远景云团（FBX 根级 Cloud_Far_* 对象；mod_sky 的体积云岛/塔）。
        /// 各团记录基准高度、自转速度（正反随机）与相位——Update 里绕**自身枢轴**
        /// 缓转 + 微升沉，读作云在天上慢慢漂（mod_sky 的对象枢轴即云团中心）。
        /// </summary>
        void GatherFarClouds()
        {
            if (!farCloudDrift)
                return;
            foreach (Transform child in transform)
            {
                if (child.name.StartsWith("Cloud_Far_", System.StringComparison.Ordinal))
                {
                    _farClouds.Add(child);
                    _farCloudBaseY.Add(child.position.y);
                    _farCloudPhase.Add((float)(_rng != null ? _rng.NextDouble() : 0.5) * Mathf.PI * 2f);
                    _farCloudSpin.Add((float)(_rng != null ? _rng.NextDouble() : 0.5) > 0.5f ? 1f : -1f);
                }
            }
        }

        /// <summary>远景云团缓转 + 升沉（动态云彩；幅度小、速度慢，只求"活着"）。</summary>
        void TickFarClouds(float dt)
        {
            if (!farCloudDrift)
                return;
            float time = Time.time;
            for (int i = 0; i < _farClouds.Count; i++)
            {
                Transform cloud = _farClouds[i];
                if (cloud == null)
                    continue;
                cloud.Rotate(0f, _farCloudSpin[i] * farCloudSpinDegPerSec * dt, 0f, Space.Self);
                Vector3 pos = cloud.position;
                pos.y = _farCloudBaseY[i]
                    + farCloudBobMeters * Mathf.Sin(time * 0.18f + _farCloudPhase[i]);
                cloud.position = pos;
            }
        }
    }
}
