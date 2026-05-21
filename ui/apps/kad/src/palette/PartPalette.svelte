<script lang="ts">
  // Slim Part Palette for Palette mode. Three regions:
  //
  //   ┌────┬─────────────────┐
  //   │ T  │  filter         │
  //   │ A  ├─────────────────┤
  //   │ B  │  major group A  │
  //   │ S  │   • parts grid  │
  //   │    │  major group B  │
  //   │    │   • parts grid  │
  //   └────┴─────────────────┘
  //
  // Left vertical rail = KAD categories (Command, Tanks, Engines …).
  // Click selects which category fills the body. Body shows that
  // category's MAJOR groupings as collapsible headers — "Command Pod"
  // vs "Probe Core" inside Command, "Liquid Fuel + Oxidizer" inside
  // Tanks, etc. Each major flattens its minor (size) split into one
  // grid for density.
  //
  // Filter (top input) is global: when non-empty, the body switches to
  // a flat ranked list (via searchCatalog) ignoring the tab selection.
  // Clearing the input returns to the selected tab's major groupings.
  //
  // Resizable: an inner-edge handle drives `setPartsWidth()` (only
  // active when docked).

  import type { KadPartCatalogEntry } from '../catalog/topic';
  import { groupCatalog, type CategoryNode } from '../catalog/groups';
  import { searchCatalog } from '../catalog/search';
  import { isStarred, starPart, unstarPart } from './state.svelte';
  import PartCard from './PartCard.svelte';

  interface Props {
    entries: readonly KadPartCatalogEntry[];
    onPick: (name: string) => void;
    onHoverChange: (name: string | null, rect: DOMRect | null) => void;
  }
  let { entries, onPick, onHoverChange }: Props = $props();

  let searchTerm = $state('');
  let selectedCategoryName = $state<string | null>(null);
  let collapsedMajors = $state<Set<string>>(new Set());

  const grouped = $derived<readonly CategoryNode[]>(
    groupCatalog(entries, { search: '' }),
  );
  // Auto-pick the first category when none is selected, or when the
  // selection dropped out of the grouping (e.g. catalog reloaded).
  const activeCategory = $derived<CategoryNode | undefined>(
    grouped.find((c) => c.name === selectedCategoryName)
      ?? grouped.find((c) => c.count > 0)
      ?? grouped[0],
  );

  const ranked = $derived(
    searchTerm.trim() ? searchCatalog(entries, searchTerm, 200).map((r) => r.entry) : [],
  );

  function selectCategory(name: string): void {
    selectedCategoryName = name;
  }

  function flattenMajor(parts: { readonly minors: readonly { readonly parts: readonly KadPartCatalogEntry[] }[] }): readonly KadPartCatalogEntry[] {
    const out: KadPartCatalogEntry[] = [];
    for (const m of parts.minors) out.push(...m.parts);
    return out;
  }

  function majorKey(catName: string, majName: string): string {
    return `${catName}|${majName}`;
  }
  function isMajorCollapsed(catName: string, majName: string): boolean {
    return collapsedMajors.has(majorKey(catName, majName));
  }
  function toggleMajor(catName: string, majName: string): void {
    const key = majorKey(catName, majName);
    const next = new Set(collapsedMajors);
    if (next.has(key)) next.delete(key);
    else next.add(key);
    collapsedMajors = next;
  }

  function toggleStar(p: KadPartCatalogEntry): void {
    if (isStarred(p.name)) unstarPart(p.name);
    else starPart(p.name);
  }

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

</script>

