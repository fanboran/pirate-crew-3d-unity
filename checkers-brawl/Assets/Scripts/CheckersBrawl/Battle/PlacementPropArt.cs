using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>本地正式武器美术引用；碰撞不取模型边角，由放置规则统一给出。</summary>
    public sealed class PlacementPropArt : ScriptableObject
    {
        [SerializeField] GameObject barricade;
        [SerializeField] Material prismBase, prismGlass, prismRay, prismCap;

        internal static bool Attach(WeaponId item, Transform root, Vector3 half)
        {
            var art = Resources.Load<PlacementPropArt>("GameplayProps/PlacementPropArt");
            if (art == null) return false;
            bool prism = item == WeaponId.GunpowderBarrel;
            var prefab = prism ? Resources.Load<GameObject>("GameplayProps/PrismChainBlock") : art.barricade;
            if (prefab == null) return false;

            var view = Instantiate(prefab, root);
            view.name = prism ? "PrismRelayView" : "BarricadeCrateView";
            var meshes = view.GetComponentsInChildren<MeshRenderer>();
            if (meshes.Length == 0) return false;
            if (view.GetComponentInChildren<Collider>(true) != null
                || view.GetComponentInChildren<Rigidbody>(true) != null
                || view.GetComponentInChildren<MonoBehaviour>(true) != null)
                return false;
            if (prism)
            {
                foreach (var renderer in meshes)
                {
                    string label = renderer.gameObject.name;
                    Material m = label.StartsWith("PrismBase", System.StringComparison.Ordinal) ? art.prismBase
                        : label.StartsWith("PrismGlass", System.StringComparison.Ordinal) ? art.prismGlass
                        : label.StartsWith("PrismRay", System.StringComparison.Ordinal) ? art.prismRay
                        : label.StartsWith("PrismCap", System.StringComparison.Ordinal) ? art.prismCap : null;
                    if (m == null) return false;
                    renderer.sharedMaterial = m;
                }
            }

            Bounds bounds = WorldBounds(meshes);
            if (bounds.size.x < .01f || bounds.size.y < .01f || bounds.size.z < .01f) return false;
            Vector3 initial = view.transform.localScale;
            view.transform.localScale = Vector3.Scale(initial, new Vector3(
                half.x * 2f / bounds.size.x, half.y * 2f / bounds.size.y, half.z * 2f / bounds.size.z));
            view.transform.position += root.position - WorldBounds(meshes).center;
            return true;
        }

        static Bounds WorldBounds(MeshRenderer[] pieces)
        {
            Bounds bounds = pieces[0].bounds;
            for (int i = 1; i < pieces.Length; i++) bounds.Encapsulate(pieces[i].bounds);
            return bounds;
        }
    }
}
