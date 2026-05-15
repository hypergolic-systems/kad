// KAD addon entry point.
//
// Scoped to KSP's editor scenes (VAB / SPH) via KSPAddon.EditorAny.
// Stock KSP spawns one instance per editor entry, tears it down on
// exit; that lifecycle suits us because everything KAD does — part
// manipulation, blueprints, the Dragonglass overlay panel — is
// editor-only. No DontDestroyOnLoad.

using UnityEngine;

namespace Kad
{
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public class KadAddon : MonoBehaviour
    {
        private const string LogPrefix = "[KAD] ";

        private void Start()
        {
            Debug.Log(LogPrefix + "addon loaded (" + HighLogic.LoadedScene + ")");
        }

        private void OnDestroy()
        {
            Debug.Log(LogPrefix + "addon destroyed");
        }
    }
}
