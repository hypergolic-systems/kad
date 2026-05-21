<script lang="ts">
  // Part info popover. Opens on hover of a palette card (Parts /
  // Favorites / Recent). Anchors flush to the card's outer-facing edge
  // (right edge for a left-docked palette, left edge if the right side
  // would clip the viewport).
  //
  // Placement algorithm adapted from Nova's PartInfoPopup
  // (~/dev/nova/ui/apps/nova/src/components/editor/PartInfoPopup.svelte):
  // anchor → measure popup → flip if clipped → clamp to viewport.
  //
  // No pin/sticky in v1 — leaves on pointerleave. The parent (VabEditor)
  // owns the hover state machine and clears `info` on leave.

  import type { KadPartCatalogEntry } from '../catalog/topic';

  interface Props {
    info: KadPartCatalogEntry | null;
    anchor: DOMRect | null;
  }
  let { info, anchor }: Props = $props();

  const VIEWPORT_MARGIN = 12;
  const ANCHOR_GAP = 8;

  let popupEl: HTMLDivElement | null = $state(null);
  let placed = $state<{ x: number; y: number; flipped: boolean } | null>(null);

  $effect(() => {
    if (!info || !anchor || !popupEl) {
      placed = null;
      return;
    }
    const rect = popupEl.getBoundingClientRect();
    const vw = window.innerWidth;
    const vh = window.innerHeight;

    // Default: anchor to the right edge of the hovered card. Flip if
    // the popup would clip the right viewport edge.
    let x = anchor.right + ANCHOR_GAP;
    let flipped = false;
    if (x + rect.width + VIEWPORT_MARGIN > vw) {
      x = anchor.left - rect.width - ANCHOR_GAP;
      flipped = true;
    }
    x = Math.max(VIEWPORT_MARGIN, x);

    // Vertical: top-align with the card; clamp to viewport.
    let y = anchor.top;
    if (y + rect.height + VIEWPORT_MARGIN > vh) {
      y = vh - rect.height - VIEWPORT_MARGIN;
    }
    y = Math.max(VIEWPORT_MARGIN, y);

    placed = { x, y, flipped };
  });

  function fmtMass(t: number): string {
    if (!Number.isFinite(t) || t <= 0) return '—';
    if (t >= 10)   return t.toFixed(1) + ' t';
    if (t >= 0.1)  return t.toFixed(2) + ' t';
    return Math.round(t * 1000) + ' kg';
  }
  function fmtCost(c: number): string {
    if (!Number.isFinite(c) || c < 0) return '—';
    return Math.round(c).toLocaleString('en-US') + ' √';
  }
  function fmtDiameter(d: number | null): string {
    if (d == null) return '—';
    return d.toFixed(d % 1 === 0 ? 0 : 3).replace(/\.?0+$/, '') + ' m';
  }
  function fmtUnits(u: number): string {
    if (u >= 1000) return (u / 1000).toFixed(u >= 10000 ? 0 : 1) + 'k';
    if (u >= 10)   return Math.round(u).toString();
    return u.toFixed(1);
  }
  function fmtResourceName(name: string): string {
    return name.replace(/([a-z])([A-Z])/g, '$1 $2');
  }

  /** Strip TMPro markup from a stock GetInfo() string. Stock formats
   *  with <color=#hex>...</color>, <b>...</b>, <i>...</i>, and a
   *  handful of sprite tags; HTML rendering ignores these or treats
   *  them as nonsense, so drop the wrappers and keep the text.
   *  Newlines are preserved so multi-line blurbs (most engines) keep
   *  their per-stat layout. */
  function cleanTMPro(s: string): string {
    return s.replace(/<\/?[a-z][^>]*>/gi, '').replace(/\r\n/g, '\n').trim();
  }
</script>

