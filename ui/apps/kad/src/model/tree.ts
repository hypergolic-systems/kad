// Tree builder — turns a Craft (parts + edges + symmetry) into the flat
// row list the Svelte template renders. Pure: same input → same output,
// safe to call inside $derived.
//
// Rules (from the round-2 plan):
//   • A stack is a chain of parts connected via top↔bottom; rendered as
//     a flat ordered list of siblings reading top-of-rocket → bottom.
//   • Anything else is a branch — indented under the parent, kicking off
//     its own (recursively-rendered) stack.
//   • Symmetry groups render once. The wrapper row shows method+×N. The
//     anchor part inside (the one whose edge mates to the world outside
//     the group) wears [link].
//
// Each branch produces exactly ONE entry row (group-header for symmetric
// branches; the first stack-member otherwise). The entry row carries the
// elbow visual (via `branchEntry`); subsequent substack rows under it use
// continuation rails. There is no separate "branch-elbow" row — eliminates
// the dual-row-per-branch geometry that was breaking vertical alignment.

import type {
  AttachEdge,
  Craft,
  PartId,
  PartInstance,
  PartPrefab,
  SymmetryGroup,
  SymmetryMethod,
} from './craft';

export type GetPrefab = (typeId: string) => PartPrefab;

// --- Row types ----------------------------------------------------------

// Marks the row as the visual entry point of a branch (carries the
// elbow). Attached to the group-header (for symmetric branches) or to
// the first stack-member of the substack (for non-symmetric branches).
export interface BranchEntry {
  attachLabel: string;       // e.g. 'srf', 'bottom2' — for inspector / tooltip
  isLastBranch: boolean;     // last sibling branch off the parent stack-member
  collapseId: string;        // toggle target for click-to-collapse
}

// `collapseChain` is the ordered list of enclosing collapsable ids.
// A row is hidden iff any id in its chain is currently collapsed.
// Outermost first. The branch-entry row itself is NOT in its own chain.
export interface RowBase {
  collapseChain: readonly string[];
}

// When a symmetry group's wrapper row has been collapsed into the
// anchor's chip (rule 1: anchor is pure surface-attach, no top/bottom),
// the multiplier badge rides along here. Replaces the [link] badge —
// the badge implies anchoring.
export interface GroupBadge {
  method: SymmetryMethod;
  count: number;
}

export type StackRow = RowBase & {
  kind: 'stack-member';
  part: PartInstance;
  prefab: PartPrefab;
  depth: number;
  stackIdx: number;          // 0 = top of containing stack
  stackLen: number;
  isStackHead: boolean;
  isStackTail: boolean;
  linked: boolean;           // anchor of this stack's containing branch
  inboundEdge: AttachEdge | null;
  branchEntry: BranchEntry | null;
  groupBadge: GroupBadge | null;
};

export type GroupHeaderRow = RowBase & {
  kind: 'group-header';
  id: string;                // collapse target (= branchEntry.collapseId)
  groupId: string;
  depth: number;
  method: SymmetryMethod;
  count: number;
  childPartCount: number;    // for the collapsed summary "+N parts"
  branchEntry: BranchEntry;  // group-headers always open a branch
};

export type Row = StackRow | GroupHeaderRow;

// --- The classifier ----------------------------------------------------

// /^top\d*$/ / /^bottom\d*$/ accepts canonical 'top'/'bottom' plus the
// stock-spelled 'bottom01' / 'top1' / etc. so a Mk16-XL parachute (sole
// 'bottom') and an Aerodynamic Nose Cone (sole 'bottom01') both behave
// as stack-continuation members.
const STACK_TOP_RE = /^top\d*$/;
const STACK_BOTTOM_RE = /^bottom\d*$/;

function roleOf(id: string): 'top' | 'bottom' | 'other' {
  if (STACK_TOP_RE.test(id)) return 'top';
  if (STACK_BOTTOM_RE.test(id)) return 'bottom';
  return 'other';
}

function sameRoleCount(prefab: PartPrefab, role: 'top' | 'bottom'): number {
  let n = 0;
  for (const node of prefab.attachNodes) {
    if (node.kind !== 'stack') continue;
    if (roleOf(node.id) === role) n++;
  }
  return n;
}

