using UnityEngine;

namespace CheckersBrawl.Battle
{
    // Launched only under the opt-in after the regular menu reaches Battle. The input component runs before
    // the camera rig; this separate component runs after production camera and weather LateUpdates.
    [DefaultExecutionOrder(10000)]
    internal sealed class OffscreenSubmitLoop : MonoBehaviour
    {
        internal LocalDuelSnowOrbit Owner;
        void LateUpdate()
        {
            if (Owner != null) Owner.SubmitOffscreen();
        }
    }
}
