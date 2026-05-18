// EditorUiHider — suppresses the stock VAB/SPH UI panels that KAD
// replaces with its own Dragonglass overlay.
//
// Targets:
//
//   * EditorPanels — parent for the parts/actions/crew/cargo
//     drawers plus partsEditorModes / partcategorizerModes / search
//     field. Disabling this hides the part-drawer handle and the
//     associated panel chrome in one shot.
//
//   * EditorPartList and PartCategorizer — children of EditorPanels
//     in stock, but explicitly hidden too so third-party mods that
//     re-parent them don't sneak the UI back in.
//
//   * StageManager — the staging-stack column on the right.
//
//   * Top toolbar root — save/load/launch/exit/new buttons plus
//     the screen-switch tabs. Stock has no single field for this
//     panel, so we find the lowest common ancestor of its known
//     button transforms at runtime and disable that.
//
//   * Bottom toolbar root — symmetry / angle-snap / coord-space
//     buttons. Same LCA approach.
//
// Every MonoBehaviour we touch keeps its static Instance field; we
// only deactivate GameObjects, so any other stock code that reads
// EditorLogic.fetch.saveBtn.interactable, StageManager.LastStage,
// PartCategorizer.Instance.searchField, etc. still gets a live
// reference and stays crash-free.
//
// Timing: GameEvents.onGUIEditorToolbarReady fires at the end of
// PartCategorizer's SetInitialState coroutine — by then every
// Instance is assigned, EditorLogic.fetch is live, and stock init
// has fully run. Disabling earlier would freeze coroutines mid-
// init and leave references half-populated.
//
// EditorToolsUI (place/move/rotate/re-root mode selector) is
// handled in EditorUiPatches.cs via a Harmony prefix on Start —
// it subscribes to GameEvents that re-activate it on craft load,
// screen change, and PartCreated, so a one-shot disable here would
// not stick.

using System.Collections.Generic;
using System.Reflection;
using KSP.UI.Screens;
using UnityEngine;

