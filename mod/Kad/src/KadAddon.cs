// KAD addon entry point.
//
// Editor-scoped (KSPAddon.EditorAny). Implements a forced-perspective
// "TARDIS" mode for the VAB / SPH: leave the building, Kerbals, and
// scenery entirely stock; shrink only the rocket parts; pull the
// camera in proportionally so the (now tiny) rocket fills the view
// at a stock-equivalent screen size. From the player's POV the
// vessel looks normal-sized but the building dwarfs it — the
// cavernous feeling we couldn't get by scaling the walls up
// (they're static-batched and un-rescalable).

using System.Collections;
using UnityEngine;

namespace Kad
{
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public class KadAddon : MonoBehaviour
    {
        private const string LogPrefix = "[KAD] ";

        // The rocket and the camera both shrink by this factor.
        // Everything else (walls, floor, Kerbals, props, lighting,
        // exterior scenery) stays at stock scale, providing the
        // human-sized scale references that make the building feel
        // huge relative to the vessel.
        //
        // internal so the Harmony patch in AttachIconPatch.cs can
        // read it — keeping it as the single source of truth.
        internal const float MiniScale = 0.2f;

        private void Start()
        {
            Debug.Log(LogPrefix + "addon loaded (" + HighLogic.LoadedScene + ")");
            GameEvents.onEditorPartEvent.Add(OnEditorPartEvent);
            StartCoroutine(ApplyMiniature());
        }

        private void OnDestroy()
        {
            GameEvents.onEditorPartEvent.Remove(OnEditorPartEvent);
            Debug.Log(LogPrefix + "addon destroyed");
        }

        // KSP's stock code sets/resets each Part's localScale during
        // several editor events (Create, Pick, Attach, Rotate, …),
        // so a one-shot scale on PartCreated would get clobbered
        // immediately afterward. We re-apply on every event — cheap,
        // and survives the stock churn.
        //
        // Only the root part of a vessel carries the MiniScale on its
        // transform; every attached child stays at localScale = 1
        // and inherits the shrink through Unity's transform hierarchy
        // (lossyScale = parent × child = 0.2 × 1 = 0.2). Setting
        // 0.2× on every Part independently used to double-multiply
        // when one became a child of another (lossy ended up at
        // 0.04 — and the local-position math for the attach node
        // overlap was solved against the un-doubled coordinate
        // frame, so the second part also rendered with a noticeable
        // gap from the parent).
        private void OnEditorPartEvent(ConstructionEventType ev, Part p)
        {
            if (p == null) return;
            ApplyScale(p);
        }

        private static void ApplyScale(Part p)
        {
            Vector3 target = p.parent == null
                ? Vector3.one * MiniScale
                : Vector3.one;
            if (p.transform.localScale != target)
            {
                p.transform.localScale = target;
            }
        }

        private IEnumerator ApplyMiniature()
        {
            // Wait for EditorBounds singleton — it carries the
            // construction-volume / camera-distance limits we tighten.
            int waitFrames = 0;
            while (EditorBounds.Instance == null)
            {
                yield return null;
                if (++waitFrames > 600)
                {
                    Debug.LogWarning(LogPrefix + "EditorBounds.Instance never came up after " + waitFrames + " frames");
                    yield break;
                }
            }
            // Extra frame so any one-shot init on EditorBounds /
            // VABCamera has finished writing before we read+modify.
            yield return null;

            EditorBounds b = EditorBounds.Instance;

            // Tighten the camera. With parts shrunk 0.2× we want
            // the camera 0.2× closer so the rocket still fills a
            // sensible portion of the FOV. cameraMaxDistance stays
            // at its stock value so the player can zoom out and
            // see the TARDIS payoff: tiny vessel inside a stock-sized
            // VAB.
            //
            // constructionBounds intentionally NOT scaled — keep the
            // full stock VAB volume so the player can move parts
            // freely throughout the building, including upward.
            // Shrinking it traps the tiny rocket in a tiny clamp.
            //
            // rootPartSpawnPoint also unscaled so root parts spawn
            // at stock-canonical floor height.
            b.cameraMinDistance *= MiniScale;
            b.cameraStartDistance *= MiniScale;

            // VABCamera / SPHCamera have their own (separate) clamp
            // values read in Update(). Shrink min/start so the
            // user spawns close to the small rocket and can zoom
            // right up to it.
            VABCamera vab = UnityEngine.Object.FindObjectOfType<VABCamera>();
            if (vab != null)
            {
                vab.minDistance *= MiniScale;
                vab.startDistance *= MiniScale;
                vab.minHeight *= MiniScale;
            }
            SPHCamera sph = UnityEngine.Object.FindObjectOfType<SPHCamera>();
            if (sph != null)
            {
                sph.minDistance *= MiniScale;
                sph.startDistance *= MiniScale;
                sph.minHeight *= MiniScale;
            }
            Debug.Log(LogPrefix + "tightened camera; cam min/start=" +
                b.cameraMinDistance + "/" + b.cameraStartDistance);

            // Catch parts already in the scene (loaded craft, root
            // part spawned before our event hook attached). Same
            // root-only rule as the event handler.
            Part[] existing = UnityEngine.Object.FindObjectsOfType<Part>();
            for (int i = 0; i < existing.Length; i++)
            {
                ApplyScale(existing[i]);
            }
            Debug.Log(LogPrefix + "shrunk " + existing.Length + " pre-existing parts");
        }
    }
}
