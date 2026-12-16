using System;
using UnityEngine;
using CheckersBrawl.Rendering;

namespace CheckersBrawl.SceneArt
{
    /// <summary>极夜星仪。只驱动独立的陈设节点，所有地形与交战掩体保持在烘焙姿态。</summary>
    [DisallowMultipleComponent]
    public sealed class PolarOrreryMotion : MonoBehaviour
    {
        public enum Element { Mist, Ice, Pennon, Meridian, Ecliptic, Orbit, Heart, Beacon, Ray, FinL, FinR, Distant }

        [Serializable]
        public struct Body
        {
            public Transform node;
            public Element element;
            public Vector3 origin;
            public Quaternion rotation;
        }

        [SerializeField] Body[] bodies = Array.Empty<Body>();
        [SerializeField] Renderer sky;
        [SerializeField] ParticleSystem snow;
        static readonly int SkyTurn = Shader.PropertyToID("_AuroraYawOffset");
        MaterialPropertyBlock _block;

        public void Bind(Body[] targets, Renderer backdrop, ParticleSystem snowfall)
        {
            bodies = targets;
            sky = backdrop;
            snow = snowfall;
        }

        void LateUpdate()
        {
            var rig = RenderGlobals.ActiveRig;
            Sample(Time.timeSinceLevelLoad, rig != null ? rig.transform.eulerAngles.y : 0f);
        }

        // 取绝对时刻而不累加位置，截图、暂停恢复与逐帧播放遵循同一条轨迹。
        public void Sample(float seconds, float cameraYaw)
        {
            if (sky != null)
            {
                if (_block == null) _block = new MaterialPropertyBlock();
                _block.SetFloat(SkyTurn, Mathf.Repeat(cameraYaw / 360f, 1f));
                sky.SetPropertyBlock(_block);
            }
            float t = seconds;
            Vector3 far = Quaternion.Euler(0,cameraYaw,0) * Vector3.forward;
            var shift = new Vector3(3.8f * Mathf.Sin(.24f*t), .44f * Mathf.Sin(.67f*t),
                1.08f * Mathf.Cos(.34f*t));
            float bank = Mathf.Sin(.54f*t) * 6f;
            float beat = Mathf.Sin(t * 1.42f + .7f) * 21f;
            var glide = Quaternion.Euler(bank, 6f*Mathf.Sin(.46f*t), -3.6f*Mathf.Sin(.67f*t));
            for (int i=0; i<bodies.Length; i++)
            {
                Body b = bodies[i];
                if (b.node == null) continue;
                Vector3 p = b.origin;
                Quaternion q = b.rotation;
                switch (b.element)
                {
                    case Element.Distant:
                        // 地平线在棋盘外。只画相机对岸；切换时位于正侧方、取景框以外。
                        bool enabled = Vector3.Dot(b.origin,far) > 0f;
                        if (b.node.gameObject.activeSelf != enabled) b.node.gameObject.SetActive(enabled);
                        continue;
                    case Element.Mist:
                        p.x += Mathf.Sin(t * .12f + i*1.3f) * 1.2f;
                        p.y += Mathf.Cos(t * .36f + i) * .12f;
                        break;
                    case Element.Ice:
                        p.y += .12f * Mathf.Sin(t * .84f + i);
                        break;
                    case Element.Pennon:
                        q = Quaternion.Euler(0, Mathf.Sin(3.5f*t+i)*9f, Mathf.Sin(2.4f*t)*4f)*q;
                        break;
                    case Element.Meridian:
                        q = Quaternion.AngleAxis(-t*8f, Vector3.up)*q;
                        break;
                    case Element.Ecliptic:
                        q = Quaternion.AngleAxis(t*12f, Vector3.forward)*q;
                        break;
                    case Element.Orbit:
                        q = Quaternion.AngleAxis(t*17f, Vector3.right)*q;
                        break;
                    case Element.Beacon:
                    case Element.Heart:
                        p.y += .12f*Mathf.Sin(1.4f*t);
                        q = Quaternion.Euler(0, t*29f, 0)*q;
                        break;
                    case Element.Ray:
                        p += shift;
                        q = glide*q;
                        break;
                    case Element.FinL:
                    case Element.FinR:
                        float side = b.element == Element.FinL ? -1f : 1f;
                        var shoulder = Vector3.forward * (side*.46f);
                        p += shift + glide*shoulder - shoulder;
                        q = glide * Quaternion.AngleAxis(beat*side, Vector3.right)*q;
                        break;
                }
                b.node.SetLocalPositionAndRotation(p,q);
            }
            if (!Application.isPlaying && snow != null)
                snow.Simulate(14f+t, true, true, false);
        }
    }
}
