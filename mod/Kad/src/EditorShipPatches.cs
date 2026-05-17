// EditorShipPatches — Harmony patches that stop the stock editor
// from auto-restoring a craft into EditorLogic.fetch.ship when the
// VAB/SPH scene starts.
//
// Stock behavior: EditorLogic.StartEditor's switch on
// EditorDriver.StartupBehaviour defaults to LOAD_FROM_CACHE
// (EditorLogic.cs:857-873). When the player exits the editor with
// a craft in progress, KSP stashes its ConfigNode in the static
// ShipConstruction.ShipConfig; on the next EDITOR entry that field
// is non-null and EditorLogic calls the parameterless
// ShipConstruction.LoadShip() (ShipConstruction.cs:245) to repopulate
// EditorLogic.fetch.ship from it.
//
// KAD owns the in-VAB craft state via CraftStage; we don't want the
// stock auto-restore to slip another (invisible-to-us) craft into
// the scene. Prefixing the parameterless LoadShip with return-false
// leaves the freshly-created empty ShipConstruct in place — the
// `if (ship != null)` guard at EditorLogic.cs:874 handles the null
// return cleanly. The parameterized LoadShip(string filePath) that
// CraftStage uses is a distinct overload and is not affected.

using System;
using HarmonyLib;

namespace Kad
{
    [HarmonyPatch(typeof(ShipConstruction), nameof(ShipConstruction.LoadShip), new Type[0])]
    internal static class Patch_ShipConstruction_LoadShip_NoAutoRestore
    {
        private static bool Prefix()
        {
            return false;
        }
    }
}