namespace Kad
{
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public class EditorUiHider : MonoBehaviour
    {
        private void Awake()
        {
            GameEvents.onGUIEditorToolbarReady.Add(OnToolbarReady);
        }

        private void OnDestroy()
        {
            GameEvents.onGUIEditorToolbarReady.Remove(OnToolbarReady);
        }

        private void OnToolbarReady()
        {
            // EditorPanels is a Component attached to the SAME GameObject
            // as EditorLogic — verified via GetInstanceID() at runtime.
            // SetActive(false) on the shared GameObject also deactivates
            // EditorLogic, which freezes Unity's Update pump for the
            // editor: fsm.UpdateFSM never ticks, st_place.OnUpdate
            // doesn't run, the held part doesn't follow the cursor, no
            // checkAttach, no highlightSelected/SetOpacity, no click
            // sampling — every editor interaction silently dies. Disable
            // each panel sub-transition individually instead.
            if (EditorPanels.Instance != null)
            {
                EditorPanels ep = EditorPanels.Instance;
                if (ep.partsEditor != null) ep.partsEditor.gameObject.SetActive(false);
                if (ep.actions != null) ep.actions.gameObject.SetActive(false);
                if (ep.crew != null) ep.crew.gameObject.SetActive(false);
                if (ep.cargo != null) ep.cargo.gameObject.SetActive(false);
                if (ep.partsEditorModes != null) ep.partsEditorModes.gameObject.SetActive(false);
                if (ep.partcategorizerModes != null) ep.partcategorizerModes.gameObject.SetActive(false);
                if (ep.searchField != null) ep.searchField.gameObject.SetActive(false);
            }
            if (EditorPartList.Instance != null)
            {
                EditorPartList.Instance.gameObject.SetActive(false);
            }
            if (PartCategorizer.Instance != null)
            {
                PartCategorizer.Instance.gameObject.SetActive(false);
            }
            if (StageManager.Instance != null)
            {
                StageManager.Instance.gameObject.SetActive(false);
            }
            // ApplicationLauncher (stock app bar) is DontDestroyOnLoad,
            // so we Hide() the launcherSpace rather than SetActive(false)
            // on the root — otherwise the launcher would stay hidden
            // when the player exits to KSC or flight. The matching
            // Show-suppression patch in EditorUiPatches stops the
            // launcher's own scene-load Show from bringing it back.
            if (ApplicationLauncher.Instance != null)
            {
                ApplicationLauncher.Instance.Hide();
            }

            EditorLogic el = EditorLogic.fetch;
            if (el != null)
            {
                HideLca(
                    TransformOf(el.saveBtn),
                    TransformOf(el.loadBtn),
                    TransformOf(el.newBtn),
                    TransformOf(el.launchBtn),
                    TransformOf(el.exitBtn),
                    TransformOf(el.switchEditorBtn),
                    TransformOf(el.cargoPanelBtn));

                HideLca(
                    TransformOf(el.coordSpaceBtn),
                    TransformOf(el.radialSymmetryBtn),
                    TransformOf(el.symmetryButton),
                    TransformOf(el.angleSnapButton));

                // launchSiteSelector is a private SerializeField on
                // EditorLogic — the popup panel that appears when
                // pressing Launch on KSCs with multiple launchpads.
                // Reflection is the only way to reach it; the panel
                // is otherwise toggled directly via SetActive by
                // EditorLogic, so a one-shot disable is sufficient.
                GameObject lss = (GameObject)LaunchSiteSelectorField.GetValue(el);
                if (lss != null) lss.SetActive(false);

                // Recentre the editor camera. Two layers of stock
                // shift to undo:
                //
                //   1. `Camera.rect` — the prefab leaves a left-
                //      margin so the camera viewport occupies only
                //      the right portion of the screen, making room
                //      for the stock parts panel. Reset to full
                //      screen.
                //
                //   2. `CameraOffCenter` MonoBehaviour + its
                //      `EditorCameraOffset` driver — together they
                //      rewrite `projectionMatrix` every LateUpdate
                //      with a horizontally-shifted off-axis matrix
                //      (M[0][2] ≈ -0.13). That's the dominant cause
                //      of the rocket appearing right-of-centre, and
                //      the off-axis projection also produces a
                //      parallax-while-zooming feel since content not
                //      on the view axis projects to a distance-
                //      dependent screen position.
                //
                // `DestroyImmediate` rather than `Destroy` because
                // `Destroy` is queued to end-of-frame: both stock
                // MonoBehaviours stay alive through the rest of the
                // current Update / LateUpdate pass and re-apply the
                // shift one last time, leaving Unity's projection
                // override locked to the shifted matrix forever
                // (no component left to clear it next frame).
                // `DestroyImmediate` removes them synchronously, so
                // `ResetProjectionMatrix` lands on a camera that has
                // nothing left to override its auto-computed matrix.
                // Order matters — `EditorCameraOffset` has
                // `[RequireComponent(typeof(CameraOffCenter))]`, so
                // remove the dependent first.
                if (el.editorCamera != null)
                {
                    el.editorCamera.rect = new Rect(0f, 0f, 1f, 1f);

                    EditorCameraOffset offsetDriver =
                        el.editorCamera.GetComponent<EditorCameraOffset>();
                    if (offsetDriver != null) DestroyImmediate(offsetDriver);

                    CameraOffCenter offCenter =
                        el.editorCamera.GetComponent<CameraOffCenter>();
                    if (offCenter != null) DestroyImmediate(offCenter);

                    el.editorCamera.ResetProjectionMatrix();
                }
            }
        }

        private static readonly FieldInfo LaunchSiteSelectorField =
            typeof(EditorLogic).GetField("launchSiteSelector",
                BindingFlags.Instance | BindingFlags.NonPublic);

        private static Transform TransformOf(Component c)
        {
            return c != null ? c.transform : null;
        }

        // Find the lowest common ancestor of the supplied transforms
        // and SetActive(false) it. Skips nulls. No-op if the inputs
        // don't share an ancestor — that would only happen if the
        // KSP scene has been heavily modded and we'd rather leave
        // the UI alone than disable something we didn't intend to.
        private static void HideLca(params Transform[] ts)
        {
            HashSet<Transform> common = null;
            foreach (Transform t in ts)
            {
                if (t == null) continue;
                HashSet<Transform> chain = new HashSet<Transform>();
                for (Transform w = t; w != null; w = w.parent) chain.Add(w);
                if (common == null) common = chain;
                else common.IntersectWith(chain);
            }
            if (common == null || common.Count == 0) return;

            Transform deepest = null;
            int bestDepth = -1;
            foreach (Transform a in common)
            {
                int d = 0;
                for (Transform w = a; w.parent != null; w = w.parent) d++;
                if (d > bestDepth) { bestDepth = d; deepest = a; }
            }
            if (deepest != null) deepest.gameObject.SetActive(false);
        }
    }
}
