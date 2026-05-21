<script lang="ts">
  // Favorites Palette. Reads `favorites.list` from state, resolves
  // each entry against the catalog, renders in list order. New stars
  // append at the end; the user can drag to rearrange.
  //
  // Drop-target hit-testing: pointermove finds the card under the
  // cursor via `closest('[data-fav-idx]')` on a display:contents
  // wrapper around each PartCard. Inserting before vs after is
  // decided by the cursor's x-position relative to the card's
  // midpoint — there's no full-width "gap" between cards in a
  // CSS grid flow, so half-of-card is the natural slot boundary.

  import type { KadPartCatalogEntry } from '../catalog/topic';
  import { favorites, isStarred, unstarPart, reorderFavorites } from './state.svelte';
  import PartCard from './PartCard.svelte';

  interface Props {
    entries: readonly KadPartCatalogEntry[];
    onPick: (name: string) => void;
    onHoverChange: (name: string | null, rect: DOMRect | null) => void;
  }
  let { entries, onPick, onHoverChange }: Props = $props();

  const byName = $derived(new Map(entries.map((e) => [e.name, e])));

  interface Item {
    readonly name: string;
    readonly entry: KadPartCatalogEntry;
    readonly idx: number;
  }
  const items = $derived<readonly Item[]>(
    favorites.list
      .map((name, idx): Item | null => {
        const entry = byName.get(name);
        return entry ? { name, entry, idx } : null;
      })
      .filter((x): x is Item => x !== null),
  );

  // ── reorder drag ───────────────────────────────────────────────
  const DRAG_THRESHOLD_PX = 4;
  interface FavDrag {
    readonly fromIdx: number;
    readonly part: KadPartCatalogEntry;
    startX: number;
    startY: number;
    x: number;
    y: number;
    active: boolean;
    insertAt: number | null;
  }
  let drag = $state<FavDrag | null>(null);

  function onCardPointerDown(part: KadPartCatalogEntry, e: PointerEvent): void {
    const sourceIdx = favorites.list.indexOf(part.name);
    if (sourceIdx < 0) return;
    drag = {
      fromIdx: sourceIdx,
      part,
      startX: e.clientX,
      startY: e.clientY,
      x: e.clientX,
      y: e.clientY,
      active: false,
      insertAt: null,
    };
    document.addEventListener('pointermove', onDragMove);
    document.addEventListener('pointerup', onDragUp);
    document.addEventListener('pointercancel', onDragUp);
  }
  function onDragMove(e: PointerEvent): void {
    if (!drag) return;
    const dx = e.clientX - drag.startX;
    const dy = e.clientY - drag.startY;
    if (!drag.active) {
      if (dx * dx + dy * dy < DRAG_THRESHOLD_PX * DRAG_THRESHOLD_PX) return;
      drag.active = true;
    }
    drag.x = e.clientX;
    drag.y = e.clientY;
    // Find the card under the cursor; cursor-on-left-half inserts
    // before, cursor-on-right-half inserts after. Walking the
    // ancestor chain via closest() handles the display:contents
    // wrapper without a flat-DOM workaround.
    const target = e.target as Element | null;
    const cellEl = target?.closest('[data-fav-idx]') as HTMLElement | null;
    if (cellEl) {
      const idx = Number(cellEl.getAttribute('data-fav-idx'));
      const rect = cellEl.getBoundingClientRect();
      drag.insertAt = e.clientX < rect.left + rect.width / 2 ? idx : idx + 1;
    } else {
      drag.insertAt = null;
    }
  }
  function onDragUp(): void {
    document.removeEventListener('pointermove', onDragMove);
    document.removeEventListener('pointerup', onDragUp);
    document.removeEventListener('pointercancel', onDragUp);
    const d = drag;
    drag = null;
    if (d && d.active && d.insertAt != null) {
      reorderFavorites(d.fromIdx, d.insertAt);
    }
  }

  function toggleStar(p: KadPartCatalogEntry): void {
    // Inside Favorites every card is by definition starred — toggling
    // unstars. Gate on isStarred to defend against an unhydrated
    // initial-frame race.
    if (isStarred(p.name)) unstarPart(p.name);
  }
</script>

<div class="fp">
  <div class="fp__scroll">
    {#if items.length === 0}
      <div class="fp__empty">
        No favorites yet.<br/>
        <span class="fp__empty-hint">Click a star or press <kbd>F</kbd> over a part.</span>
      </div>
    {:else}
      <div class="fp__cards">
        {#each items as item, i (item.name)}
          <div class="fp__cell" data-fav-idx={i}>
            <PartCard
              part={item.entry}
              starred={true}
              onActivate={(p) => onPick(p.name)}
              onStarToggle={toggleStar}
              {onHoverChange}
              onPointerDown={onCardPointerDown}
            />
          </div>
        {/each}
      </div>
    {/if}
  </div>
</div>

{#if drag?.active}
  <div
    class="fav-ghost"
    style={`left:${drag.x}px; top:${drag.y}px;`}
    aria-hidden="true"
  >
    {#if drag.part.iconBase64}
      <img src={`data:image/png;base64,${drag.part.iconBase64}`} alt="" draggable="false" />
    {:else}
      <span class="fav-ghost__fallback">{drag.part.name.slice(0, 4)}</span>
    {/if}
  </div>
{/if}

<style>
  .fp {
    display: flex;
    flex-direction: column;
    flex: 1 1 auto;
    min-height: 0;
  }
  .fp__scroll {
    flex: 1 1 auto;
    overflow-y: auto;
    padding: 6px 8px 12px;
    min-height: 0;
  }
  .fp__scroll::-webkit-scrollbar { width: 6px; }
  .fp__scroll::-webkit-scrollbar-thumb { background: var(--rule-2); }

  .fp__empty {
    color: var(--text-3);
    font-size: 12px;
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    letter-spacing: 0.04em;
    text-align: center;
    padding: 24px 8px;
    line-height: 1.6;
  }
  .fp__empty-hint {
    color: var(--text-3);
    font-size: 11px;
    opacity: 0.85;
  }
  .fp__empty kbd {
    display: inline-block;
    padding: 0 4px;
    margin: 0 2px;
    background: rgba(35, 44, 57, 0.65);
    border: 1px solid var(--rule-2);
    color: var(--text-2);
    font-family: 'IBM Plex Mono', monospace;
    font-size: 10px;
  }

  .fp__cards {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(56px, 1fr));
    gap: 3px;
    padding: 2px 0 6px;
  }
  /* display: contents removes this wrapper from the grid layout — the
     PartCard inside still flows as a grid item. The wrapper exists
     only to carry `data-fav-idx` for drag hit-testing; closest() walks
     the DOM tree regardless of layout boxes. */
  .fp__cell {
    display: contents;
  }

  .fav-ghost {
    position: fixed;
    z-index: 65;
    pointer-events: none;
    transform: translate(-50%, -50%);
    width: 56px;
    height: 56px;
    display: flex;
    align-items: center;
    justify-content: center;
    background: rgba(10, 13, 18, 0.92);
    border: 1px solid var(--warm);
    box-shadow:
      0 0 0 1px rgba(0, 0, 0, 0.55),
      0 6px 18px -4px rgba(0, 0, 0, 0.85),
      0 0 14px -4px var(--warm);
    clip-path: polygon(0 0, 100% 0, 100% calc(100% - 8px), calc(100% - 8px) 100%, 0 100%);
  }
  .fav-ghost img {
    width: 48px;
    height: 48px;
    object-fit: contain;
  }
  .fav-ghost__fallback {
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 13px;
    font-weight: 600;
    color: var(--warm);
  }
</style>
