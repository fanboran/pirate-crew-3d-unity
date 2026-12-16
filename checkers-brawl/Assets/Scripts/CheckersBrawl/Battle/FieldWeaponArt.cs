using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>Player-build reference to the original Blender anchor; do not duplicate mesh or materials.</summary>
    public sealed class FieldWeaponArt : ScriptableObject
    {
        [SerializeField] GameObject cloudAnchor, votiveDoll;
        [SerializeField] Material orbitalHull, orbitalTrim, orbitalGlass, orbitalGlow, orbitalDark;
        internal GameObject CloudAnchor => cloudAnchor;
        internal GameObject VotiveDoll => votiveDoll;
        internal void SetOrbitalMaterial(Renderer part)
        {
            string name = part.gameObject.name;
            Material material = name.StartsWith("OrbHull", System.StringComparison.Ordinal) ? orbitalHull
                : name.StartsWith("OrbTrim", System.StringComparison.Ordinal) ? orbitalTrim
                : name.StartsWith("OrbGlass", System.StringComparison.Ordinal) ? orbitalGlass
                : name.StartsWith("OrbGlow", System.StringComparison.Ordinal) ? orbitalGlow : orbitalDark;
            if (material != null) part.sharedMaterial = material;
        }
        internal const string ResourceKey = "GameplayProps/FieldWeaponArt";
    }
}
