// KAD's first-party part-catalog topic. Subscribes to the C#-side
// `kadPartCatalog` topic (mod/Kad/src/Catalog/KadPartCatalogTopic.cs)
// using Dragonglass's transport — DG carries the bytes, KAD owns the
// schema. Distinct from DG's own `partCatalog` topic; both can coexist.
//
// Wire format (positional) — must stay in sync with KadPartCatalogTopic.WriteData:
//
//   [name, title, category, majorGroup, minorGroup,
//    manufacturer, sourceMod, cost, mass, diameterM,
//    resources, description, techRequired, tags,
//    iconBase64, bulkheadProfiles]
//
//   resources is a sub-array of [resourceName, maxAmount] pairs.

import { topic } from '@dragonglass/telemetry/core';

/** A single resource carried by a part — name + max capacity in units. */
export type KadPartCatalogResource = readonly [name: string, maxAmount: number];

/** One PartModule's tooltip blurb. Stock pre-renders these per part at
 *  PartLoader time via PartModule.GetInfo(); we forward the same
 *  strings so the hover popover can mirror stock's tooltip depth
 *  (engine ISP/thrust, reaction-wheel torque, science experiment
 *  metadata, etc.). `info` may still carry TMPro markup like
 *  `<color=...>` and `<b>` — the UI strips those at render time. */
export interface KadPartModuleInfo {
  readonly displayName: string;
  readonly info: string;
}

export interface KadPartCatalogEntry {
  /** Stock internal id ("liquidEngine1"). Stable across game versions
   *  and used as the key for future pickPart ops. */
  readonly name: string;
  /** Localized display name ("LV-T45 'Swivel' Liquid Fuel Engine"). */
  readonly title: string;
  /** KAD-side bucket: "Command" / "Tanks" / "Engines" / "Solid Rocket
   *  Boosters" / "Structural" / "Aerodynamic" / "Control" / "Power" /
   *  "Communications" / "Science" / "Ground & Lights" / "Other". */
  readonly category: string;
  /** Category-specific split — "Liquid Fuel + Oxidizer", "Liquid Engine",
   *  "Probe Core" — or "" when the category has no meaningful subdivision
   *  (Structural, Aero, …). */
  readonly majorGroup: string;
  /** Size label: "1.25m Small", "Mk2", "Radial", "Other". */
  readonly minorGroup: string;
  readonly manufacturer: string;
  /** "Stock" / "Making History" / "Breaking Ground" / mod folder name. */
  readonly sourceMod: string;
  /** Funds (career mode); always emitted, UI hides in sandbox. */
  readonly cost: number;
  /** Mass in tonnes (partPrefab.mass). */
  readonly mass: number;
  /** Numeric meters from the largest stack profile, or null for
   *  Radial / Mk2 / Mk3 / unrecognised parts. */
  readonly diameterM: number | null;
  /** Resources with non-zero max capacity, in part-config order. */
  readonly resources: readonly KadPartCatalogResource[];
  /** Localized flavor description; multi-sentence. */
  readonly description: string;
  /** Career-tree node id ("basicRocketry"); "" for Tier 0. */
  readonly techRequired: string;
  /** Stock's localized search tags (their own whitespace delimiter). */
  readonly tags: string;
  /** Base64-encoded PNG icon. Empty string when capture failed (broken
   *  prefab, missing UI layer). Compose `data:image/png;base64,${…}`
   *  for an <img> src. */
  readonly iconBase64: string;
  /** Raw "size0,size1,srf" CSV from the part. Retained for future
   *  compat-filter UI; the size label is already in `minorGroup`. */
  readonly bulkheadProfiles: string;
  /** Per-module tooltip blurbs, in part-prefab order. Mirrors stock's
   *  `AvailablePart.moduleInfos`. */
  readonly moduleInfos: readonly KadPartModuleInfo[];
}

export type KadPartCatalogWire = readonly unknown[];

/** Ops the UI can dispatch on this topic via `client.send(...)`. The C#
 *  side handles them in `KadPartCatalogTopic.HandleOp`. */
export interface KadPartCatalogOps {
  /** Spawn the named part into the player's hand in the editor.
   *  Silently ignored server-side if PartLoader doesn't know the name
   *  or if no editor is live; auto-drops a currently-held part first
   *  via stock's OnPartListBackgroundTap. */
  pickPart(partName: string): void;
  /** Substitute the currently-held part for `partName`, preserving the
   *  cursor-space position and the user-applied attRotation accumulator.
   *  Silently no-ops if FSM isn't in st_place (nothing in hand) or if
   *  PartLoader doesn't know the name. Drives the E-key tap-cycle and
   *  the radial menu's release-commit gesture. */
  swapHeldPart(partName: string): void;
  /** Delete the currently-held part and return the editor FSM to its
   *  idle state. Fired by the UI's "drop into hotbar slot" gesture
   *  once the slot binding has been recorded client-side. No-op when
   *  nothing is held. */
  dropHeldPart(): void;
}

export const KadPartCatalogTopic =
  topic<KadPartCatalogWire, KadPartCatalogOps>('kadPartCatalog');
