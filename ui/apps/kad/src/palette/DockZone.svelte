<script lang="ts">
  // Edge dock zone for the Palette workspace. Always present in the DOM
  // so the parent can layer dock columns inside it, but invisible at
  // idle. While a window is being dragged the parent sets `active` —
  // we paint a 1px var(--accent) outline + faint background fill so the
  // drop target reads clearly. When the cursor is inside this zone the
  // parent also passes a `markerY` (relative to the stage origin) — we
  // render a 2px var(--accent) horizontal bar there so the drop slot is
  // unambiguous.
  //
  // data-dock-zone powers the doc-level pointermove hit-test in
  // PaletteWorkspace: `closest('[data-dock-zone]')` resolves which zone
  // the cursor is in. The actual insertion index is computed by the
  // parent against the palettes' bounding rects — see resolveDockTarget
  // in PaletteWorkspace.

  import type { DockSide } from './state.svelte';

  interface Props {
    side: DockSide;
    active: boolean;
    over: boolean;
    markerY: number | null;
    /** Width of the active drop zone in px. Should match the side's
     *  current column width when palettes already live there, or a
     *  narrow target (e.g. ~48px) when the side is empty. */
    targetWidth: number;
  }
  let { side, active, over, markerY, targetWidth }: Props = $props();
</script>

<div
  class="dock-zone"
  class:dock-zone--left={side === 'left'}
  class:dock-zone--right={side === 'right'}
  class:dock-zone--active={active}
  class:dock-zone--over={over}
  style={active ? `width: ${targetWidth}px;` : ''}
  data-dock-zone={side}
  aria-hidden="true"
>
  {#if active && markerY !== null}
    <span class="dock-zone__marker" style="top: {markerY}px;"></span>
  {/if}
</div>

<style>
  .dock-zone {
    position: absolute;
    top: 0;
    bottom: 0;
    width: 0;
    pointer-events: none;
  }
  .dock-zone--left { left: 0; }
  .dock-zone--right { right: 0; }

  .dock-zone--active {
    pointer-events: auto;
    background: var(--accent-bg);
    border: 1px dashed var(--accent-dim);
    z-index: 46;
  }
  .dock-zone--active.dock-zone--left { border-left: none; }
  .dock-zone--active.dock-zone--right { border-right: none; }

  .dock-zone--over {
    background: rgba(108, 197, 238, 0.10);
    border-color: var(--accent);
    border-style: solid;
  }

  .dock-zone__marker {
    position: absolute;
    left: 6px;
    right: 6px;
    height: 2px;
    background: var(--accent);
    box-shadow: 0 0 8px -1px var(--accent);
    pointer-events: none;
  }
</style>
