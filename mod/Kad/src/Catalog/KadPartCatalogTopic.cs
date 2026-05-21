// KAD's first-party parts catalog topic. Walks PartLoader.LoadedPartsList
// once on OnEnable, runs each entry through PartClassifier, captures a
// PNG icon, and emits the whole catalog on the wire as one positional-
// array frame. Parts don't change at runtime — they're defined in .cfg
// files read during KSP boot — so there's no per-frame sampler; one
// MarkDirty in OnEnable is enough, the DG broadcaster flushes a snapshot,
// and the UI hook caches it for the duration of the editor session.
//
// Distinct from Dragonglass.Telemetry's own PartCatalogTopic ("partCatalog")
// — we expose the richer fields KAD actually wants (major/minor group,
// resources, source mod, diameter) and own the schema so the catalog can
// evolve without round-tripping changes through DG.
//
// Wire format (positional):
//   data: [[name, title, category, majorGroup, minorGroup,
//           manufacturer, sourceMod, cost, mass, diameterM,
//           resources, description, techRequired, tags,
//           iconBase64, bulkheadProfiles, moduleInfos], ...]
//
//     name             : stock internal id ("liquidEngine1"). Used by
//                        future pickPart ops.
//     title            : localized display name.
//     category         : KAD bucket — "Command" / "Tanks" / "Engines" /
//                        "Solid Rocket Boosters" / etc. See
//                        PartClassifier.Categories.
//     majorGroup       : category-specific subdivision —
//                        "Liquid Fuel + Oxidizer" / "Liquid Engine" /
//                        "Probe Core" / etc. "" means "no split".
//     minorGroup       : size label — "1.25m Small" / "Mk2" / "Radial".
//     manufacturer     : localized; "" when missing.
//     sourceMod        : "Stock" / "Making History" / mod folder name.
//     cost             : funds (career mode); always emitted, UI hides
//                        in sandbox.
//     mass             : partPrefab.mass in tonnes.
//     diameterM        : numeric meters from the primary stack profile,
//                        or null for radial / Mk2 / Mk3 / unrecognised.
//     resources        : sub-array of [resourceName, maxAmount] pairs.
//                        Filtered to maxAmount>0 (skips simulation /
//                        zero-cap decoratives).
//     description      : localized, multi-sentence flavour text.
//     techRequired     : career-tree node id, "" for Tier 0 / sandbox.
//     tags             : localized search tags (stock's own delimiter).
//     iconBase64       : base64 PNG render of iconPrefab. Empty string
//                        when capture failed.
//     bulkheadProfiles : raw "size0,size1,srf" CSV from the part — kept
//                        for future filtration UI (compat chips).
//     moduleInfos      : sub-array of [displayName, info] pairs, one
//                        per PartModule with non-empty GetInfo().
//                        Stock pre-computes these into
//                        AvailablePart.moduleInfos at PartLoader time
//                        and the UI tooltip surfaces them verbatim;
//                        we forward the same strings (still carry
//                        TMPro markup like <color=…> and <b>) so the
//                        hover popover can mirror stock's depth.

using System.Collections.Generic;
using System.Text;
using Dragonglass.Telemetry.Topics;
using Dragonglass.Telemetry.Util;
using UnityEngine;

namespace Kad.Catalog;

public sealed class KadPartCatalogTopic : Topic {
  public override string Name { get { return "kadPartCatalog"; } }

  protected override void OnEnable() {
    base.OnEnable();
    // Parts are static after PartLoader finishes — dirty once and let
    // the DG broadcaster flush the snapshot.
    MarkDirty();
  }

  // Editor ops routed through this topic. The catalog is the natural
  // home for part-keyed actions; if the op surface grows past a handful
  // we'll split into a dedicated kadEditor topic.
  //
  //   pickPart [partName: string]
  //     Spawn the named part into the player's hand. Delegates to stock's
  //     EditorLogic.OnPartListIconTap, which transparently handles the
  //     "ship is empty → first part becomes root" case via OnPodSpawn,
  //     drops a currently-held part if FSM is in st_place, and otherwise
  //     calls SpawnPart and transitions to st_place.
  //
  //   swapHeldPart [partName: string]
  //     Substitute the currently-held part for a different AvailablePart,
  //     preserving the player's cursor-space transform (position + the
  //     user-applied attRotation accumulator). No-op when nothing is
  //     held — drives the UI's E-key tap-cycle and radial commit.
  //
  //   dropHeldPart []
  //     Delete the currently-held part and return the editor FSM to
  //     st_idle. Fired by the UI's "drop into hotbar slot" gesture
  //     after the slot binding is updated client-side — the held part
  //     is the source of the binding, so the natural follow-up is to
  //     remove it from the player's hand. Wraps stock's
  //     OnPartListBackgroundTap, which silently no-ops outside st_place.
  public override void HandleOp(string op, List<object> args) {
    switch (op) {
      case "pickPart":
        HandlePickPart(args);
        break;
      case "swapHeldPart":
        HandleSwapHeldPart(args);
        break;
      case "dropHeldPart":
        HandleDropHeldPart();
        break;
      default:
        base.HandleOp(op, args);
        break;
    }
  }

