// Palette-mode state: favorites, recents, and dock layout.
//
// v1 is in-memory only — every KSP launch starts with empty favorites,
// empty recents, and the default dock layout. Persistence is a follow-up:
// the helper API below is shaped so a future KadPaletteStateTopic can
// hydrate these singletons on mount and dispatch mutations server-side
// without touching component code.
//
// Singleton runed state via module scope. There's exactly one editor
// instance live at a time, so a hook-per-component pattern (à la
// useKadPartCatalog) would just add boilerplate.

export type PaletteId = 'parts' | 'favorites' | 'recent';
export type DockSide = 'left' | 'right';

export interface DockedPlacement {
  readonly kind: 'docked';
  readonly side: DockSide;
  /** Dense 0..n-1 within the dock column. movePalette() re-packs. */
  readonly order: number;
  readonly collapsed: boolean;
  /** Fixed pixel height for the docked window, or null = auto-fill
   *  whatever remains in the column. Set via setHeightPx (a drag of
   *  the window's bottom-edge grip). Multiple auto-fill windows in
   *  the same column share remaining space equally; explicit-height
   *  windows are exempt. */
  readonly heightPx: number | null;
}
export interface FloatingPlacement {
  readonly kind: 'floating';
  readonly x: number;
  readonly y: number;
  readonly w: number;
  readonly h: number;
  readonly collapsed: boolean;
}
export type Placement = DockedPlacement | FloatingPlacement;

export interface PaletteState {
  readonly id: PaletteId;
  readonly placement: Placement;
}

/** Width of each dock column. Shared by every palette docked on that
 *  side — resize handle on any palette in the column drags the same
 *  number. Independent of which palettes are docked there, so moving
 *  the Parts palette across columns doesn't drag the dock widths
 *  around with it. Mutable so `setDockWidth` can assign in place. */
export interface DockWidths {
  left: number;
  right: number;
}

// Storage cap is the absolute maximum we keep in memory; the user-
// adjustable display limit (recentLimit) slices this for rendering.
const RECENT_CAP = 100;
const RECENT_LIMIT_MIN = 10;
const RECENT_LIMIT_MAX = 100;
const RECENT_LIMIT_DEFAULT = 30;
const DOCK_WIDTH_MIN = 180;
const DOCK_WIDTH_MAX = 520;
const DOCK_LEFT_DEFAULT = 280;
const DOCK_RIGHT_DEFAULT = 240;

export const favorites = $state<{ list: string[] }>({ list: [] });
export const recents = $state<{ list: string[]; limit: number }>({
  list: [],
  limit: RECENT_LIMIT_DEFAULT,
});
export const dockWidths = $state<DockWidths>({
  left: DOCK_LEFT_DEFAULT,
  right: DOCK_RIGHT_DEFAULT,
});
export const layout = $state<{ palettes: Record<PaletteId, PaletteState> }>({
  palettes: {
    parts: {
      id: 'parts',
      placement: { kind: 'docked', side: 'left', order: 0, collapsed: false, heightPx: null },
    },
    favorites: {
      id: 'favorites',
      placement: { kind: 'docked', side: 'right', order: 0, collapsed: false, heightPx: null },
    },
    recent: {
      id: 'recent',
      placement: { kind: 'docked', side: 'right', order: 1, collapsed: false, heightPx: null },
    },
  },
});

export function starPart(name: string): void {
  if (favorites.list.includes(name)) return;
  favorites.list = [...favorites.list, name];
}

export function unstarPart(name: string): void {
  if (!favorites.list.includes(name)) return;
  favorites.list = favorites.list.filter((n) => n !== name);
}

export function isStarred(name: string): boolean {
  return favorites.list.includes(name);
}

export function reorderFavorites(from: number, to: number): void {
  if (from === to) return;
  const list = favorites.list;
  if (from < 0 || from >= list.length || to < 0 || to > list.length) return;
  const next = list.slice();
  const [moved] = next.splice(from, 1);
  // After splice, `to` may need adjustment when moving forward.
  const insertAt = from < to ? to - 1 : to;
  next.splice(insertAt, 0, moved);
  favorites.list = next;
}

export function recordPick(name: string): void {
  const without = recents.list.filter((n) => n !== name);
  recents.list = [name, ...without].slice(0, RECENT_CAP);
}

