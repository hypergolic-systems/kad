// Craft model — pure TypeScript, no Svelte deps.
//
// Two layers:
//   • Prefab side (PartPrefab) — immutable per-part-type metadata. Round 2
//     ships a hand-authored table in prefabs.ts; later rounds will source
//     from a KSP scrape.
//   • Instance side (Craft) — the actual graph being authored: parts,
//     edges between attach nodes, symmetry groups. No root part.
//
// The tree shape rendered in the UI is *derived* from this model by
// model/tree.ts (buildTree). Storing edges (with both node ids) rather
// than a parent-pointer tree lets us survive any choice of "where the
// tree starts" — see plan D1.

// --- Prefab side --------------------------------------------------------

export type AttachNodeKind = 'stack' | 'surface' | 'dock';

export interface PrefabAttachNode {
  // The cfg-declared node id: 'top', 'bottom', 'bottom1', 'srfAttach',
  // 'dock', etc. The tree classifier (isStackContinuation) keys off this
  // string so it must match stock spelling.
  id: string;
  kind: AttachNodeKind;
  // Tree rendering ignores pos/orient/size; they're carried for future
  // 3D-view consumers so the prefab table doesn't need a second pass.
  position?: readonly [number, number, number];
  orientation?: readonly [number, number, number];
  size?: number;
}

export type PartClass =
  | 'pod'
  | 'tank'
  | 'engine'
  | 'srb'
  | 'decoupler'
  | 'adapter'
  | 'nose'
  | 'sci'
  | 'dock'
  | 'misc';

export interface PartPrefab {
  typeId: string;             // 'mk1pod_v2', 'fuelTank2', 'solidBooster_sm', ...
  displayName: string;
  cls: PartClass;
  mass: number;               // tonnes
  attachNodes: readonly PrefabAttachNode[];   // includes srf node if any
}

// --- Instance side ------------------------------------------------------

export type PartId = string;

export interface PartInstance {
  id: PartId;
  typeId: string;             // foreign key into the prefab table
}

// Directed edge: parent.parentNode mated to child.childNode.
//
// The parent/child labels are authoring artefacts only — KAD has no root,
// so the classifier (isStackContinuation) is symmetric in node ids. The
// labels just keep importers/serializers tidy.
export interface AttachEdge {
  parent: PartId;
  parentNode: string;         // attach node id on parent
  child: PartId;
  childNode: string;          // attach node id on child
}

export type SymmetryMethod = 'mirror' | 'radial';

// N copies of a single canonical subtree.
//
// `primary` is the canonical copy — it's the one the tree renders. Its
// counterparts exist in `Craft.parts` and have their own edges so the 3D
// view has something to draw, but the tree folds them into `primary`'s
// render. The fold is keyed off this list, not off any per-part field.
export interface SymmetryGroup {
  id: string;
  method: SymmetryMethod;
  count: number;              // mirror=2, radial≥2
  primary: PartId;
  counterparts: readonly PartId[];   // length = count - 1
}

export interface Craft {
  id: string;
  name: string;
  parts: Readonly<Record<PartId, PartInstance>>;
  edges: readonly AttachEdge[];
  symmetry: readonly SymmetryGroup[];
  // Render-hint pin: only consulted when the graph alone is ambiguous
  // (e.g. multiple stack heads in one component). Round 2 doesn't need
  // to populate this for the single mock craft.
  topLevelOrder?: readonly PartId[];
}
