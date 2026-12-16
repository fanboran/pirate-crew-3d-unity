using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>Player-build reference to the original Blender anchor; do not duplicate mesh or materials.</summary>
    public sealed class FieldWeaponArt : ScriptableObject
    {
        [SerializeField] GameObject cloudAnchor;
        internal GameObject CloudAnchor => cloudAnchor;
        internal const string ResourceKey = "GameplayProps/FieldWeaponArt";
    }
}