export function setRecentLimit(n: number): void {
  const clamped = Math.max(RECENT_LIMIT_MIN, Math.min(RECENT_LIMIT_MAX, Math.round(n)));
  if (recents.limit === clamped) return;
  recents.limit = clamped;
}

export const RECENT_LIMITS = { min: RECENT_LIMIT_MIN, max: RECENT_LIMIT_MAX } as const;

export function setCollapsed(id: PaletteId, collapsed: boolean): void {
  const cur = layout.palettes[id];
  const placement: Placement =
    cur.placement.kind === 'docked'
      ? { ...cur.placement, collapsed }
      : { ...cur.placement, collapsed };
  layout.palettes[id] = { ...cur, placement };
}

/**
 * Set the fixed pixel height for a docked palette. No-op when the
 * palette is floating. Min height 60 px (title bar + a tiny body
 * scroll area is still useful). Pass null via clearHeightPx to revert
 * to auto-fill behaviour.
 */
export function setHeightPx(id: PaletteId, px: number): void {
  const cur = layout.palettes[id];
  if (cur.placement.kind !== 'docked') return;
  const clamped = px < 60 ? 60 : Math.round(px);
  if (cur.placement.heightPx === clamped) return;
  const placement: DockedPlacement = { ...cur.placement, heightPx: clamped };
  layout.palettes[id] = { ...cur, placement };
}

export function setDockWidth(side: DockSide, px: number): void {
  const clamped = Math.max(DOCK_WIDTH_MIN, Math.min(DOCK_WIDTH_MAX, Math.round(px)));
  if (dockWidths[side] === clamped) return;
  dockWidths[side] = clamped;
}

/**
 * Resize a floating palette to (w, h). Width clamped to the same
 * range as docked columns; height has its own floor (160 — a
 * collapsed title bar plus a small body is still useful) and ceiling
 * (1200 — anything taller than a 1080 display is nonsense). No-op
 * when the palette isn't floating.
 */
export function setFloatingSize(id: PaletteId, w: number, h: number): void {
  const cur = layout.palettes[id];
  if (cur.placement.kind !== 'floating') return;
  const wClamped = Math.max(DOCK_WIDTH_MIN, Math.min(DOCK_WIDTH_MAX, Math.round(w)));
  const hClamped = Math.max(160, Math.min(1200, Math.round(h)));
  if (cur.placement.w === wClamped && cur.placement.h === hClamped) return;
  layout.palettes[id] = {
    ...cur,
    placement: { ...cur.placement, w: wClamped, h: hClamped },
  };
}

/**
 * Move a palette to a target placement. Re-packs the `order` indices of
 * the source dock (if it was docked) and the destination dock (if the
 * target is docked) so sibling indices stay dense.
 */
export function movePalette(id: PaletteId, target: Placement): void {
  const cur = layout.palettes[id];
  const next: Record<PaletteId, PaletteState> = { ...layout.palettes };

  if (target.kind === 'docked') {
    // Pull siblings on the target side, excluding this palette.
    const siblings = (Object.values(next) as PaletteState[])
      .filter((p) => p.id !== id && p.placement.kind === 'docked' && p.placement.side === target.side)
      .sort((a, b) => (a.placement as DockedPlacement).order - (b.placement as DockedPlacement).order);

    const insertAt = Math.max(0, Math.min(target.order, siblings.length));
    siblings.splice(insertAt, 0, { ...cur, placement: target });

    siblings.forEach((p, i) => {
      const placement: DockedPlacement = { ...(p.placement as DockedPlacement), order: i };
      next[p.id] = { ...p, placement };
    });
  } else {
    next[id] = { ...cur, placement: target };
  }

  // Re-pack the source dock if the palette is leaving a dock column.
  if (cur.placement.kind === 'docked') {
    const sourceSide = cur.placement.side;
    const movingAway = target.kind !== 'docked' || target.side !== sourceSide;
    if (movingAway) {
      const remaining = (Object.values(next) as PaletteState[])
        .filter((p) => p.id !== id && p.placement.kind === 'docked' && p.placement.side === sourceSide)
        .sort((a, b) => (a.placement as DockedPlacement).order - (b.placement as DockedPlacement).order);
      remaining.forEach((p, i) => {
        const placement: DockedPlacement = { ...(p.placement as DockedPlacement), order: i };
        next[p.id] = { ...p, placement };
      });
    }
  }

  layout.palettes = next;
}
