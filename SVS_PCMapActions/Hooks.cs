#nullable enable
using System;
using HarmonyLib;
using SV;

namespace SVS_PCMapActions
{
    internal static class Hooks
    {
        private static Harmony? _harmony;

        internal static void PatchAll()
        {
            if (_harmony != null) return;
            _harmony = Harmony.CreateAndPatchAll(typeof(Hooks), Plugin.GUID);
            Plugin.Info("[Hooks] Harmony patches installed.");
        }

        internal static void Unpatch()
        {
            try { _harmony?.UnpatchSelf(); } catch { }
            _harmony = null;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(SimulationScene), nameof(SimulationScene.Start))]
        private static void SimulationSceneStartPostfix(SimulationScene __instance)
        {
            try { MapActionMessage.Prepare(__instance); }
            catch (Exception ex) { Plugin.Warn($"[UI] Failed to prepare action line: {ex.Message}"); }
        }

        // Start is async (UniTaskVoid): the postfix runs before the UI wiring in
        // <Start>d__32 completes. PCMapActionsLogic waits for the button references
        // and decorates after the vanilla menu is openable.
        [HarmonyPostfix]
        [HarmonyPatch(typeof(SimulationUICtrl), "Start")]
        private static void SimulationUIStartPostfix(SimulationUICtrl __instance)
        {
            try
            {
                if (__instance.GetComponent<PCMapActionsLogic>() == null)
                    __instance.gameObject.AddComponent<PCMapActionsLogic>();
            }
            catch (Exception ex)
            {
                Plugin.Warn($"[Hooks] Failed to attach PCMapActionsLogic: {ex.Message}");
            }
        }
    }
}
