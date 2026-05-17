// Pure helpers for grouping catalog entries into the three-level tree
// the browser renders: category → major → minor → parts. No Svelte
// runes here; this lets us run the grouper in `$derived` cheaply
// (every state change re-runs it on the immutable catalog snapshot)
// and unit-test it as plain TypeScript.

import type { KadPartCatalogEntry } from './topic';

export interface CategoryNode {
  readonly name: string;
  readonly count: number;
  readonly majors: readonly MajorNode[];
}
export interface MajorNode {
  readonly name: string;   // "" when the category has no split — UI hoists minors
  readonly count: number;
  readonly minors: readonly MinorNode[];
}
export interface MinorNode {
  readonly name: string;
  readonly diameterM: number | null;
  readonly count: number;
  readonly parts: readonly KadPartCatalogEntry[];
}

export interface GroupCatalogFilter {
  /** Free-text search; matched case-insensitively against title, name, tags. */
  readonly search: string;
}

// Ordering for the category rail. Anything not in this list lands at
// the bottom in insertion order — keeps stock parts at the top and
// gives any new categories a stable home without re-ordering the rest.
const CATEGORY_ORDER: readonly string[] = [
  'Command',
  'Tanks',
  'Engines',
  'Solid Rocket Boosters',
  'Structural',
  'Aerodynamic',
  'Control',
  'Power',
  'Communications',
  'Science',
  'Ground & Lights',
  'Other',
];

export function groupCatalog(
  entries: readonly KadPartCatalogEntry[],
  filter: GroupCatalogFilter,
): readonly CategoryNode[] {
  const search = filter.search.trim().toLowerCase();
  const filtered = search ? entries.filter((e) => matches(e, search)) : entries;

  // category → major → minor → []
  const byCategory = new Map<string, Map<string, Map<string, KadPartCatalogEntry[]>>>();

  for (const entry of filtered) {
    const cat = entry.category || 'Other';
    let majors = byCategory.get(cat);
    if (!majors) { majors = new Map(); byCategory.set(cat, majors); }

    const maj = entry.majorGroup;  // "" is a valid grouping key
    let minors = majors.get(maj);
    if (!minors) { minors = new Map(); majors.set(maj, minors); }

    const min = entry.minorGroup || 'Other';
    let parts = minors.get(min);
    if (!parts) { parts = []; minors.set(min, parts); }
    parts.push(entry);
  }

  const out: CategoryNode[] = [];
  for (const [catName, majors] of byCategory) {
    out.push(buildCategory(catName, majors));
  }
  out.sort(orderByList(CATEGORY_ORDER, (c) => c.name));
  return out;
}

function buildCategory(
  name: string,
  majors: Map<string, Map<string, KadPartCatalogEntry[]>>,
): CategoryNode {
  const majorNodes: MajorNode[] = [];
  let total = 0;
  for (const [majName, minors] of majors) {
    const minorNodes: MinorNode[] = [];
    let majCount = 0;
    for (const [minName, parts] of minors) {
      const sortedParts = [...parts].sort(byTitle);
      minorNodes.push({
        name: minName,
        diameterM: sortedParts[0]?.diameterM ?? null,
        count: parts.length,
        parts: sortedParts,
      });
      majCount += parts.length;
    }
    minorNodes.sort(byDiameterThenName);
    majorNodes.push({ name: majName, count: majCount, minors: minorNodes });
    total += majCount;
  }
  // Empty-string major sorts first (UI hoists its minors under the
  // category header). Otherwise alphabetical.
  majorNodes.sort((a, b) => {
    if (a.name === b.name) return 0;
    if (a.name === '') return -1;
    if (b.name === '') return 1;
    return a.name.localeCompare(b.name);
  });
  return { name, count: total, majors: majorNodes };
}

function matches(entry: KadPartCatalogEntry, search: string): boolean {
  return (
    entry.title.toLowerCase().includes(search) ||
    entry.name.toLowerCase().includes(search) ||
    entry.tags.toLowerCase().includes(search)
  );
}

function byTitle(a: KadPartCatalogEntry, b: KadPartCatalogEntry): number {
  return a.title.localeCompare(b.title);
}

function byDiameterThenName(a: MinorNode, b: MinorNode): number {
  const ad = a.diameterM, bd = b.diameterM;
  if (ad != null && bd != null) return ad - bd;
  if (ad != null) return -1;  // numeric stacks sort before Radial/Mk2/Other
  if (bd != null) return 1;
  return a.name.localeCompare(b.name);
}

function orderByList<T>(
  ordering: readonly string[],
  key: (x: T) => string,
): (a: T, b: T) => number {
  const index = new Map(ordering.map((name, i) => [name, i]));
  return (a, b) => {
    const ai = index.get(key(a)) ?? ordering.length;
    const bi = index.get(key(b)) ?? ordering.length;
    if (ai !== bi) return ai - bi;
    return key(a).localeCompare(key(b));
  };
}