<div class="pp">
  <div class="pp__filter">
    <span class="pp__filter-icon" aria-hidden="true">▸</span>
    <input
      type="text"
      bind:value={searchTerm}
      placeholder="filter parts"
      aria-label="Filter parts"
    />
    {#if searchTerm}
      <button
        type="button"
        class="pp__filter-clear"
        aria-label="Clear filter"
        onclick={() => (searchTerm = '')}
      >×</button>
    {/if}
  </div>

  <div class="pp__split">
    <!-- Category tabs (vertical rail). Always rendered so the user can
         switch back even while filter results are showing. -->
    <aside class="pp__tabs" aria-label="Categories">
      {#each grouped as cat (cat.name)}
        {@const active = !searchTerm.trim() && cat.name === activeCategory?.name}
        <button
          type="button"
          class="pp__tab"
          class:pp__tab--active={active}
          title={`${cat.name} · ${cat.count}`}
          aria-label={cat.name}
          aria-pressed={active}
          onclick={() => selectCategory(cat.name)}
        >
          <span class="pp__tab-glyph {partGlyphClass(cat.name)}" aria-hidden="true"></span>
        </button>
      {/each}
    </aside>

    <div class="pp__main">
      {#if entries.length === 0}
        <div class="pp__empty">Waiting for KSP part data…</div>
      {:else if searchTerm.trim()}
        {#if ranked.length === 0}
          <div class="pp__empty">No parts match <strong>“{searchTerm}”</strong>.</div>
        {:else}
          <div class="pp__cards">
            {#each ranked as part (part.name)}
              <PartCard
                {part}
                starred={isStarred(part.name)}
                onActivate={(p) => onPick(p.name)}
                onStarToggle={toggleStar}
                {onHoverChange}
              />
            {/each}
          </div>
        {/if}
      {:else if activeCategory}
        {#each activeCategory.majors as maj (maj.name)}
          {@const flat = flattenMajor(maj)}
          {@const collapsed = isMajorCollapsed(activeCategory.name, maj.name)}
          {@const label = maj.name || activeCategory.name}
          <button
            type="button"
            class="pp__major"
            class:pp__major--collapsed={collapsed}
            onclick={() => toggleMajor(activeCategory.name, maj.name)}
          >
            <span class="pp__major-chev" aria-hidden="true">{collapsed ? '▸' : '▾'}</span>
            <span class="pp__major-name">{label}</span>
            <span class="pp__major-count">{maj.count}</span>
          </button>
          {#if !collapsed}
            <div class="pp__cards">
              {#each flat as part (part.name)}
                <PartCard
                  {part}
                  starred={isStarred(part.name)}
                  onActivate={(p) => onPick(p.name)}
                  onStarToggle={toggleStar}
                  {onHoverChange}
                />
              {/each}
            </div>
          {/if}
        {/each}
      {/if}
    </div>
  </div>

</div>

<style>
  .pp {
    position: relative;
    display: flex;
    flex-direction: column;
    flex: 1 1 auto;
    min-height: 0;
  }

  .pp__filter {
    display: flex;
    align-items: center;
    gap: 6px;
    padding: 6px 8px;
    border-bottom: 1px solid var(--rule-1);
    background: rgba(10, 13, 18, 0.42);
  }
  .pp__filter-icon {
    color: var(--accent);
    font-size: 9px;
    font-family: 'IBM Plex Mono', monospace;
    opacity: 0.8;
  }
  .pp__filter input {
    flex: 1 1 auto;
    min-width: 0;
    height: 22px;
    background: transparent;
    border: 1px solid var(--rule-2);
    color: var(--text-1);
    font-family: 'IBM Plex Mono', monospace;
    font-size: 11px;
    padding: 0 6px;
    outline: none;
  }
  .pp__filter input::placeholder { color: var(--text-3); }
  .pp__filter input:focus { border-color: var(--accent-dim); }
  .pp__filter-clear {
    width: 18px;
    height: 18px;
    background: transparent;
    border: 1px solid transparent;
    color: var(--text-3);
    font-size: 14px;
    line-height: 1;
    cursor: pointer;
  }
  .pp__filter-clear:hover {
    color: var(--accent);
    border-color: var(--accent-dim);
  }

  .pp__split {
    flex: 1 1 auto;
    min-height: 0;
    display: flex;
  }

  /* Vertical category rail. ~32px wide so an icon + small padding
     fits; flexbox-aligned so it scrolls if all categories don't fit. */
  .pp__tabs {
    flex: 0 0 32px;
    display: flex;
    flex-direction: column;
    padding: 4px 2px;
    gap: 2px;
    background: rgba(10, 13, 18, 0.32);
    border-right: 1px solid var(--rule-1);
    overflow-y: auto;
  }
  .pp__tabs::-webkit-scrollbar { width: 0; }
  .pp__tab {
    width: 26px;
    height: 26px;
    margin: 0 auto;
    padding: 0;
    background: transparent;
    border: 1px solid transparent;
    display: inline-flex;
    align-items: center;
    justify-content: center;
    cursor: pointer;
  }
  .pp__tab:hover {
    border-color: var(--accent-dim);
    background: var(--accent-bg);
  }
  .pp__tab--active,
  .pp__tab--active:hover {
    border-color: var(--warm);
    background: var(--warm-bg);
  }
  .pp__tab-glyph {
    width: 18px;
    height: 18px;
    background-repeat: no-repeat;
    background-position: center;
    background-size: contain;
  }
  .pp__tab--active .pp__tab-glyph {
    filter: hue-rotate(-180deg) saturate(2) brightness(1.08);
  }

  .pp__main {
    flex: 1 1 auto;
    overflow-y: auto;
    padding: 6px 8px 12px;
    min-width: 0;
    min-height: 0;
  }
  .pp__main::-webkit-scrollbar { width: 6px; }
  .pp__main::-webkit-scrollbar-thumb { background: var(--rule-2); }

  .pp__empty {
    color: var(--text-3);
    font-size: 12px;
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    letter-spacing: 0.04em;
    text-align: center;
    padding: 18px 6px;
  }
  .pp__empty strong { color: var(--text-1); }

  /* Major-group header: appears between sibling sections inside the
     active category. Click toggles collapsed state — same affordance
     as the existing PartBrowser modal. */
  .pp__major {
    width: 100%;
    display: flex;
    align-items: center;
    gap: 6px;
    padding: 5px 2px;
    margin: 6px 0 3px;
    background: transparent;
    border: 0;
    border-bottom: 1px solid var(--rule-1);
    color: var(--text-1);
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 11px;
    font-weight: 600;
    letter-spacing: 0.1em;
    text-transform: uppercase;
    cursor: pointer;
    text-align: left;
  }
  .pp__major:hover { color: var(--accent); border-color: var(--accent-dim); }
  .pp__major--collapsed { color: var(--text-3); }
  .pp__major-chev {
    color: var(--text-3);
    font-size: 9px;
    width: 10px;
    text-align: center;
  }
  .pp__major-name { flex: 1 1 auto; }
  .pp__major-count {
    color: var(--text-3);
    font-family: 'IBM Plex Mono', monospace;
    font-size: 10px;
    letter-spacing: 0.06em;
  }

  .pp__cards {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(56px, 1fr));
    gap: 3px;
    padding: 2px 0 6px;
  }

  /* Inline glyph schematics — duplicated here because each Svelte
     component's <style> is scoped. Same set as PartCard.svelte; keep
     in sync if the canonical set ever changes. */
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
