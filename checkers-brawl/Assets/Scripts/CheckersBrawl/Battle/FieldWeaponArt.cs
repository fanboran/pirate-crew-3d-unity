using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>Player-build reference to the original Blender anchor; do not duplicate mesh or materials.</summary>
    public sealed class FieldWeaponArt : ScriptableObject
    {
        [SerializeField] GameObject cloudAnchor, votiveDoll;
        internal GameObject CloudAnchor => cloudAnchor;
        internal GameObject VotiveDoll => votiveDoll;
        internal const string ResourceKey = "GameplayProps/FieldWeaponArt";
    }
}
