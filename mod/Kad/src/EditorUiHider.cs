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
                //   1. `Camera.rect` — stock sets a left-margin into
                //      the prefab so the camera viewport occupies
                //      only the right portion of the screen, leaving
                //      a strip for the parts panel. Reset to full
                //      screen.
                //
                //   2. `CameraOffCenter` MonoBehaviour — stock also
                //      attaches an off-axis projection driver that,
                //      every LateUpdate, overwrites the camera's
                //      `projectionMatrix` with a horizontally-shifted
                //      one (M[0][2] ≈ -0.13). This stacks on top of
                //      the rect shift and is the dominant cause of
                //      the rocket appearing right-of-centre. Just
                //      setting `rect` doesn't help — the off-axis
                //      driver re-applies the shift on the next frame.
                //      Destroy both `EditorCameraOffset` (which
                //      `[RequireComponent]`s CameraOffCenter, so kill
                //      it first) and `CameraOffCenter`, then reset
                //      the projection so the auto-computed centred
                //      matrix takes over.
                if (el.editorCamera != null)
                {
                    el.editorCamera.rect = new Rect(0f, 0f, 1f, 1f);

                    // EditorCameraOffset rewrites CameraOffCenter.x to
                    // SidebarPixelWidth/Screen.width every Update.
                    // Destroy it first — it's `[RequireComponent]`-bound
                    // to CameraOffCenter, but at runtime that only
                    // matters in the editor inspector; runtime Destroy
                    // succeeds either way.
                    EditorCameraOffset offsetDriver =
                        el.editorCamera.GetComponent<EditorCameraOffset>();
                    if (offsetDriver != null) Destroy(offsetDriver);

                    // Zero the shift *before* Destroy. Destroy is queued
                    // to end-of-frame, so CameraOffCenter.LateUpdate may
                    // still fire once more this frame; with x/y zero it
                    // writes a centred projection matrix that we keep
                    // forever (no component left to re-shift it). Then
                    // ResetProjectionMatrix clears the override flag —
                    // belt-and-braces for the case where Unity recomputes
                    // before LateUpdate gets a chance to set it.
                    //
                    // Without this zeroing, the destroy-then-reset
                    // sequence loses a race: LateUpdate fires after our
                    // ResetProjectionMatrix and locks the stale shifted
                    // matrix in for the rest of the session — which
                    // causes a parallax-during-zoom because the projection
                    // is off-axis even after the component is gone.
                    CameraOffCenter offCenter =
                        el.editorCamera.GetComponent<CameraOffCenter>();
                    if (offCenter != null)
                    {
                        offCenter.x = 0f;
                        offCenter.y = 0f;
                        Destroy(offCenter);
                    }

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
