using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;
using UnityEngine.Rendering;

namespace CheckersBrawl.Battle
{
    public sealed partial class SupplyBeaconView
    {
        // 与弹道和战斗火星用同一像素覆盖层。世界坐标、深度遮挡，不盖住棋子。
        const int OverlayLayer = 31;

        readonly List<Vector3> _vertices = new List<Vector3>(160);
        readonly List<Color32> _colors = new List<Color32>(160);
        readonly List<int> _indices = new List<int>(240);
        Mesh _signalMesh;
        Material _signalMaterial;

        void InitSignals()
        {
            _signalMaterial = PixelartMaterialFactory.CreateTransparentUnlit("SupplyBeaconSignal", Color.white, true);
            if (_signalMaterial == null)
                return;
            var marker = new GameObject("投影 · 落点接触信号");
            marker.layer = OverlayLayer;
            marker.transform.SetParent(transform, false);
            _signalMesh = new Mesh { name = "SupplyBeaconSignalMesh" };
            _signalMesh.MarkDynamic();
            marker.AddComponent<MeshFilter>().sharedMesh = _signalMesh;
            var renderer = marker.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _signalMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
        }

        void DrawSignals(float descent, float landed, float finish)
        {
            if (_signalMesh == null)
                return;
            _vertices.Clear();
            _colors.Clear();
            _indices.Clear();

            const float lift = 0.033f; // 地表上的双线分层；过陡或邻台允许真实遮挡。
            float roundedAge = Mathf.Floor(_age * 14f) / 14f;
            float breathe = 0.60f + 0.16f * Mathf.Sin(roundedAge * 6f);
            float exit = finish < 0f ? 1f : 1f - Smooth(finish);
            var white = new Color32(247, 253, 248, 255);
            var groundInk = new Color32(18, 22, 36, 255);

            // 四个短角是同一识别符：未落地向内并拢，待领不盖棋盘，触发向外退场。
            float edge = descent < 0f ? 0.75f : Mathf.Lerp(1.06f, 0.76f, descent);
            if (finish >= 0f)
                edge += 0.34f * Smooth(finish);
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                SpanCorner(new Vector3(x * edge, lift, z * edge), x, z,
                    groundInk, _signal, white, breathe, exit);
            }

            if (descent >= 0f && descent < 1f)
            {
                // 只提示一处着地中心：小菱形和上方两条很短的运动线，不铺长光柱。
                float approach = Smooth((descent - 0.3f) / .7f);
                GroundDiamond(lift, Mathf.Lerp(.20f, .32f, approach), InkAlpha(_signal, .37f + approach * .30f));
                if (descent > .18f)
                {
                    var trail = InkAlpha(_signal, (1f - descent) * .55f);
                    var p = _payload.localPosition;
                    Ribbon(p + new Vector3(-.43f, .98f, 0f), p + new Vector3(-.45f, 1.48f, -.09f), .04f, trail);
                    Ribbon(p + new Vector3(.45f, .89f, .11f), p + new Vector3(.43f, 1.52f, .02f), .052f, trail);
                }
            }

            if (landed >= 0f && landed < 0.36f)
            {
                float t = landed / .36f;
                BrokenRing(Mathf.Lerp(.42f, 1.21f, Smooth(t)), lift + .005f,
                    .085f, InkAlpha(white, (1f - t) * .68f));
            }

            if (descent >= 0f && finish >= 0f)
            {
                // 解封亮线是一次性的离散脉冲；不出现悬浮卡、掉落战利品或稀有度颜色。
                float t = finish;
                BrokenRing(Mathf.Lerp(.31f, 1.57f, Smooth(t)), lift + .007f,
                    .09f, InkAlpha(t < .25f ? white : _signal, (1f - t) * .86f));
                if (t < .67f)
                    BrokenRing(Mathf.Lerp(.25f, 1.14f, Smooth(t)), .28f + t * .64f,
                        .046f, InkAlpha(_signal, (1f - t / .67f) * .73f));
            }
            if (descent < 0f && finish >= 0f)
            {
                // 作废／离场只撤掉标记，不播放已抽卡的闪光。
                GroundDiamond(lift, .16f * exit, InkAlpha(groundInk, exit * .35f));
            }

            _signalMesh.Clear();
            _signalMesh.SetVertices(_vertices);
            _signalMesh.SetColors(_colors);
            _signalMesh.SetTriangles(_indices, 0);
        }

        void SpanCorner(Vector3 p, int x, int z, Color32 dark, Color32 signal,
            Color32 white, float breathe, float exit)
        {
            var a = p + new Vector3(-x * .30f, 0f, 0f);
            var b = p + new Vector3(0f, 0f, -z * .30f);
            FlatLine(a, p, .155f, InkAlpha(dark, .86f * exit));
            FlatLine(p, b, .155f, InkAlpha(dark, .86f * exit));
            var inset = Vector3.up * .004f;
            FlatLine(a + inset, p + inset, .074f, InkAlpha(signal, breathe * exit));
            FlatLine(p + inset, b + inset, .074f, InkAlpha(signal, breathe * exit));
            var cap = Vector3.up * .008f;
            FlatLine(Vector3.Lerp(a, p, .52f) + cap, p + cap, .050f, InkAlpha(white, .84f * exit));
        }

        void BrokenRing(float radius, float y, float width, Color32 color)
        {
            // 四段随接触扩散，缺口维持像素可辨：不是地表上的持久宽色块。
            const int subdivisions = 36;
            for (int i = 0; i < subdivisions; i++)
            {
                if (i % 9 >= 6)
                    continue;
                float a = i * (2f * Mathf.PI / subdivisions);
                float b = (i + 1) * (2f * Mathf.PI / subdivisions);
                var sa = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var sb = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b));
                var up = Vector3.up * y;
                Quad(sa * (radius - width) + up, sa * radius + up,
                    sb * radius + up, sb * (radius - width) + up, color);
            }
        }

        void GroundDiamond(float y, float radius, Color32 color)
        {
            var right = new Vector3(radius, y, 0f);
            var down = new Vector3(0f, y, -radius);
            var left = new Vector3(-radius, y, 0f);
            var up = new Vector3(0f, y, radius);
            FlatLine(right, down, .064f, color);
            FlatLine(down, left, .064f, color);
            FlatLine(left, up, .064f, color);
            FlatLine(up, right, .064f, color);
        }

        void FlatLine(Vector3 a, Vector3 b, float width, Color32 color)
        {
            var pad = Vector3.Cross(b - a, Vector3.up).normalized * (width * .5f);
            Quad(a - pad, a + pad, b + pad, b - pad, color);
        }

        void Ribbon(Vector3 a, Vector3 b, float width, Color32 color)
        {
            var pad = new Vector3(width, 0f, width * .62f);
            Quad(a - pad, a + pad, b + pad, b - pad, color);
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color)
        {
            int start = _vertices.Count;
            _vertices.Add(a);
            _vertices.Add(b);
            _vertices.Add(c);
            _vertices.Add(d);
            for (int i = 0; i < 4; i++)
                _colors.Add(color);
            _indices.Add(start);
            _indices.Add(start + 1);
            _indices.Add(start + 2);
            _indices.Add(start);
            _indices.Add(start + 2);
            _indices.Add(start + 3);
        }

        static Color32 InkAlpha(Color32 c, float alpha)
        {
            c.a = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(alpha));
            return c;
        }

        void OnDestroy()
        {
            if (_signalMesh != null)
                Destroy(_signalMesh);
            if (_signalMaterial != null)
                Destroy(_signalMaterial);
        }
    }
}
