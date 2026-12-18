using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>Just the push that the player changed: wind strokes run toward and past the canopy.</summary>
    sealed class ParasolFanView : MonoBehaviour
    {
        readonly LineRenderer[] _strokes = new LineRenderer[3];
        Material _ink;

        internal static ParasolFanView Attach(Transform projectile)
        {
            var ink = PixelartMaterialFactory.CreateTransparentUnlit("ParasolFans",
                new Color(.62f, 1f, .94f, .92f), depthTest: true);
            if (ink == null) return null;
            var root = new GameObject("ParasolFanDirection");
            root.transform.SetParent(projectile, false);
            var view = root.AddComponent<ParasolFanView>();
            view._ink = ink;
            for (int i = 0; i < view._strokes.Length; i++)
            {
                var line = BoardGlowPulseView.MakeLine(root.transform, "Wind_" + i, ink);
                line.positionCount = 3;
                line.startWidth = .08f;
                line.endWidth = .035f;
                view._strokes[i] = line;
            }
            return view;
        }

        internal void UpdateDirection(Vector3 canopy, Vector3 impulse)
        {
            float strength = impulse.magnitude;
            gameObject.SetActive(strength > .01f);
            if (strength <= .01f) return;
            Vector3 forward = impulse / strength;
            Vector3 lateral = Vector3.Cross(Vector3.up, forward);
            float age = Time.unscaledTime * 2.6f;
            for (int i = 0; i < _strokes.Length; i++)
            {
                float travel = Mathf.Repeat(age + i * .31f, 1f);
                Vector3 head = canopy + forward * Mathf.Lerp(-1.35f, .66f, travel)
                    + lateral * ((i - 1) * .46f) + Vector3.up * (.12f + i * .09f);
                _strokes[i].SetPosition(0, head - forward * .48f);
                _strokes[i].SetPosition(1, head);
                _strokes[i].SetPosition(2, head - forward * .15f + lateral * .12f);
            }
        }

        void OnDestroy()
        {
            if (_ink != null) Destroy(_ink);
        }
    }
}
