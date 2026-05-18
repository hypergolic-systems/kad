// VabMultiCraftSpawner — prototype scene addon that loads two
// instances of the player's Ariane 5 craft into the VAB at symmetric
// world-space offsets. Validates the CraftStage abstraction for
// future multi-craft work; not wired to any UI.
//
// Timing: we subscribe to GameEvents.onGUIEditorToolbarReady — the
// same hook EditorUiHider uses. By the time it fires, EditorLogic
// is live and stock init has fully run, so the one-shot
// on_shipLoaded / on_podSelect / on_newShip events have already
// iterated Part.allParts and removed parts not in
// EditorLogic.fetch.ship. Spawning earlier would let those events
// destroy our parts immediately.

using System.IO;
using UnityEngine;

namespace Kad
{
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public class VabMultiCraftSpawner : MonoBehaviour
    {
        private const float Spacing = 30f;

        private static string ArianePath =>
            Path.Combine(KSPUtil.ApplicationRootPath, "Ships", "VAB", "Ariane 5.craft");

        private void Awake()
        {
            GameEvents.onGUIEditorToolbarReady.Add(OnToolbarReady);
        }

        private void OnDestroy()
        {
            GameEvents.onGUIEditorToolbarReady.Remove(OnToolbarReady);
            foreach (CraftStage stage in CraftStage.All.ToArray())
            {
                stage.Destroy();
            }
        }

        private void OnToolbarReady()
        {
            // Disabled while we wire actual part picking — the empty VAB
            // lets the first hotkey/picker pickup become the new root via
            // stock's OnPodSpawn. Re-enable by uncommenting:
            // CraftStage.Load(ArianePath, new Vector3(-Spacing / 2f, 0f, 0f));
            // CraftStage.Load(ArianePath, new Vector3( Spacing / 2f, 0f, 0f));
            // Debug.Log($"[KAD] spawned {CraftStage.All.Count} stages");
        }
    }
}
