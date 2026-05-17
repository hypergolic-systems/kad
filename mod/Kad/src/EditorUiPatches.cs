// EditorUiPatches — Harmony bootstrap + patches that suppress the
// stock editor's mode-selector panel.
//
// EditorToolsUI's Start subscribes to four GameEvents that each
// SetActive(true) the panel under various editor lifecycle events
// (load, screen change, part created, restart). Hiding the panel
// once is not enough — those subscriptions would silently restore
// it the next time the player picks up a part or loads a craft.
// So we prefix Start with a deactivate + return-false: the panel
// is hidden from frame one and never subscribes to anything.

using HarmonyLib;
using UnityEngine;

namespace Kad
{
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class HarmonyBootstrap : MonoBehaviour
    {
        private const string HarmonyId = "net.alxandria.kad";

        private void Start()
        {
            new Harmony(HarmonyId).PatchAll(typeof(HarmonyBootstrap).Assembly);
        }
    }

    [HarmonyPatch(typeof(EditorToolsUI), "Start")]
    internal static class Patch_EditorToolsUI_Start
    {
        private static bool Prefix(EditorToolsUI __instance)
        {
            __instance.gameObject.SetActive(false);
            return false;
        }
    }

    // ApplicationLauncher (the stock app bar — engineer's report,
    // dV calc, encyclopedia, plus any modded buttons) is a single
    // DontDestroyOnLoad singleton that lives across all scenes. Its
    // own StartupSequence re-Shows the launcher on every scene
    // load, and despawn-from-facility GameEvents call Show() too.
    // We only want it gone in the editor, so we no-op Show() while
    // HighLogic.LoadedScene == EDITOR. EditorUiHider follows up
    // with an explicit Hide() so the initial state matches.
    [HarmonyPatch(typeof(KSP.UI.Screens.ApplicationLauncher), "Show")]
    internal static class Patch_ApplicationLauncher_Show
    {
        private static bool Prefix()
        {
            return HighLogic.LoadedScene != GameScenes.EDITOR;
        }
    }
}
