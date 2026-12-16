using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>武器根碰撞不变；使用自制幻想造型和充能颜色以明确物件状态。</summary>
    public sealed class BoardFieldItemView : MonoBehaviour
    {
        readonly Material[] _materials = new Material[4];
        Transform _shape;
        Color _idleAccent;
        LineRenderer _warning;
        public bool IsBright { get; private set; }
        static readonly int Face = Shader.PropertyToID("_BaseColor");
        static readonly int Legacy = Shader.PropertyToID("_Color");

        internal static BoardFieldItemView Attach(Transform root, string key, Vector3 half)
        {
            var asset = Resources.Load<GameObject>("GameplayProps/" + key);
            if (asset == null) return null;
            var old = root.GetComponentsInChildren<Renderer>();
            var view = Instantiate(asset, root, false);
            view.name = key + "View";
            var meshes = view.GetComponentsInChildren<MeshRenderer>();
            if (meshes.Length == 0)
            {
                Destroy(view);
                return null;
            }
            var driver = view.AddComponent<BoardFieldItemView>();
            driver._shape = view.transform;
            bool glow = key == "GlowSprite";
            driver._idleAccent = glow ? new Color(.30f, .90f, .63f) : new Color(.36f, .61f, 1f);
            driver._materials[0] = PixelartMaterialFactory.Create(key + "Body",
                glow ? new Color(.25f, .62f, .55f) : new Color(.54f, .34f, .83f));
            driver._materials[1] = PixelartMaterialFactory.Create(key + "Accent", driver._idleAccent);
            driver._materials[2] = PixelartMaterialFactory.Create(key + "Ink", new Color(.09f, .12f, .22f));
            driver._materials[3] = PixelartMaterialFactory.Create(key + "Highlight", new Color(1f, .94f, .62f));
            foreach (var renderer in meshes)
            {
                string name = renderer.gameObject.name;
                int mat = name.StartsWith("FieldAccent", System.StringComparison.Ordinal) ? 1
                    : name.StartsWith("FieldInk", System.StringComparison.Ordinal) ? 2
                    : name.StartsWith("FieldLight", System.StringComparison.Ordinal) ? 3 : 0;
                if (driver._materials[mat] == null)
                {
                    Destroy(view);
                    return null;
                }
                renderer.sharedMaterial = driver._materials[mat];
            }
            var bounds = BoundsOf(meshes);
            if (bounds.size.y < .001f || bounds.size.x < .001f || bounds.size.z < .001f)
            {
                Destroy(view);
                return null;
            }
            Vector3 wanted = half * 2f;
            float scale = Mathf.Min(wanted.x / bounds.size.x, Mathf.Min(wanted.y / bounds.size.y, wanted.z / bounds.size.z));
            view.transform.localScale *= scale;
            bounds = BoundsOf(meshes);
            view.transform.position += root.position - bounds.center + Vector3.down * (half.y - bounds.extents.y);
            foreach (var renderer in old) renderer.enabled = false;
            return driver;
        }

        internal void Glow(bool bright, float progress, Vector3 ground)
        {
            IsBright = bright;
            var accent = bright ? Color.Lerp(new Color(1f, .79f, .25f), new Color(1f, .40f, .76f),
                Mathf.Clamp01(progress)) : _idleAccent;
            var mat = _materials[1];
            if (mat != null)
            {
                if (mat.HasProperty(Face)) mat.SetColor(Face, accent);
                if (mat.HasProperty(Legacy)) mat.SetColor(Legacy, accent);
            }
            if (!bright)
            {
                if (_warning != null) _warning.enabled = false;
                return;
            }
            if (_warning == null)
            {
                _warning = BoardGlowPulseView.MakeLine(_shape.parent, "GlowWarningOutline", mat);
                _warning.useWorldSpace = true;
            }
            var stand = ground + Vector3.up * .095f;
            float r = ProjectileTriggerRules.ProximityRadiusUnits;
            BoardGlowPulseView.Ring(_warning, stand, r * (.88f + .12f * Mathf.Clamp01(progress)));
            _warning.enabled = true;
        }

        static Bounds BoundsOf(Renderer[] meshes)
        {
            var world = meshes[0].bounds;
            for (int i = 1; i < meshes.Length; i++) world.Encapsulate(meshes[i].bounds);
            return world;
        }

        void OnDestroy()
        {
            if (_warning != null) Destroy(_warning.gameObject);
            foreach (var mat in _materials)
                if (mat != null) Destroy(mat);
        }
    }
}
