// Ranked top-N catalog search for the command palette. Kept separate
// from groups.ts because the palette wants a flat ranked list — title-
// prefix matches first, falling back through name and tags — not the
// category/major/minor tree groupCatalog produces.
//
// Pure helper, no Svelte runes, so it can run inside a `$derived` and
// be exercised as plain TypeScript. With ~300 catalog entries and N=5
// every keystroke does one linear pass + a partial sort; cheap enough
// to skip memoisation (same rationale as groups.ts).

import type { KadPartCatalogEntry } from './topic';

export interface RankedEntry {
  readonly entry: KadPartCatalogEntry;
  readonly score: number;
}

export function searchCatalog(
  entries: readonly KadPartCatalogEntry[],
  query: string,
  limit = 5,
): readonly RankedEntry[] {
  const q = query.trim().toLowerCase();
  if (q === '') return [];

  const out: RankedEntry[] = [];
  for (const entry of entries) {
    const score = scoreEntry(entry, q);
    if (score > 0) out.push({ entry, score });
  }
  out.sort(byScoreThenTitle);
  return out.slice(0, limit);
}

function scoreEntry(entry: KadPartCatalogEntry, q: string): number {
  const title = entry.title.toLowerCase();
  const name = entry.name.toLowerCase();
  const tags = entry.tags.toLowerCase();

  let score = 0;
  if (title.startsWith(q))      score += 100;
  else if (title.includes(q))   score += 50;

  if (name === q)               score += 40;
  else if (name.includes(q))    score += 20;

  if (tags.includes(q))         score += 10;
  return score;
}

function byScoreThenTitle(a: RankedEntry, b: RankedEntry): number {
  if (a.score !== b.score) return b.score - a.score;
  return a.entry.title.localeCompare(b.entry.title);
}