{#if info}
  <!-- Render whenever info is truthy so bind:this assigns popupEl on
       mount; the $effect then computes `placed` against the popup's
       real rect. Until placed is non-null the popup is positioned
       off-screen so the first paint flash doesn't show at (0,0). -->
  <div
    bind:this={popupEl}
    class="pip"
    class:pip--flipped={placed?.flipped ?? false}
    style={placed
      ? `left: ${placed.x}px; top: ${placed.y}px;`
      : 'left: -9999px; top: -9999px;'}
    role="tooltip"
    aria-live="polite"
  >
    <header class="pip__head">
      {#if info.iconBase64}
        <img class="pip__icon" src={`data:image/png;base64,${info.iconBase64}`} alt="" draggable="false" />
      {/if}
      <div class="pip__head-text">
        <h3 class="pip__title">{info.title}</h3>
        <div class="pip__sub">
          {#if info.manufacturer}<span>{info.manufacturer}</span>{/if}
          {#if info.manufacturer && info.sourceMod}<span class="pip__dot">·</span>{/if}
          <span class="pip__src">{info.sourceMod}</span>
        </div>
      </div>
    </header>

    <dl class="pip__meta">
      <div><dt>mass</dt><dd>{fmtMass(info.mass)}</dd></div>
      <div><dt>cost</dt><dd>{fmtCost(info.cost)}</dd></div>
      <div><dt>diameter</dt><dd>{fmtDiameter(info.diameterM)}</dd></div>
    </dl>

    {#if info.resources.length > 0}
      <ul class="pip__res">
        {#each info.resources as [name, max] (name)}
          <li>
            <span class="pip__res-name">{fmtResourceName(name).toLowerCase()}</span>
            <span class="pip__res-max">{fmtUnits(max)}</span>
          </li>
        {/each}
      </ul>
    {/if}

    {#if info.moduleInfos.length > 0}
      <section class="pip__modules">
        {#each info.moduleInfos as mi, i (i)}
          <div class="pip__module">
            <h4 class="pip__module-name">{mi.displayName}</h4>
            <pre class="pip__module-info">{cleanTMPro(mi.info)}</pre>
          </div>
        {/each}
      </section>
    {/if}

    {#if info.description}
      <p class="pip__desc">{info.description}</p>
    {/if}
  </div>
{/if}

<style>
  .pip {
    position: fixed;
    z-index: 80;
    width: 280px;
    max-height: calc(100vh - 24px);
    overflow-y: auto;
    pointer-events: none;
    color: var(--text-1);
    background:
      linear-gradient(180deg, rgba(17, 22, 29, 0.94), rgba(17, 22, 29, 0.88));
    border: 1px solid var(--rule-2);
    box-shadow:
      0 1px 0 0 var(--rule-0) inset,
      0 0 0 1px rgba(0, 0, 0, 0.5),
      0 18px 48px -10px rgba(0, 0, 0, 0.75);
    backdrop-filter: blur(14px) saturate(120%);
    -webkit-backdrop-filter: blur(14px) saturate(120%);
    clip-path: polygon(
      0 0, 100% 0,
      100% calc(100% - 10px), calc(100% - 10px) 100%,
      0 100%
    );
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 12px;
  }
  .pip::-webkit-scrollbar { width: 6px; }
  .pip::-webkit-scrollbar-thumb { background: var(--rule-2); }
  /* Accent stripe on the side facing the anchor card — left edge by
     default (popover sits to the right of the card), right edge when
     flipped. */
  .pip::before {
    content: '';
    position: absolute;
    top: 0;
    bottom: 0;
    width: 2px;
    background: var(--accent);
    opacity: 0.6;
  }
  .pip:not(.pip--flipped)::before { left: 0; }
  .pip--flipped::before { right: 0; }

  .pip__head {
    display: flex;
    align-items: center;
    gap: 10px;
    padding: 10px 12px 8px;
    border-bottom: 1px solid var(--rule-1);
  }
  .pip__icon {
    width: 44px;
    height: 44px;
    object-fit: contain;
    -webkit-user-drag: none;
    user-select: none;
    flex: 0 0 auto;
  }
  .pip__head-text {
    flex: 1 1 auto;
    min-width: 0;
  }
  .pip__title {
    margin: 0;
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-weight: 600;
    font-size: 14px;
    color: var(--text-1);
    letter-spacing: 0.01em;
    line-height: 1.15;
    overflow: hidden;
    text-overflow: ellipsis;
    word-break: break-word;
    display: -webkit-box;
    -webkit-box-orient: vertical;
    -webkit-line-clamp: 2;
    line-clamp: 2;
  }
  .pip__sub {
    margin-top: 3px;
    display: flex;
    flex-wrap: wrap;
    gap: 4px;
    font-size: 10px;
    font-weight: 500;
    color: var(--text-3);
    letter-spacing: 0.04em;
  }
  .pip__sub .pip__dot { opacity: 0.5; }
  .pip__src { color: var(--accent); }

  .pip__meta {
    margin: 0;
    display: grid;
    grid-template-columns: repeat(3, 1fr);
    gap: 8px 12px;
    padding: 8px 12px;
    border-bottom: 1px solid var(--rule-1);
  }
  .pip__meta > div {
    display: flex;
    flex-direction: column;
    gap: 1px;
    min-width: 0;
  }
  .pip__meta dt {
    font-family: 'IBM Plex Mono', monospace;
    font-size: 9px;
    font-weight: 500;
    color: var(--text-3);
    letter-spacing: 0.14em;
    text-transform: uppercase;
  }
  .pip__meta dd {
    margin: 0;
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 12px;
    font-weight: 500;
    color: var(--text-1);
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }

  .pip__res {
    margin: 0;
    padding: 6px 12px;
    list-style: none;
    border-bottom: 1px solid var(--rule-1);
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .pip__res li {
    display: flex;
    justify-content: space-between;
    gap: 12px;
    font-family: 'IBM Plex Mono', monospace;
    font-size: 10px;
    color: var(--text-2);
    letter-spacing: 0.04em;
  }
  .pip__res-name {
    text-transform: lowercase;
  }
  .pip__res-max {
    color: var(--warm);
    font-weight: 500;
  }

  .pip__modules {
    padding: 4px 0;
    border-bottom: 1px solid var(--rule-1);
    display: flex;
    flex-direction: column;
  }
  .pip__module {
    padding: 6px 12px;
  }
  .pip__module + .pip__module {
    border-top: 1px solid var(--rule-0);
  }
  .pip__module-name {
    margin: 0 0 3px;
    font-family: 'IBM Plex Mono', monospace;
    font-size: 9px;
    font-weight: 500;
    color: var(--accent);
    letter-spacing: 0.14em;
    text-transform: uppercase;
  }
  .pip__module-info {
    margin: 0;
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 11px;
    line-height: 1.4;
    color: var(--text-2);
    white-space: pre-wrap;
    word-break: break-word;
  }

  .pip__desc {
    margin: 0;
    padding: 8px 12px 12px;
    font-size: 11px;
    line-height: 1.45;
    color: var(--text-2);
    font-style: italic;
  }
</style>
