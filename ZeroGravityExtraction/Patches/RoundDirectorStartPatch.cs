using HarmonyLib;
using UnityEngine;
using ZeroGravityExtraction.Services;

namespace ZeroGravityExtraction.Patches
{
    // RoundDirector spawns once per level and owns the dollar-haul list we read from,
    // so its Start is where we stand up the float service. Guarded so a second level
    // load doesn't create a duplicate; an existing service instead resets its per-level
    // maps, since the previous level's anchors and affects died with their scene and
    // stale entries could collide with recycled instance IDs.
    [HarmonyPatch(typeof(RoundDirector), "Start")]
    internal class RoundDirectorStartPatch
    {
        private static ZeroGravityPadService? _service;

        [HarmonyPostfix]
        public static void Postfix()
        {
            if (_service != null)
            {
                _service.ResetLevelState();
                return;
            }

            var go = new GameObject("ZeroGravityExtraction_Service");
            _service = go.AddComponent<ZeroGravityPadService>();
            Object.DontDestroyOnLoad(go);
            ZeroGravityExtraction.LogVerbose("Float service created.");
        }

        // Lets a destroyed service null the static instead of haunting it.
        internal static void ServiceGone(ZeroGravityPadService service)
        {
            if (_service == service) _service = null;
        }
    }
}
