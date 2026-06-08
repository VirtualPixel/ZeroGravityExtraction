using HarmonyLib;
using ZeroGravityExtraction.Services;

namespace ZeroGravityExtraction.Patches
{
    // Attach our networking component to PunManager's GameObject so its PhotonView can dispatch
    // the pad-toggle RPC. Runs on every client that has the mod.
    [HarmonyPatch(typeof(PunManager), "Awake")]
    internal class PunManagerPatch
    {
        [HarmonyPostfix]
        public static void Postfix(PunManager __instance)
        {
            if (__instance.GetComponent<ZeroGravityNet>() == null)
                __instance.gameObject.AddComponent<ZeroGravityNet>();
        }
    }
}
