using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace Senze.Mulo.Client
{
    [BepInPlugin(MuloIdentity.ClientGuid, "Senze - Mulo", MuloIdentity.Version)]
    [BepInDependency("com.morebotsapi.tacticaltoaster", "2.1.2")]
    [BepInDependency("com.wtt.commonlib", "3.0.8")]
    [BepInDependency("xyz.drakia.bigbrain", "1.5.0")]
    [BepInDependency("xyz.drakia.waypoints", "1.9.0")]
    [BepInDependency("me.sol.sain", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        private Harmony _harmony;
        private MuloMenuPresentation _menu;
        private static ConfigEntry<bool> _supportLogging;
        private static ManualLogSource _log;
        internal static bool EncounterLogging => _supportLogging != null && _supportLogging.Value;

        private void Awake()
        {
            _log = Logger;
            _supportLogging = Config.Bind("Support", "Enable support logging", false,
                "Write encounter information for troubleshooting. Leave disabled during normal play.");
            MuloBrainIntegration.Register();
            _menu = new MuloMenuPresentation(this, Config, Logger, System.IO.Path.GetDirectoryName(Info.Location));
            _harmony = new Harmony(MuloIdentity.ClientGuid);
            _harmony.PatchAll(typeof(Plugin).Assembly);
            MuloSainCompatibility.InstallIfPresent(_harmony);
        }

        internal static void LogEncounter(string message)
        {
            if (EncounterLogging)
                _log.LogInfo(message);
        }

        internal static void LogVoiceUnavailable()
        {
            _log.LogWarning("Mulo native voice playback could not be confirmed; automatic attempts are limited to three.");
        }

        private void Update()
        {
            _menu?.Update();
            MuloSmokeVisual.Update();
            foreach (var encounter in MuloRaid.Encounters.Values)
                encounter.Tick();
        }

        private void OnDestroy()
        {
            _menu?.Dispose();
            _harmony?.UnpatchSelf();
            MuloSmokeVisual.Clear();
            MuloVoice.Dispose();
        }
    }
}
