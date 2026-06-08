using UnityEngine;

namespace ZeroGravityExtraction.Services
{
    // Baked-in, dialed-in placement so it doesn't clutter the config. All in the pad's local space.
    internal static class AnchorSettings
    {
        public static readonly Vector3 GrabOffset = new Vector3(0f, 1.55f, -1.5f);
        public const float Size = 0.15f;        // grab/poke footprint
        public const float PokeHeight = 3f;     // tall poke column so it's easy to reach
        public const float ZoneRadius = 2.5f;   // drone-mode float zone width
        public const float ZoneHeight = 6f;     // drone-mode float column height
    }
}
