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
//           iconBase64, bulkheadProfiles], ...]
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
