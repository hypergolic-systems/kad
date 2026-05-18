// Sibling resolver: given a part name, return every catalog entry
// that shares the same leaf bucket (category + majorGroup + minorGroup).
// That triple is exactly how PartBrowser groups the part list, so
// "siblings" here means "the parts you'd find in the same bottom-level
// folder of the browser tree" — e.g. for FL-T100, every 1.25m
// LF+Oxidizer tank.
//
// Sort order matches the browser's minor-bucket sort (by title) so
// the cycle order through E-key taps tracks what the user sees in
// the browser.

import type { KadPartCatalogEntry } from './topic';

/**
 * Return all catalog entries in the same (category, majorGroup,
 * minorGroup) bucket as `partName`, sorted by `title`. Returns `[]`
 * if `partName` isn't found — mod parts the classifier didn't see,
 * a stale UI reference, etc.
 *
 * The returned list always includes the held part itself, so callers
 * can compute "next sibling" as `siblings[(currentIdx + 1) % len]`.
 */
export function siblingsOf(
  catalog: readonly KadPartCatalogEntry[],
  partName: string,
): readonly KadPartCatalogEntry[] {
  const anchor = catalog.find((e) => e.name === partName);
  if (!anchor) return [];

  const out = catalog.filter(
    (e) =>
      e.category === anchor.category &&
      e.majorGroup === anchor.majorGroup &&
      e.minorGroup === anchor.minorGroup,
  );
  out.sort((a, b) => a.title.localeCompare(b.title));
  return out;
}
