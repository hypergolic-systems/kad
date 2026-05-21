<script lang="ts">
  // Slim part card for Palette mode. Mirrors PartBrowser's `.pb__card`
  // visuals but is tighter (no min-height; icon at 56px instead of 72px)
  // and adds a star overlay in the top-right corner. Used by the Parts,
  // Favorites, and Recent palettes.
  //
  // Star click stops propagation so it doesn't double as an activate
  // (the parent's onActivate is for clicking the card to spawn-pick).
  //
  // Hover events are surfaced via onHoverChange so the parent can bind
  // the F-key (star hovered card) hotkey.
  //
  // draggable="false" on the <img> kills Chromium's native HTML5 drag —
  // identical reasoning to the PartBrowser cards: native drag fires
  // pointercancel and kills the custom intra-Favorites reorder gesture.

  import type { KadPartCatalogEntry } from '../catalog/topic';

  interface Props {
    part: KadPartCatalogEntry;
    starred: boolean;
    onActivate: (p: KadPartCatalogEntry) => void;
    onStarToggle: (p: KadPartCatalogEntry) => void;
    /** Called on pointerenter with (name, rect) and on pointerleave
     *  with (null, null). Rect anchors the part-info popover. */
    onHoverChange: (name: string | null, rect: DOMRect | null) => void;
    onPointerDown?: (p: KadPartCatalogEntry, e: PointerEvent) => void;
  }
  let { part, starred, onActivate, onStarToggle, onHoverChange, onPointerDown }: Props = $props();

  function partGlyphClass(category: string): string {
    switch (category) {
      case 'Command':                return 'g-pod';
      case 'Tanks':                  return 'g-tank';
      case 'Engines':                return 'g-engine';
      case 'Solid Rocket Boosters':  return 'g-srb';
      case 'Structural':             return 'g-struct';
      case 'Aerodynamic':            return 'g-aero';
      case 'Science':                return 'g-sci';
      case 'Power':                  return 'g-power';
      case 'Communications':         return 'g-comm';
      case 'Control':                return 'g-control';
      default:                       return 'g-misc';
    }
  }

  function onStarClick(e: MouseEvent): void {
    e.stopPropagation();
    onStarToggle(part);
  }

  function onCardKey(e: KeyboardEvent): void {
    // Enter/Space activate the card — same affordance an HTML <button>
    // would provide. Need to spell it out because we're using <div
    // role="button"> instead (an inner <button> for the star would
    // make a nested-button DOM error).
    if (e.key === 'Enter' || e.key === ' ') {
      e.preventDefault();
      onActivate(part);
    }
  }
</script>

<!-- svelte-ignore a11y_no_noninteractive_element_to_interactive_role -->
<div
  class="card"
  class:card--starred={starred}
  role="button"
  tabindex="0"
  title={part.title}
  onclick={() => onActivate(part)}
  onkeydown={onCardKey}
  onpointerdown={onPointerDown ? (e) => { if (e.button === 0) onPointerDown(part, e); } : undefined}
  onpointerenter={(e) => onHoverChange(part.name, (e.currentTarget as HTMLElement).getBoundingClientRect())}
  onpointerleave={() => onHoverChange(null, null)}
