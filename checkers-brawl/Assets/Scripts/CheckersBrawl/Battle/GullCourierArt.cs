using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed class GullCourierArt : ScriptableObject
    {
        [SerializeField] Mesh body, wing;
        [SerializeField] Material ivory, steel, ribbon;
        [SerializeField] GameObject parcel;
        internal Mesh Body => body;
        internal Mesh Wing => wing;
        internal Material Ivory => ivory;
        internal Material Steel => steel;
        internal Material Ribbon => ribbon;
        internal GameObject Parcel => parcel;
        internal const string Key = "GameplayProps/GullCourierArt";
    }
}
