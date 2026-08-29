using HarmonyLib;
using ZeroGravityExtraction.Services;

namespace ZeroGravityExtraction.Patches
{
    // The grab spot is built locally on every client, so its PhotonView never gets a real ID:
    // nothing network-spawns it, and there is nothing on it worth syncing anyway since AnchorLock
    // pins it in place. StaticGrabObject still fires an RPC through that view every time someone
    // grabs or lets go, and PUN answers each one with "Illegal view ID: 0" in the console and puts
    // the event on the wire regardless. The toggle rides PunManager's own view instead, so on our
    // spot those calls are pure noise. Everything else keeps its networking.
    [HarmonyPatch(typeof(StaticGrabObject))]
    internal class StaticGrabObjectPatch
    {
        [HarmonyPatch(nameof(StaticGrabObject.GrabStarted))]
        [HarmonyPrefix]
        public static bool GrabStarted(StaticGrabObject __instance) => !IsPadAnchor(__instance);

        [HarmonyPatch(nameof(StaticGrabObject.GrabEnded))]
        [HarmonyPrefix]
        public static bool GrabEnded(StaticGrabObject __instance) => !IsPadAnchor(__instance);

        [HarmonyPatch(nameof(StaticGrabObject.GrabLink))]
        [HarmonyPrefix]
        public static bool GrabLink(StaticGrabObject __instance) => !IsPadAnchor(__instance);

        private static bool IsPadAnchor(StaticGrabObject grab) => grab.GetComponent<PadAnchor>() != null;
    }
}
