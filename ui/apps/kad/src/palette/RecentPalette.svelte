<script lang="ts">
  // Recent Palette. Read-only view over `recents.list`, most-recent
  // first. The full list is capped at 100 in storage (state.svelte.ts);
  // a slider at the top lets the player pick how many of those to
  // display (10..100). Star toggles update the favorites store
  // (consistent with the Parts palette).
  //
  // Unknown part names — could happen if a mod was unloaded mid-session
  // — render as faded placeholder squares rather than crash.

  import type { KadPartCatalogEntry } from '../catalog/topic';
  import {
    recents, isStarred, starPart, unstarPart, setRecentLimit, RECENT_LIMITS,
  } from './state.svelte';
  import PartCard from './PartCard.svelte';

  interface Props {
    entries: readonly KadPartCatalogEntry[];
    onPick: (name: string) => void;
    onHoverChange: (name: string | null, rect: DOMRect | null) => void;
  }
  let { entries, onPick, onHoverChange }: Props = $props();

  const byName = $derived(new Map(entries.map((e) => [e.name, e])));

  interface Resolved {
    readonly name: string;
    readonly entry: KadPartCatalogEntry | null;
  }
  const items = $derived<readonly Resolved[]>(
    recents.list
      .slice(0, recents.limit)
      .map((name) => ({ name, entry: byName.get(name) ?? null })),
  );

  function toggleStar(p: KadPartCatalogEntry): void {
    if (isStarred(p.name)) unstarPart(p.name);
    else starPart(p.name);
  }
</script>

<div class="rp">
  <div class="rp__head">
    <span class="rp__head-lbl">SHOW</span>
    <input
      type="range"
      class="rp__slider"
      min={RECENT_LIMITS.min}
      max={RECENT_LIMITS.max}
      step="1"
      value={recents.limit}
      oninput={(e) => setRecentLimit(Number((e.target as HTMLInputElement).value))}
      aria-label="Recent display limit"
    />
    <span class="rp__head-count">{recents.limit}</span>
  </div>

  <div class="rp__scroll">
    {#if items.length === 0}
      <div class="rp__empty">
        No parts placed yet this session.
      </div>
    {:else}
      <div class="rp__cards">
        {#each items as item (item.name)}
          {#if item.entry}
            <PartCard
              part={item.entry}
              starred={isStarred(item.name)}
              onActivate={(p) => onPick(p.name)}
              onStarToggle={toggleStar}
              {onHoverChange}
            />
          {:else}
            <span class="rp__missing" title={`Unknown part: ${item.name}`}>
              {item.name}
            </span>
          {/if}
        {/each}
      </div>
    {/if}
  </div>
</div>

<style>
  .rp {
    display: flex;
    flex-direction: column;
    flex: 1 1 auto;
    min-height: 0;
  }

  .rp__head {
    display: flex;
    align-items: center;
    gap: 6px;
    padding: 5px 8px;
    border-bottom: 1px solid var(--rule-1);
    background: rgba(10, 13, 18, 0.42);
    font-family: 'IBM Plex Mono', monospace;
    font-size: 9px;
    color: var(--text-3);
    letter-spacing: 0.12em;
  }
  .rp__head-lbl { flex: 0 0 auto; }
  .rp__head-count {
    flex: 0 0 auto;
    min-width: 18px;
    text-align: right;
    color: var(--text-1);
    font-weight: 500;
  }
  .rp__slider {
    flex: 1 1 auto;
    height: 16px;
    -webkit-appearance: none;
    appearance: none;
    background: transparent;
    cursor: pointer;
    outline: none;
  }
  .rp__slider::-webkit-slider-runnable-track {
    height: 2px;
    background: var(--rule-2);
  }
  .rp__slider::-webkit-slider-thumb {
    -webkit-appearance: none;
    appearance: none;
    width: 10px;
    height: 10px;
    margin-top: -4px;
    background: var(--accent);
    border: 1px solid var(--accent-dim);
    cursor: ew-resize;
  }
  .rp__slider::-moz-range-track {
    height: 2px;
    background: var(--rule-2);
    border: 0;
  }
  .rp__slider::-moz-range-thumb {
    width: 10px;
    height: 10px;
    background: var(--accent);
    border: 1px solid var(--accent-dim);
    cursor: ew-resize;
  }
  .rp__slider:focus-visible::-webkit-slider-thumb {
    box-shadow: 0 0 0 2px var(--accent-bg);
  }

  .rp__scroll {
    flex: 1 1 auto;
    overflow-y: auto;
    padding: 6px 8px 12px;
    min-height: 0;
  }
  .rp__scroll::-webkit-scrollbar { width: 6px; }
  .rp__scroll::-webkit-scrollbar-thumb { background: var(--rule-2); }

  .rp__empty {
    color: var(--text-3);
    font-size: 12px;
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    letter-spacing: 0.04em;
    text-align: center;
    padding: 18px 8px;
  }

  .rp__cards {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(56px, 1fr));
    gap: 3px;
  }

  .rp__missing {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    aspect-ratio: 1 / 1;
    padding: 4px;
    background: rgba(24, 31, 41, 0.30);
    border: 1px dashed var(--rule-2);
    color: var(--text-3);
    font-family: 'IBM Plex Mono', monospace;
    font-size: 9px;
    text-align: center;
    word-break: break-all;
    opacity: 0.6;
  }
</style>
