using UnityEngine;

namespace CheckersBrawl.MotifLab
{
    /// <summary>每个母题/表现力示例对主相机、主光、环境色与云影的氛围声明。</summary>
    public struct MotifAtmosphere
    {
        public Color BackgroundColor;
        public Color AmbientColor;
        public Color SunColor;
        public float SunIntensity;
        public Vector3 SunEuler;
        public bool CastShadows;
        public float ShadowStrength;
        public bool UseCloudShadow;
        public Vector3 DefaultFocus;
        public float DefaultYaw;
        public float OrbitSpanXZ;
    }

    /// <summary>MotifLab 单个可切换示例的生命周期接口。</summary>
    public interface IMotifDemo
    {
        string Id { get; }

        MotifAtmosphere Atmosphere { get; }

        /// <summary>在 stageRoot 下搭建 3D 实物场景与动画元素。</summary>
        void Build(Transform root, Light sun);

        /// <summary>按仿真时刻推进动画（支持确定性抓帧与交互实时推进）。</summary>
        void Step(float simTime, float deltaTime);

        /// <summary>触发一次示例专属交互脉冲（如重锤下砸 / 脉冲切换 / 光线偏转）。</summary>
        void TriggerAction();

        /// <summary>重置示例状态到初始时刻。</summary>
        void ResetState();

        /// <summary>清理示例创建的运行时 Mesh / Material 等托管资源。</summary>
        void Cleanup();
    }
}