  private static void HandleDropHeldPart() {
    EditorLogic editor = EditorLogic.fetch;
    if (editor == null) return;
    editor.OnPartListBackgroundTap();
  }

  private static void HandlePickPart(List<object> args) {
    if (args == null || args.Count < 1) {
      Debug.LogWarning("[KAD] pickPart: missing partName arg");
      return;
    }
    string partName = args[0] as string;
    if (string.IsNullOrEmpty(partName)) {
      Debug.LogWarning("[KAD] pickPart: partName must be a non-empty string");
      return;
    }
    AvailablePart ap = PartLoader.getPartInfoByName(partName);
    if (ap == null) {
      Debug.LogWarning("[KAD] pickPart: no part '" + partName + "' in PartLoader");
      return;
    }
    EditorLogic editor = EditorLogic.fetch;
    if (editor == null) {
      Debug.LogWarning("[KAD] pickPart: EditorLogic.fetch is null (not in editor?)");
      return;
    }
    // Stock's OnPartListIconTap drops a currently-held part but does NOT
    // spawn the new one — the user has to press the icon a second time
    // to actually swap. We want a single press to drop+spawn. Call
    // OnPartListBackgroundTap first (no-op outside st_place), which
    // synchronously fires on_partDeleted and transitions the FSM back
    // to st_idle; the subsequent OnPartListIconTap then sees a clean
    // state and spawns through SpawnPart / OnPodSpawn as usual.
    editor.OnPartListBackgroundTap();
    editor.OnPartListIconTap(ap);
  }

  private static void HandleSwapHeldPart(List<object> args) {
    if (args == null || args.Count < 1) {
      Debug.LogWarning("[KAD] swapHeldPart: missing partName arg");
      return;
    }
    string partName = args[0] as string;
    if (string.IsNullOrEmpty(partName)) {
      Debug.LogWarning("[KAD] swapHeldPart: partName must be a non-empty string");
      return;
    }
    EditorLogic editor = EditorLogic.fetch;
    if (editor == null) {
      Debug.LogWarning("[KAD] swapHeldPart: EditorLogic.fetch is null (not in editor?)");
      return;
    }
    // EditorLogicBase.selectedPart is protected; the public static
    // accessor is the only way to peek at it from outside.
    Part current = EditorLogic.SelectedPart;
    if (current == null) {
      // Not in st_place — nothing to swap. UI should gate on
      // kadEditorState.heldPart, but the server is the source of
      // truth, so we just no-op rather than escalating.
      return;
    }
    // Asking to swap to the part already in hand: skip. The drop+spawn
    // would still work but cause a visible one-frame flicker.
    if (current.partInfo != null && current.partInfo.name == partName) {
      return;
    }
    AvailablePart ap = PartLoader.getPartInfoByName(partName);
    if (ap == null) {
      Debug.LogWarning("[KAD] swapHeldPart: no part '" + partName + "' in PartLoader");
      return;
    }

    // Capture the transform fields a player would expect to survive a
    // mid-place substitution:
    //   • world position — so the new variant appears under the cursor,
    //     not snapped to the drag-plane projection. SpawnPart's
    //     dragOverPlane call already projects roughly here, but only
    //     when the cursor is over the plane (false when hovered over
    //     existing geometry) — re-applying captured position covers both.
    //   • attRotation — the user-applied rotation accumulator (Q/E/W/S
    //     in stock). st_place.OnUpdate re-derives the world rotation each
    //     frame from `vesselRotation * initRotation * attRotation`, so
    //     restoring this is enough for the visual rotation to track.
    //
    // We don't preserve currentNodeIndex (the cycled attach node) —
    // different part prefabs have different node layouts, so the index
    // wouldn't have a consistent meaning across the swap.
    Vector3 capturedPos = current.transform.position;
    Quaternion capturedAttRot = current.attRotation;

    // Same drop+spawn flow as pickPart: BackgroundTap returns the FSM
    // to st_idle (deleting the held part), then IconTap re-enters
    // st_place via SpawnPart. Both are synchronous — by the time we
    // return from IconTap, editor.selectedPart is the new Part.
    //
    // Suppress the drop's delete sound across the swap. `deletePart`
    // plays it via `audioSource.PlayOneShot(deletePartClip)` and the
    // pickup sound from OnPartListIconTap fires on the same frame —
    // the two overlap into a loud click. AudioSource.PlayOneShot(null)
    // no-ops, so we null the clip for the duration of the swap and
    // restore afterwards. Wrapped in try/finally so a mid-swap throw
    // can't leave the player with permanently silent deletes.
    AudioClip savedDeleteClip = editor.deletePartClip;
    editor.deletePartClip = null;
    try {
      editor.OnPartListBackgroundTap();
      editor.OnPartListIconTap(ap);
    } finally {
      editor.deletePartClip = savedDeleteClip;
    }

    Part fresh = EditorLogic.SelectedPart;
    if (fresh == null) {
      // SpawnPart bailed (rare; usually means the prefab failed to
      // instantiate). Nothing to restore — the player sees an empty
      // hand and can re-pick.
      return;
    }
    fresh.transform.position = capturedPos;
    fresh.attRotation = capturedAttRot;
  }

