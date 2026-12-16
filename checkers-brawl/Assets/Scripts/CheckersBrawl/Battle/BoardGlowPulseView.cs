using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed class BoardGlowPulseView : MonoBehaviour
    {
        LineRenderer _line;
        Material _paint;
        Vector3 _seat;
        float _radius, _elapsed;
        const float Duration = .48f;
        const int Segments = 32;

        internal static void Spawn(Transform parent, Vector3 seat, float radius)
        {
            var paint = PixelartMaterialFactory.Create("GlowSpriteColorWave", new Color(.40f, .96f, 1f));
            if (paint == null) return;
            var line = MakeLine(parent, "GlowSpriteColorWave", paint);
            var view = line.gameObject.AddComponent<BoardGlowPulseView>();
            view._line = line;
            view._paint = paint;
            view._seat = seat + Vector3.up * .08f;
            view._radius = radius;
            Ring(line, view._seat, .22f);
        }

        internal static LineRenderer MakeLine(Transform parent, string name, Material paint)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            var line = root.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = paint;
            line.startWidth = line.endWidth = .095f;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        internal static void Ring(LineRenderer line, Vector3 seat, float radius)
        {
            line.positionCount = Segments;
            line.loop = true;
            for (int i = 0; i < Segments; i++)
            {
                float a = 2f * Mathf.PI * i / Segments;
                line.SetPosition(i, seat + new Vector3(Mathf.Sin(a) * radius, 0f, Mathf.Cos(a) * radius));
            }
        }

        void Update()
        {
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / Duration);
            Ring(_line, _seat, Mathf.Lerp(.22f, _radius, t));
            _line.startWidth = _line.endWidth = Mathf.Lerp(.21f, .018f, t);
            if (_elapsed >= Duration) Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (_paint != null) Destroy(_paint);
        }
    }
}
