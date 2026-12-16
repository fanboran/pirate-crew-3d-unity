using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>复用原生道具与 PostLine 材质；单资源入口只登记表现资产。</summary>
    public sealed class ProjectilePropViewArt : ScriptableObject
    {
        [SerializeField] GameObject springBanana;
        [SerializeField] Material tokenCoral, tokenInk, tokenAmber, tokenIvory;

        internal const string ResourceKey = "GameplayProps/ProjectilePropViewArt";
        internal const string AlertTokenKey = "GameplayProps/DynamiteAlertToken";
        internal GameObject Banana => springBanana;

        internal bool TryColorAlertToken(GameObject model)
        {
            bool body = false, face = false, amber = false, alert = false;
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                string part = r.name;
                Material mat;
                if (part.StartsWith("ArcadeBody", System.StringComparison.Ordinal))
                { mat = tokenCoral; body = true; }
                else if (part.StartsWith("ArcadeFace", System.StringComparison.Ordinal))
                { mat = tokenInk; face = true; }
                else if (part.StartsWith("ArcadeAmber", System.StringComparison.Ordinal))
                { mat = tokenAmber; amber = true; }
                else if (part.StartsWith("ArcadeAlert", System.StringComparison.Ordinal))
                { mat = tokenIvory; alert = true; }
                else return false;

                if (mat == null) return false;
                r.sharedMaterial = mat;
            }
            return body && face && amber && alert;
        }
    }
}