export function isStackContinuation(
  edge: AttachEdge,
  parts: Readonly<Record<PartId, PartInstance>>,
  getPrefab: GetPrefab,
): boolean {
  const parentPrefab = getPrefab(parts[edge.parent]!.typeId);
  const childPrefab = getPrefab(parts[edge.child]!.typeId);

  const pn = parentPrefab.attachNodes.find((n) => n.id === edge.parentNode);
  const cn = childPrefab.attachNodes.find((n) => n.id === edge.childNode);
  if (!pn || !cn) return false;
  if (pn.kind !== 'stack' || cn.kind !== 'stack') return false;

  const pr = roleOf(edge.parentNode);
  const cr = roleOf(edge.childNode);

  const opposite =
    (pr === 'top' && cr === 'bottom') || (pr === 'bottom' && cr === 'top');
  if (!opposite) return false;

  if (sameRoleCount(parentPrefab, pr as 'top' | 'bottom') > 1) return false;
  if (sameRoleCount(childPrefab, cr as 'top' | 'bottom') > 1) return false;

  return true;
}

// --- Build options ------------------------------------------------------

export interface BuildOpts {
  foldSymmetry?: boolean;
}

// --- The algorithm ------------------------------------------------------

export function buildTree(
  craft: Craft,
  getPrefab: GetPrefab,
  opts: BuildOpts = {},
): Row[] {
  const fold = opts.foldSymmetry !== false;

  // Index symmetry groups by part id.
  const groupOf = new Map<PartId, SymmetryGroup>();
  const counterpartSet = new Set<PartId>();
  for (const g of craft.symmetry) {
    groupOf.set(g.primary, g);
    for (const c of g.counterparts) {
      groupOf.set(c, g);
      counterpartSet.add(c);
    }
  }

  // Partition edges; build per-part stack neighbour maps + branch maps.
  type StackNbr = { top?: PartId; bottom?: PartId };
  const stackNbr = new Map<PartId, StackNbr>();
  const branchAt = new Map<
    PartId,
    Array<{ other: PartId; attachLabel: string; edge: AttachEdge }>
  >();

  const ensureNbr = (p: PartId): StackNbr => {
    let n = stackNbr.get(p);
    if (!n) { n = {}; stackNbr.set(p, n); }
    return n;
  };
  const ensureBranch = (p: PartId) => {
    let b = branchAt.get(p);
    if (!b) { b = []; branchAt.set(p, b); }
    return b;
  };

  for (const e of craft.edges) {
    if (isStackContinuation(e, craft.parts, getPrefab)) {
      const pNbr = ensureNbr(e.parent);
      const cNbr = ensureNbr(e.child);
      const pRole = roleOf(e.parentNode);
      const cRole = roleOf(e.childNode);
      if (pRole === 'top') pNbr.top = e.child;
      else if (pRole === 'bottom') pNbr.bottom = e.child;
      if (cRole === 'top') cNbr.top = e.parent;
      else if (cRole === 'bottom') cNbr.bottom = e.parent;
    } else {
      ensureBranch(e.parent).push({
        other: e.child, attachLabel: e.parentNode, edge: e,
      });
      ensureBranch(e.child).push({
        other: e.parent, attachLabel: e.childNode, edge: e,
      });
    }
  }

  // Connected components.
  const adj = new Map<PartId, PartId[]>();
  for (const id of Object.keys(craft.parts)) adj.set(id, []);
  for (const e of craft.edges) {
    adj.get(e.parent)?.push(e.child);
    adj.get(e.child)?.push(e.parent);
  }
  const compOf = new Map<PartId, number>();
  let nextComp = 0;
  for (const start of Object.keys(craft.parts)) {
    if (compOf.has(start)) continue;
    const comp = nextComp++;
    const queue = [start];
    while (queue.length) {
      const v = queue.shift()!;
      if (compOf.has(v)) continue;
      compOf.set(v, comp);
      for (const u of adj.get(v) ?? []) {
        if (!compOf.has(u)) queue.push(u);
      }
    }
  }
  const compMembers: PartId[][] = [];
  for (const [id, c] of compOf) {
    if (!compMembers[c]) compMembers[c] = [];
    compMembers[c]!.push(id);
  }

  const out: Row[] = [];
  const visited = new Set<PartId>();
  const scopeStack: string[] = [];

  // --- collapsing-rule predicates -----------------------------------

  // Rule 1: a symmetry group's wrapper folds into the anchor chip when
  // the anchor has no top/bottom stack nodes. The anchor is a pure
  // surface-attach part (radial decoupler, battery, thermometer, …);
  // a `[mirror ×N]` wrapper would be visual noise over a leaf-like
  // chip that obviously IS the group's whole structure.
  function shouldFoldGroup(group: SymmetryGroup): boolean {
    const part = craft.parts[group.primary];
    if (!part) return false;
    const prefab = getPrefab(part.typeId);
    const hasTopOrBottom = prefab.attachNodes.some(
      (n) => n.kind === 'stack' && roleOf(n.id) !== 'other',
    );
    return !hasTopOrBottom;
  }

  // Rule 2 helper: is this branch attached at the parent's side via a
  // surface-kind node? (Used to identify srf-only branches that fold.)
  function isSurfaceBranchFromParent(
    parentId: PartId,
    attachLabel: string,
  ): boolean {
    const part = craft.parts[parentId];
    if (!part) return false;
    const prefab = getPrefab(part.typeId);
    return (
      prefab.attachNodes.find((n) => n.id === attachLabel)?.kind === 'surface'
    );
  }

  for (let c = 0; c < compMembers.length; c++) {
    const members = compMembers[c]!;
    const heads = members.filter((p) => {
      if (counterpartSet.has(p) && fold) return false;
      return !stackNbr.get(p)?.top;
    });
    if (heads.length === 0) continue;

    const orderPin = craft.topLevelOrder ?? [];
    heads.sort((a, b) => {
      const ai = orderPin.indexOf(a);
      const bi = orderPin.indexOf(b);
      if (ai >= 0 && bi >= 0) return ai - bi;
      if (ai >= 0) return -1;
      if (bi >= 0) return 1;
      return a.localeCompare(b);
    });

    walkStack(heads[0]!, 0, null, null, null, null);
  }

  return out;

  // --- recursion helpers ---------------------------------------------

  function walkStack(
    headPartId: PartId,
    depth: number,
    inboundEdge: AttachEdge | null,
    branchEntryForFirst: BranchEntry | null,
    linkedPartId: PartId | null,
    groupBadge: GroupBadge | null,
  ): void {
    // Collect ordered stack members starting at head, walking .bottom.
    const stack: PartId[] = [];
    let cur: PartId | undefined = headPartId;
    while (cur && !visited.has(cur)) {
      visited.add(cur);
      stack.push(cur);
      cur = stackNbr.get(cur)?.bottom;
    }

    let pushedScope = false;
    for (let i = 0; i < stack.length; i++) {
      const partId = stack[i]!;
      const part = craft.parts[partId]!;
      const prefab = getPrefab(part.typeId);
      const isFirst = i === 0;
      const isLinked = linkedPartId !== null && partId === linkedPartId;

      out.push({
        kind: 'stack-member',
        part, prefab, depth,
        stackIdx: i,
        stackLen: stack.length,
        isStackHead: i === 0,
        isStackTail: i === stack.length - 1,
        linked: isLinked,
        inboundEdge: isLinked ? inboundEdge : null,
        branchEntry: isFirst ? branchEntryForFirst : null,
        groupBadge: isLinked ? groupBadge : null,
        collapseChain: [...scopeStack],
      });

      // After emitting the branch-entry row, push its scope so
      // descendants (subsequent stack rows + their branches) inherit it.
      if (isFirst && branchEntryForFirst) {
        scopeStack.push(branchEntryForFirst.collapseId);
        pushedScope = true;
      }

      emitBranchesAt(partId, depth);
    }

    if (pushedScope) scopeStack.pop();
  }

  function emitBranchesAt(parentId: PartId, parentDepth: number): void {
    const branches = (branchAt.get(parentId) ?? []).filter(
      (b) => !visited.has(b.other),
    );
    if (branches.length === 0) return;

    // De-duplicate symmetry counterparts.
    const seenGroups = new Set<string>();
    const emittable: Array<{
      b: { other: PartId; attachLabel: string; edge: AttachEdge };
      group: SymmetryGroup | null;
    }> = [];

    for (const b of branches) {
      const g = groupOf.get(b.other);
      if (fold && g) {
        if (seenGroups.has(g.id)) {
          visited.add(b.other);
          markSubgraphVisited(b.other);
          continue;
        }
        seenGroups.add(g.id);
        emittable.push({ b, group: g });
      } else {
        emittable.push({ b, group: null });
      }
    }

    // Rule 2: if the parent has exactly ONE surface-attached branch
    // (after symmetry dedup), that branch folds — its substack renders
    // as direct indented children, no elbow / branch-entry chrome.
    // Multiple surface branches keep their elbows so they're visually
    // distinct.
    let surfaceCount = 0;
    let surfaceOnlyIdx = -1;
    for (let i = 0; i < emittable.length; i++) {
      if (isSurfaceBranchFromParent(parentId, emittable[i]!.b.attachLabel)) {
        surfaceCount++;
        surfaceOnlyIdx = i;
      }
    }
    const suppressIdx = surfaceCount === 1 ? surfaceOnlyIdx : -1;

    for (let i = 0; i < emittable.length; i++) {
      const { b, group } = emittable[i]!;
      const isLast = i === emittable.length - 1;
      const suppressBranchEntry = i === suppressIdx;
      emitBranch(b, parentDepth + 1, group, isLast, suppressBranchEntry);
    }
  }

  function emitBranch(
    b: { other: PartId; attachLabel: string; edge: AttachEdge },
    depth: number,
    group: SymmetryGroup | null,
    isLastBranch: boolean,
    suppressBranchEntry: boolean,
  ): void {
    const collapseId = `branch:${b.edge.parent}:${b.edge.parentNode}:${b.edge.child}:${b.edge.childNode}`;
    const branchEntry: BranchEntry | null = suppressBranchEntry
      ? null
      : { attachLabel: b.attachLabel, isLastBranch, collapseId };

    if (group) {
      if (shouldFoldGroup(group)) {
        // Rule 1: no group-header row — the multiplier rides on the
        // anchor's chip as `groupBadge`. The anchor still gets the
        // branchEntry (so its row carries the parent-side elbow) unless
        // rule 2 suppressed it.
        walkBranch(
          group.primary,
          depth,
          b.edge,
          branchEntry,
          { method: group.method, count: group.count },
        );
      } else {
        // Default: explicit group-header wrapper row.
        out.push({
          kind: 'group-header',
          id: collapseId,
          groupId: group.id,
          depth,
          method: group.method,
          count: group.count,
          childPartCount: countPartsInSubgraph(group.primary),
          branchEntry: branchEntry ?? {
            attachLabel: b.attachLabel, isLastBranch, collapseId,
          },
          collapseChain: [...scopeStack],
        });
        scopeStack.push(collapseId);
        try {
          walkBranch(group.primary, depth, b.edge, null, null);
        } finally {
          scopeStack.pop();
        }
      }
    } else {
      walkBranch(b.other, depth, b.edge, branchEntry, null);
    }
  }

  function walkBranch(
    rootPartId: PartId,
    depth: number,
    inboundEdge: AttachEdge,
    branchEntryForFirst: BranchEntry | null,
    groupBadge: GroupBadge | null,
  ): void {
    let head = rootPartId;
    const seen = new Set<PartId>([head]);
    while (true) {
      const up = stackNbr.get(head)?.top;
      if (!up || visited.has(up) || seen.has(up)) break;
      seen.add(up);
      head = up;
    }
    walkStack(head, depth, inboundEdge, branchEntryForFirst, rootPartId, groupBadge);
  }

  function markSubgraphVisited(start: PartId): void {
    const queue = [start];
    while (queue.length) {
      const v = queue.shift()!;
      if (visited.has(v)) continue;
      visited.add(v);
      for (const u of adj.get(v) ?? []) {
        if (!visited.has(u)) queue.push(u);
      }
    }
  }

  function countPartsInSubgraph(start: PartId): number {
    let n = 0;
    const seen = new Set<PartId>([start]);
    const queue = [start];
    while (queue.length) {
      const v = queue.shift()!;
      if (visited.has(v)) continue;
      n++;
      for (const u of adj.get(v) ?? []) {
        if (!seen.has(u) && !visited.has(u)) {
          seen.add(u);
          queue.push(u);
        }
      }
    }
    return n;
  }
}
