// Harmony patch + bootstrap. Replaces the per-frame icon scaling
// polling we used to do in KadAddon.LateUpdate with a one-shot
// postfix on EditorLogicBase.AssignAttachIcon — the method that
// instantiates each AttachNode.icon and sets its localScale. By
// rescaling immediately after KSP's own setter, we touch the icon
// once per creation (rather than every frame for every part in the
// scene), and the corrected size is in place before the next
// attach-check ray-vs-bounds test reads it.

using HarmonyLib;
using UnityEngine;

namespace Kad
{
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class HarmonyBootstrap : MonoBehaviour
    {
        private const string LogPrefix = "[KAD/harmony] ";
        private const string HarmonyId = "net.alxandria.kad";

        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
            try
            {
                Harmony harmony = new Harmony(HarmonyId);
                harmony.PatchAll(typeof(HarmonyBootstrap).Assembly);
                Debug.Log(LogPrefix + "patches applied");
            }
            catch (System.Exception e)
            {
                Debug.LogError(LogPrefix + "patch installation failed: " + e);
            }
        }
    }

    // Prefix + postfix on EditorLogicBase.AssignAttachIcon. KSP
    // only sets `node.icon.transform.localScale` inside the
    // `if (node.icon == null)` branch — i.e. exactly once when the
    // icon is first instantiated. On subsequent calls that block is
    // skipped (the icon already exists), so a postfix that blindly
    // multiplied by MiniScale every frame would compound: 0.2 →
    // 0.04 → 0.008 → invisible.
    //
    // The prefix captures "was the icon null before the original
    // ran" into __state (Harmony's per-call scratch slot). The
    // postfix multiplies by MiniScale only when __state is true,
    // i.e. when this call is the one that actually created the
    // icon. Subsequent calls leave the already-scaled icon alone.
    //
    // The method is protected; Harmony patches it by name regardless
    // of access level.
    [HarmonyPatch(typeof(EditorLogicBase), "AssignAttachIcon")]
    public static class EditorLogicBase_AssignAttachIcon_Patch
    {
        public static void Prefix(AttachNode node, out bool __state)
        {
            __state = (node != null && node.icon == null);
        }

        public static void Postfix(AttachNode node, bool __state)
        {
            if (!__state) return;
            if (node == null || node.icon == null) return;
            node.icon.transform.localScale =
                node.icon.transform.localScale * KadAddon.MiniScale;
        }
    }
}
