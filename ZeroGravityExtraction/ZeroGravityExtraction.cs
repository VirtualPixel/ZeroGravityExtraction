using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using ZeroGravityExtraction.Configuration;

namespace ZeroGravityExtraction
{
    [BepInPlugin("Vippy.ZeroGravityExtraction", "ZeroGravityExtraction", BuildInfo.Version)]
    public class ZeroGravityExtraction : BaseUnityPlugin
    {
        internal static ZeroGravityExtraction Instance { get; private set; } = null!;
        internal new static ManualLogSource Logger => Instance.BaseLogger;
        private ManualLogSource BaseLogger => base.Logger;
        internal Harmony? Harmony { get; set; }

        private void Awake()
        {
            Instance = this;
            gameObject.transform.parent = null;
            gameObject.hideFlags = HideFlags.HideAndDontSave;

            PluginConfig.Init(Config);

            Harmony ??= new Harmony(Info.Metadata.GUID);
            Harmony.PatchAll();

            Logger.LogInfo($"{Info.Metadata.GUID} v{Info.Metadata.Version} loaded.");
        }

        internal static void LogInfo(string msg)
        {
            if (PluginConfig.LoggingLevel.Value >= VerbosityLevel.Debug)
                Logger.LogInfo(msg);
        }

        internal static void LogVerbose(string msg)
        {
            if (PluginConfig.LoggingLevel.Value >= VerbosityLevel.Verbose)
                Logger.LogDebug(msg);
        }
    }
}