>
  <span class="card__icon">
    {#if part.iconBase64}
      <img src={`data:image/png;base64,${part.iconBase64}`} alt="" draggable="false" />
    {:else}
      <span class="card__glyph {partGlyphClass(part.category)}" aria-hidden="true"></span>
    {/if}
  </span>
  <button
    type="button"
    class="card__star"
    class:card__star--on={starred}
    aria-label={starred ? 'Unstar' : 'Star'}
    aria-pressed={starred}
    onclick={onStarClick}
    onpointerdown={(e) => e.stopPropagation()}
  >
    <svg viewBox="0 0 14 14" aria-hidden="true">
      <path
        d="M7 1.6 L8.55 5.05 L12.3 5.45 L9.5 7.95 L10.35 11.65 L7 9.75 L3.65 11.65 L4.5 7.95 L1.7 5.45 L5.45 5.05 Z"
        fill={starred ? 'currentColor' : 'none'}
        stroke="currentColor"
        stroke-width="1"
        stroke-linejoin="round"
      />
    </svg>
  </button>
</div>

<style>
  /* Icon-only card. Titles are surfaced via the native title=
     attribute on hover; visible text was eating too much vertical
     space at this density. Card cell is square. The icon inside is
     fixed-pixel-size and centered, so as the column-count shifts
     (auto-fill grids) the icon doesn't dance — only the surrounding
     padding changes. */
  .card {
    position: relative;
    display: flex;
    align-items: center;
    justify-content: center;
    aspect-ratio: 1 / 1;
    background: rgba(24, 31, 41, 0.45);
    border: 1px solid var(--rule-1);
    color: var(--text-1);
    font: inherit;
    cursor: pointer;
    outline: none;
    overflow: hidden;
  }
  .card:hover {
    border-color: var(--accent-dim);
    background: linear-gradient(135deg, var(--accent-bg) 0%, rgba(24, 31, 41, 0.65) 80%);
  }
  .card:focus-visible {
    border-color: var(--accent);
    box-shadow: 0 0 0 1px var(--accent-bg) inset;
  }

  .card__icon {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    width: 48px;
    height: 48px;
  }
  .card__icon img {
    width: 48px;
    height: 48px;
    object-fit: contain;
    -webkit-user-drag: none;
    user-select: none;
  }
  .card__glyph {
    width: 32px;
    height: 32px;
    background-repeat: no-repeat;
    background-position: center;
    background-size: contain;
  }

  /* Star sits in the top-right corner. Hidden at low opacity until
     the card is hovered (or it's already starred — that case wants
     to advertise itself). Keeps the icon read uncluttered. */
  .card__star {
    position: absolute;
    top: 2px;
    right: 2px;
    width: 14px;
    height: 14px;
    padding: 0;
    background: transparent;
    border: 0;
    color: var(--text-3);
    cursor: pointer;
    display: inline-flex;
    align-items: center;
    justify-content: center;
    opacity: 0;
  }
  .card__star svg {
    width: 10px;
    height: 10px;
  }
  .card:hover .card__star { opacity: 0.7; }
  .card__star:hover {
    color: var(--warm);
    opacity: 1;
  }
  .card__star--on,
  .card__star--on:hover,
  .card:hover .card__star--on {
    color: var(--warm);
    opacity: 1;
  }

  /* Inline glyph schematics (cyan stroke) — duplicated from PartBrowser
     because each Svelte component's <style> is scoped. Keep in sync if
     the canonical set ever changes. */
  .g-pod      { background-image: url("data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 14 14' fill='none' stroke='%236cc5ee' stroke-width='1' stroke-linejoin='round'><path d='M3 5 Q3 1.5 7 1.5 Q11 1.5 11 5 L11 11.5 L3 11.5 Z'/><line x1='3' y1='7.5' x2='11' y2='7.5'/></svg>"); }
  .g-tank     { background-image: url("data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 14 14' fill='none' stroke='%236cc5ee' stroke-width='1'><rect x='3' y='1.5' width='8' height='11'/><line x1='3' y1='5' x2='11' y2='5'/><line x1='3' y1='9.5' x2='11' y2='9.5'/></svg>"); }
  .g-engine   { background-image: url("data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 14 14' fill='none' stroke='%236cc5ee' stroke-width='1' stroke-linejoin='round'><path d='M4.5 2 L9.5 2 L11.5 11 L2.5 11 Z'/><line x1='2.5' y1='12.5' x2='11.5' y2='12.5'/></svg>"); }
  .g-srb      { background-image: url("data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 14 14' fill='none' stroke='%236cc5ee' stroke-width='1' stroke-linejoin='round'><rect x='4' y='1.5' width='6' height='9'/><path d='M4 10.5 L7 13 L10 10.5 Z'/></svg>"); }
  .g-struct   { background-image: url("data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 14 14' fill='none' stroke='%236cc5ee' stroke-width='1'><rect x='1.5' y='6' width='11' height='2.5'/><line x1='4.5' y1='3' x2='4.5' y2='6'/><line x1='9.5' y1='3' x2='9.5' y2='6'/></svg>"); }
  .g-aero     { background-image: url("data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 14 14' fill='none' stroke='%236cc5ee' stroke-width='1' stroke-linejoin='round'><path d='M7 1.5 L11 12.5 L3 12.5 Z'/></svg>"); }
  .g-sci      { background-image: url("data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 14 14' fill='none' stroke='%236cc5ee' stroke-width='1'><circle cx='7' cy='7' r='3.5'/><line x1='7' y1='1.5' x2='7' y2='3.5'/><line x1='7' y1='10.5' x2='7' y2='12.5'/><line x1='1.5' y1='7' x2='3.5' y2='7'/><line x1='10.5' y1='7' x2='12.5' y2='7'/></svg>"); }
  .g-power    { background-image: url("data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 14 14' fill='none' stroke='%236cc5ee' stroke-width='1' stroke-linejoin='round'><path d='M7 1.5 L4 7 L7 7 L5.5 12.5 L9.5 6.5 L7 6.5 Z'/></svg>"); }
  .g-comm     { background-image: url("data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 14 14' fill='none' stroke='%236cc5ee' stroke-width='1' stroke-linecap='round'><path d='M2 6 Q7 1 12 6'/><path d='M4 8 Q7 4 10 8'/><line x1='7' y1='8' x2='7' y2='12'/><circle cx='7' cy='12.5' r='0.6' fill='%236cc5ee' stroke='none'/></svg>"); }
  .g-control  { background-image: url("data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 14 14' fill='none' stroke='%236cc5ee' stroke-width='1'><circle cx='7' cy='7' r='5'/><circle cx='7' cy='7' r='2'/></svg>"); }
  .g-misc     { background-image: url("data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 14 14' fill='none' stroke='%236cc5ee' stroke-width='1' stroke-linejoin='round'><path d='M7 1.5 L12.5 7 L7 12.5 L1.5 7 Z'/></svg>"); }
</style>
