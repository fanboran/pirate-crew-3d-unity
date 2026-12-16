using System;

namespace CheckersBrawl.OutlineLab
{
    [Flags]
    public enum ShowcaseState { Normal=0, Ready=1, Locked=2, Hazard=4, Selected=8 }

    /// <summary>One prominent condition, one optional independent selection marker.
    /// A state does not change the bottom rarity data or actor team affiliation.</summary>
    public static class OutlineLabStateRules
    {
        public static ShowcaseState Resolve(ShowcaseState flags)
        {
            if ((flags & ShowcaseState.Hazard) != 0) return ShowcaseState.Hazard;
            if ((flags & ShowcaseState.Locked) != 0) return ShowcaseState.Locked;
            if ((flags & ShowcaseState.Ready) != 0) return ShowcaseState.Ready;
            return flags & ShowcaseState.Selected;
        }

        public static bool ShowSelectionCorners(ShowcaseState flags) => (flags & ShowcaseState.Selected) != 0;
    }
}
