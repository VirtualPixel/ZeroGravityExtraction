using BepInEx.Configuration;

namespace ZeroGravityExtraction.Configuration
{
    public enum VerbosityLevel
    {
        Off = 0,
        Debug = 1,
        Verbose = 2
    }

    // How hard something has to hit the spot to flip the pad. Low trips on a gentle nudge,
    // High needs a real throw; Medium is the sweet spot.
    public enum PokeSpeedLevel
    {
        Low,
        Medium,
        High
    }

    internal static class PluginConfig
    {
        public static ConfigEntry<bool> Enabled = null!;
        public static ConfigEntry<bool> VanillaPlus = null!;
        public static ConfigEntry<bool> NonHostButton = null!;

        public static ConfigEntry<bool> FloatValuables = null!;
        public static ConfigEntry<bool> FloatItems = null!;
        public static ConfigEntry<bool> FloatWeapons = null!;
        public static ConfigEntry<bool> FloatPlayers = null!;
        public static ConfigEntry<bool> FloatEnemies = null!;

        public static ConfigEntry<PokeSpeedLevel> PokeSpeed = null!;
        public static ConfigEntry<VerbosityLevel> LoggingLevel = null!;

        public static void Init(ConfigFile config)
        {
            Enabled = config.Bind(
                "General",
                "Enabled",
                true,
                "Master switch."
            );

            VanillaPlus = config.Bind(
                "General",
                "Vanilla+",
                false,
                "Off: the whole active pad is zero-gravity, toggled by poking the spot. On: only a drone latched onto the pad floats a zone there."
            );

            NonHostButton = config.Bind(
                "General",
                "Non-host button",
                true,
                "Let players without the mod flip a pad by poking the spot with something fast — a tumbling Semibot, a thrown valuable, a dead head. Turn it off to keep toggling to modded players grabbing the spot."
            );

            PokeSpeed = config.Bind(
                "General",
                "Poke speed",
                PokeSpeedLevel.Medium,
                "How hard you have to hit the spot to toggle it. Low trips on a gentle nudge; High needs a fast throw. Only matters with the non-host button on."
            );

            FloatValuables = config.Bind("What floats", "Valuables", true, "Float the loot you're extracting.");
            FloatItems = config.Bind("What floats", "Items", true, "Float tools, carts and other non-weapon props.");
            FloatWeapons = config.Bind("What floats", "Weapons", true, "Float guns, melee weapons, grenades, mines and launchers.");
            FloatPlayers = config.Bind("What floats", "Players", true, "Float Semibots in the pad.");
            FloatEnemies = config.Bind("What floats", "Enemies", true, "Float enemies in the pad.");

            LoggingLevel = config.Bind(
                "General",
                "LogLevel",
                VerbosityLevel.Off,
                "Off: errors and one-time setup only. Debug: each effect. Verbose: full trace."
            );
        }

        // The poke level as a speed in m/s — the threshold a moving object must beat to flip a pad.
        public static float PokeSpeedMetersPerSecond()
        {
            return PokeSpeed.Value switch
            {
                PokeSpeedLevel.Low => 2f,
                PokeSpeedLevel.High => 7f,
                _ => 4f
            };
        }
    }
}