  public override void WriteData(StringBuilder sb) {
    sb.Append('[');
    List<AvailablePart> parts = PartLoader.LoadedPartsList;
    bool first = true;
    if (parts != null) {
      for (int i = 0; i < parts.Count; i++) {
        AvailablePart p = parts[i];
        if (p == null) continue;
        if (p.partPrefab == null) continue;
        // PartCategories.none is stock's "hide from editor" marker
        // (debug parts, EVA-spawned helpers). Skip them just like
        // stock's parts panel does.
        if ((int)p.category < 0) continue;

        if (!first) sb.Append(',');
        first = false;
        WriteEntry(sb, p);
      }
    }
    sb.Append(']');
  }

  private static void WriteEntry(StringBuilder sb, AvailablePart p) {
    PartClassifier.Classification cls = PartClassifier.Classify(p);

    sb.Append('[');
    Json.WriteString(sb, p.name ?? "");
    sb.Append(',');
    Json.WriteString(sb, p.title ?? p.name ?? "");
    sb.Append(',');
    Json.WriteString(sb, cls.Category);
    sb.Append(',');
    Json.WriteString(sb, cls.MajorGroup);
    sb.Append(',');
    Json.WriteString(sb, cls.MinorGroup);
    sb.Append(',');
    Json.WriteString(sb, p.manufacturer ?? "");
    sb.Append(',');
    Json.WriteString(sb, cls.SourceMod);
    sb.Append(',');
    Json.WriteFloat(sb, p.cost);
    sb.Append(',');
    Json.WriteFloat(sb, p.partPrefab.mass);
    sb.Append(',');
    if (cls.DiameterM.HasValue) Json.WriteFloat(sb, cls.DiameterM.Value);
    else Json.WriteNull(sb);
    sb.Append(',');
    WriteResources(sb, p);
    sb.Append(',');
    Json.WriteString(sb, p.description ?? "");
    sb.Append(',');
    Json.WriteString(sb, p.TechRequired ?? "");
    sb.Append(',');
    Json.WriteString(sb, p.tags ?? "");
    sb.Append(',');
    Json.WriteString(sb, KadPartIconCapture.GetOrCapture(p));
    sb.Append(',');
    Json.WriteString(sb, p.bulkheadProfiles ?? "");
    sb.Append(',');
    WriteModuleInfos(sb, p);
    sb.Append(']');
  }

  private static void WriteModuleInfos(StringBuilder sb, AvailablePart p) {
    // AvailablePart.moduleInfos is pre-populated by PartLoader at game
    // boot — each entry is the result of calling PartModule.GetInfo()
    // on a module of the part prefab, formatted for stock's tooltip.
    // Strings still carry TMPro markup (<color=…>, <b>, etc.); the UI
    // strips that at render time. Skip entries with empty info to keep
    // the payload tight.
    sb.Append('[');
    bool first = true;
    if (p.moduleInfos != null) {
      foreach (AvailablePart.ModuleInfo mi in p.moduleInfos) {
        if (mi == null) continue;
        if (string.IsNullOrEmpty(mi.info)) continue;
        if (!first) sb.Append(',');
        first = false;
        sb.Append('[');
        Json.WriteString(sb, mi.moduleDisplayName ?? mi.moduleName ?? "");
        sb.Append(',');
        Json.WriteString(sb, mi.info ?? "");
        sb.Append(']');
      }
    }
    sb.Append(']');
  }

  private static void WriteResources(StringBuilder sb, AvailablePart p) {
    sb.Append('[');
    bool first = true;
    if (p.partPrefab.Resources != null) {
      foreach (PartResource r in p.partPrefab.Resources) {
        if (r == null) continue;
        if (r.maxAmount <= 0.0) continue;
        if (!first) sb.Append(',');
        first = false;
        sb.Append('[');
        Json.WriteString(sb, r.resourceName ?? "");
        sb.Append(',');
        Json.WriteDouble(sb, r.maxAmount);
        sb.Append(']');
      }
    }
    sb.Append(']');
  }
}
