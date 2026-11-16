#nullable enable
using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;

namespace SVS_PCMapActions
{
    // NOTE: no [BepInProcess] on purpose — the game exe name varies by build,
    // and a wrong name would silently prevent loading.
    [BepInPlugin(GUID, PLUGIN_NAME, VERSION)]
    public class Plugin : BasePlugin
    {
        public const string PLUGIN_NAME = "SVS_PCMapActions";
        public const string COPYRIGHT = "Copyright © TerminalHash 2026";
        public const string COMPANY = "SVS_PCMapActions";

        public const string GUID = "th.SVS.PCMapActions";
        public const string VERSION = "1.0.0";

        internal static new ManualLogSource Log = null!;

        public static ConfigEntry<bool> VerboseLog = null!;
        public static ConfigEntry<bool> PassHorny = null!;
        public static ConfigEntry<int> Duration = null!;

        public override void Load()
        {
            Log = base.Log;

            VerboseLog = Config.Bind("Logging", "Debug log", false,
                "Toggle additional lines for debug purpose.");

            PassHorny = Config.Bind("Behavior", "Bypass horny condition for Masturbation", false,
                "Allow to use Masturbation action without being a horny");

            Duration = Config.Bind("Behavior", "Masturbation duration (seconds)", 30,
                new ConfigDescription(
                    "How long the PC keeps the masturbation idle animation before the idle behaviour may replace it. " +
                    "The action still stops on a second click or when the PC moves.",
                    new AcceptableValueRange<int>(5, 3600)));

            // MonoBehaviour types injected at runtime must be registered before
            // AddComponent is used.
            try { ClassInjector.RegisterTypeInIl2Cpp<PCMapActionsLogic>(); }
            catch (Exception ex) { Log.LogWarning($"[UI] Type registration failed: {ex.Message}"); }

            try { Hooks.PatchAll(); }
            catch (Exception ex) { Log.LogWarning($"[Hooks] Setup failed: {ex}"); }

            Info($"{PLUGIN_NAME} v{VERSION} loaded.");
        }

        public override bool Unload()
        {
            Hooks.Unpatch();
            return true;
        }

        internal static void Info(string message)
        {
            try { if (VerboseLog.Value) Log.LogInfo(message); } catch { }
        }

        internal static void Warn(string message) => Log.LogWarning(message);
    }
}
