using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>Build references to the existing original fruit and PostLine palette.</summary>
    public sealed class CherrySplitArt : ScriptableObject
    {
        [SerializeField] GameObject fruit;
        [SerializeField] Material mint, darkMint;
        internal GameObject Fruit => fruit;
        internal Material Mint => mint;
        internal Material DarkMint => darkMint;
        internal const string ResourceKey = "GameplayProps/CherrySplitArt";
    }
}
