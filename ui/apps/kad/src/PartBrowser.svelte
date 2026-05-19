<script lang="ts">
  // KAD Part Browser modal. Opens with `P` from VabEditor; closes with
  // Esc or the X button. Three-column layout: categories rail · grouped
  // part list · selection inspector. No filter chips, no animated
  // preview, no pickup handoff yet — those land in follow-ups.
  //
  // Data flow: `useKadPartCatalog()` subscribes to the C# kadPartCatalog
  // topic (one-shot on EDITOR entry). `groupCatalog()` re-runs whenever
  // `searchTerm` changes; with ~300 parts this is cheap enough to skip
  // memoisation.

  import { useKadPartCatalog } from './catalog/use-catalog.svelte';
  import { groupCatalog, type CategoryNode } from './catalog/groups';
  import type { KadPartCatalogEntry } from './catalog/topic';

  interface Props {
    open: boolean;
    onClose: () => void;
    /** Assign-mode callback. When present, the footer button reads
     *  "↵ select" and calls this with the selected part name — used by
     *  the hotbar to bind the picked part to a slot. The caller is
     *  responsible for also closing the picker. Takes precedence over
     *  `onPick` when both are supplied. */
    onSelect?: (partName: string) => void;
    /** Browse-mode callback. When present (and `onSelect` is not), the
     *  footer button reads "↵ place part" and calls this with the
     *  selected part name — the typical pickup flow when the modal was
     *  opened with the global P hotkey. Caller closes the picker. */
    onPick?: (partName: string) => void;
    /** Optional label shown in the header chrome when the picker is
     *  in assign mode — e.g. "→ SLOT 3". Purely cosmetic. */
    assignLabel?: string;
    /** Drag-from-picker gesture. When provided, each part card wires a
     *  pointerdown handler that forwards the part + event to the
     *  parent. The parent runs the actual drag tracking and drop
     *  detection (it owns the hotbar element and the ghost overlay);
     *  the browser just kicks off the gesture from inside the modal. */
    onCardPointerDown?: (part: KadPartCatalogEntry, e: PointerEvent) => void;
    /** Hover-tracking bridge. Fires with the hovered part's `name` on
     *  pointerenter, `null` on pointerleave. The parent uses this to
     *  bind 1-0 hotkeys to "send the currently-hovered card to that
     *  hotbar slot" while the picker is modal. */
    onHoverPart?: (partName: string | null) => void;
  }
  let { open, onClose, onSelect, onPick, assignLabel, onCardPointerDown, onHoverPart }: Props = $props();

  const catalog = useKadPartCatalog();

  let searchTerm = $state('');
  let selectedCategoryName = $state<string | null>(null);
  let selectedPartName = $state<string | null>(null);
  let collapsedMajors = $state<Set<string>>(new Set());
  let collapsedMinors = $state<Set<string>>(new Set());

  const grouped = $derived(groupCatalog(catalog.entries, { search: searchTerm }));
  const totalMatches = $derived(
    grouped.reduce((s, c) => s + c.count, 0),
  );

  // Auto-pick a category when one isn't selected or the selected one
  // dropped out (search narrowed the list). Prefer the first non-empty
  // category in the canonical order.
  const activeCategory = $derived<CategoryNode | undefined>(
    grouped.find((c) => c.name === selectedCategoryName)
      ?? grouped.find((c) => c.count > 0)
      ?? grouped[0],
  );

  // Same auto-pick discipline for the selected part.
  const selectedPart = $derived<KadPartCatalogEntry | undefined>(
    findPart(activeCategory, selectedPartName)
      ?? firstPart(activeCategory),
  );

  function findPart(
    cat: CategoryNode | undefined,
    name: string | null,
  ): KadPartCatalogEntry | undefined {
    if (!cat || !name) return undefined;
    for (const maj of cat.majors) {
      for (const min of maj.minors) {
        for (const p of min.parts) if (p.name === name) return p;
      }
    }
    return undefined;
  }

  function firstPart(cat: CategoryNode | undefined): KadPartCatalogEntry | undefined {
    if (!cat) return undefined;
    for (const maj of cat.majors) {
      for (const min of maj.minors) {
        if (min.parts.length > 0) return min.parts[0];
      }
    }
    return undefined;
  }

  function selectCategory(name: string): void {
    selectedCategoryName = name;
    selectedPartName = null;  // let auto-pick choose a part from the new cat
  }

  function selectPart(p: KadPartCatalogEntry): void {
    selectedPartName = p.name;
  }
  // Double-click commits the selection — equivalent to clicking the
  // footer button. In assign mode that's `onSelect` (bind to a slot);
  // in browse mode it's `onPick` (spawn into the player's hand).
  function confirmPart(p: KadPartCatalogEntry): void {
    selectedPartName = p.name;
    if (onSelect) onSelect(p.name);
    else if (onPick) onPick(p.name);
  }

  function toggleMajor(catName: string, majName: string): void {
    const key = `${catName}|${majName}`;
    const next = new Set(collapsedMajors);
    if (next.has(key)) next.delete(key);
    else next.add(key);
    collapsedMajors = next;
  }
  function majorCollapsed(catName: string, majName: string): boolean {
    return collapsedMajors.has(`${catName}|${majName}`);
  }
  function toggleMinor(catName: string, majName: string, minName: string): void {
    const key = `${catName}|${majName}|${minName}`;
    const next = new Set(collapsedMinors);
    if (next.has(key)) next.delete(key);
    else next.add(key);
    collapsedMinors = next;
  }
  function minorCollapsed(catName: string, majName: string, minName: string): boolean {
    return collapsedMinors.has(`${catName}|${majName}|${minName}`);
  }

  function expandAll(): void  {
    collapsedMajors = new Set();
    collapsedMinors = new Set();
  }
  function collapseAll(): void {
    if (!activeCategory) return;
    const nextMaj = new Set<string>();
    const nextMin = new Set<string>();
    for (const m of activeCategory.majors) {
      nextMaj.add(`${activeCategory.name}|${m.name}`);
      for (const min of m.minors) {
        nextMin.add(`${activeCategory.name}|${m.name}|${min.name}`);
      }
    }
    collapsedMajors = nextMaj;
    collapsedMinors = nextMin;
  }

  // Window-level Esc handler. Attaching to the section's onkeydown
  // alone misses the press when focus has escaped the modal subtree —
  // e.g. after a click on a non-focusable child or after Svelte's
  // mount-time focus shuffle. Window listener catches it regardless,
  // then we stopPropagation so VabEditor's P-listener doesn't also see
  // the event.
  $effect(() => {
    if (!open) return;
    function onWindowKey(e: KeyboardEvent): void {
      if (e.key === 'Escape') {
        e.stopPropagation();
        e.preventDefault();
        onClose();
      }
    }
    window.addEventListener('keydown', onWindowKey);
    return () => window.removeEventListener('keydown', onWindowKey);
  });

  // When the modal opens, focus the search input so typing immediately
  // filters. When it closes, reset the search so re-opening doesn't
  // surprise the user with stale state — selection persists, though.
  let searchInputEl = $state<HTMLInputElement | null>(null);
  // Timestamp of the most recent open transition. The backdrop's
  // click-to-close handler ignores presses within a short grace window
  // so that the second click of a "double-click on an empty hotbar
  // slot" sequence (the first click opened the modal, the second
  // landed on the freshly-rendered backdrop) doesn't immediately
  // dismiss what the user just opened.
  let openedAt = $state(0);
  $effect(() => {
    if (open) {
      openedAt = performance.now();
      requestAnimationFrame(() => searchInputEl?.focus());
    } else {
      searchTerm = '';
    }
  });
  function onBackdropClick(): void {
    if (performance.now() - openedAt < 300) return;
    onClose();
  }

  // ── formatting helpers ───────────────────────────────────────────────

  function fmtMass(t: number): string {
    if (t >= 10)   return t.toFixed(1) + ' t';
    if (t >= 0.1)  return t.toFixed(2) + ' t';
    return Math.round(t * 1000) + ' kg';
  }
  function fmtCost(c: number): string {
    return Math.round(c).toLocaleString('en-US') + ' √';
  }
  function fmtDiameter(d: number | null): string {
    if (d == null) return '—';
    return d.toFixed(d % 1 === 0 ? 0 : 3).replace(/\.?0+$/, '') + ' m';
  }
  function fmtUnits(u: number): string {
    if (u >= 1000) return (u / 1000).toFixed(u >= 10000 ? 0 : 1) + 'k u';
    if (u >= 10)   return Math.round(u) + ' u';
    return u.toFixed(1) + ' u';
  }
  function fmtResourceName(name: string): string {
    // Convert "LiquidFuel" → "Liquid Fuel", "MonoPropellant" → "Mono Propellant".
    return name.replace(/([a-z])([A-Z])/g, '$1 $2');
  }

  function partKeyStat(p: KadPartCatalogEntry): string {
    // The label under a part card. Tanks show total fluid capacity;
    // engines show vacuum thrust isn't on the catalog yet, so fall back
    // to mass. SRBs also show mass + solid-fuel amount when available.
    const lf = resourceMax(p, 'LiquidFuel');
    const ox = resourceMax(p, 'Oxidizer');
    if (lf > 0 && ox > 0) return fmtUnits(lf + ox) + ' · lf+ox';
    if (lf > 0)           return fmtUnits(lf) + ' · lf';
    const mono = resourceMax(p, 'MonoPropellant');
    if (mono > 0)         return fmtUnits(mono) + ' · mono';
    const xenon = resourceMax(p, 'XenonGas');
    if (xenon > 0)        return fmtUnits(xenon) + ' · xenon';
    const ore = resourceMax(p, 'Ore');
    if (ore > 0)          return fmtUnits(ore) + ' · ore';
    const solid = resourceMax(p, 'SolidFuel');
    if (solid > 0)        return fmtUnits(solid) + ' · sf';
    return fmtMass(p.mass);
  }
  function resourceMax(p: KadPartCatalogEntry, name: string): number {
    for (const [n, max] of p.resources) if (n === name) return max;
    return 0;
  }

  function partGlyphClass(category: string): string {
    // Inline schematic glyph — single-stroke, matches the feature-tree
    // glyphs in VabEditor.svelte. Returned as a CSS class for the SVG
    // path-set switch below.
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

{#if open}
  <!-- Backdrop dims the stage behind. Click to close — but explicitly
       NOT to dismiss accidental clicks against the modal chrome. -->
  <!-- svelte-ignore a11y_click_events_have_key_events -->
  <!-- svelte-ignore a11y_no_static_element_interactions -->
  <div class="pb-backdrop" onclick={onBackdropClick} role="presentation"></div>

  <!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
  <!-- svelte-ignore a11y_no_noninteractive_element_to_interactive_role -->
  <section
    class="pb"
    role="dialog"
    aria-modal="true"
    aria-label="Part browser"
    tabindex="-1"
  >
    <!-- ── HEADER ──────────────────────────────────────────────── -->
    <header class="pb__title">
      <span class="pb__grip" aria-hidden="true">
        <span></span><span></span><span></span><span></span>
      </span>
      <span class="pb__name">
        <span class="pb__name-tag">B-01</span>
        <span class="pb__name-text">PART BROWSER</span>
        {#if assignLabel}
          <span class="pb__assign-tag" aria-label="Assigning to {assignLabel}">→ {assignLabel}</span>
        {/if}
      </span>

      <div class="pb__search">
        <span class="pb__search-icon" aria-hidden="true">▸</span>
        <input
          type="text"
          bind:this={searchInputEl}
          bind:value={searchTerm}
          placeholder="search by name, tag, or tech"
          aria-label="Search parts"
        />
        <span class="pb__search-count">{totalMatches} matches</span>
      </div>

      <span class="pb__chips">
        <button type="button" class="pb__text-btn" onclick={expandAll}>EXPAND</button>
        <button type="button" class="pb__text-btn" onclick={collapseAll}>COLLAPSE</button>
        <span class="pb__sep"></span>
        <button type="button" class="pb__close" aria-label="Close" onclick={onClose}>
          <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1.2" stroke-linecap="round"><line x1="2.5" y1="2.5" x2="7.5" y2="7.5"/><line x1="7.5" y1="2.5" x2="2.5" y2="7.5"/></svg>
        </button>
      </span>
    </header>

    <!-- ── BODY ────────────────────────────────────────────────── -->
    <div class="pb__body">
      <!-- LEFT: CATEGORIES -->
      <aside class="pb__cats" aria-label="Categories">
        <div class="pb__rail-lbl">CATEGORIES</div>
        {#if grouped.length === 0}
          <div class="pb__empty">no parts loaded</div>
        {/if}
        {#each grouped as cat (cat.name)}
          {@const active = cat.name === activeCategory?.name}
          <button
            type="button"
            class="pb__cat"
            class:pb__cat--active={active}
            onclick={() => selectCategory(cat.name)}
          >
            <span class="pb__cat-glyph {partGlyphClass(cat.name)}" aria-hidden="true"></span>
            <span class="pb__cat-name">{cat.name}</span>
            <span class="pb__cat-count">{cat.count}</span>
          </button>
        {/each}
      </aside>

      <!-- MIDDLE: GROUPS + PART CARDS -->
      <div class="pb__main">
        {#if !activeCategory}
          <div class="pb__placeholder">
            {#if catalog.entries.length === 0}
              Waiting for KSP part data…
            {:else}
              No parts match <strong>“{searchTerm}”</strong>.
            {/if}
          </div>
        {:else}
          {#each activeCategory.majors as maj (activeCategory.name + '|' + maj.name)}
            {@const majCollapsed = majorCollapsed(activeCategory.name, maj.name)}
            {@const hideHeader = maj.name === ''}
            {#if !hideHeader}
              <button
                type="button"
                class="pb__major"
                class:pb__major--collapsed={majCollapsed}
                onclick={() => toggleMajor(activeCategory!.name, maj.name)}
              >
                <span class="pb__major-chev" aria-hidden="true">{majCollapsed ? '▸' : '▾'}</span>
                <span class="pb__major-name">{maj.name || activeCategory.name}</span>
                <span class="pb__major-count">{maj.count} parts</span>
              </button>
            {/if}
            {#if !majCollapsed}
              {#each maj.minors as min (activeCategory.name + '|' + maj.name + '|' + min.name)}
                {@const minCol = minorCollapsed(activeCategory.name, maj.name, min.name)}
                <div class="pb__minor">
                  <button
                    type="button"
                    class="pb__minor-row"
                    class:pb__minor-row--collapsed={minCol}
                    onclick={() => toggleMinor(activeCategory!.name, maj.name, min.name)}
                  >
                    <span class="pb__minor-chev" aria-hidden="true">{minCol ? '▸' : '▾'}</span>
                    <span class="pb__minor-name">{min.name}</span>
                    <span class="pb__minor-rule" aria-hidden="true"></span>
                    <span class="pb__minor-count">{min.count}</span>
                  </button>
                  {#if !minCol}
                    <div class="pb__cards">
                      {#each min.parts as p (p.name)}
                        {@const sel = p.name === selectedPart?.name}
                        <button
                          type="button"
                          class="pb__card"
                          class:pb__card--selected={sel}
                          onclick={() => selectPart(p)}
                          ondblclick={() => confirmPart(p)}
                          onpointerdown={onCardPointerDown ? (e) => {
                            if (e.button === 0) onCardPointerDown(p, e);
                          } : undefined}
                          onpointerenter={onHoverPart ? () => onHoverPart(p.name) : undefined}
                          onpointerleave={onHoverPart ? () => onHoverPart(null) : undefined}
                        >
                          <span class="pb__card-title" title={p.title}>{p.title}</span>
                          <span class="pb__card-icon">
                            {#if p.iconBase64}
                              <!-- draggable=false disables Chromium's
                                   HTML5 native drag on <img> — that
                                   default fires `dragstart` +
                                   `pointercancel` the moment the user
                                   mousedowns on the icon, killing the
                                   custom drag-to-hotbar gesture
                                   before our pointermove can run. -->
                              <img
                                src={`data:image/png;base64,${p.iconBase64}`}
                                alt=""
                                draggable="false"
                              />
                            {:else}
                              <span class="pb__card-glyph {partGlyphClass(p.category)}" aria-hidden="true"></span>
                            {/if}
                          </span>
                          <span class="pb__card-stat">{partKeyStat(p)}</span>
                        </button>
                      {/each}
                    </div>
                  {/if}
                </div>
              {/each}
            {/if}
          {/each}
        {/if}
      </div>

      <!-- RIGHT: INSPECTOR -->
      <aside class="pb__insp" aria-label="Selected part">
        {#if selectedPart}
          {@const p = selectedPart}
          <div class="pb__insp-iconwrap">
            {#if p.iconBase64}
              <img
                class="pb__insp-icon"
                src={`data:image/png;base64,${p.iconBase64}`}
                alt=""
              />
            {:else}
              <span class="pb__insp-iconfallback {partGlyphClass(p.category)}" aria-hidden="true"></span>
            {/if}
          </div>
          <h3 class="pb__insp-title">{p.title}</h3>
          <div class="pb__insp-sub">
            <span>{p.category}</span>
            <span class="pb__insp-dot">·</span>
            <span>{p.sourceMod}</span>
          </div>

          <dl class="pb__insp-data">
            <div><dt>mass</dt><dd>{fmtMass(p.mass)}</dd></div>
            <div><dt>cost</dt><dd>{fmtCost(p.cost)}</dd></div>
            <div><dt>diameter</dt><dd>{fmtDiameter(p.diameterM)}</dd></div>
            <div><dt>source</dt><dd>{p.sourceMod}</dd></div>
            {#each p.resources as [resName, max] (resName)}
              <div>
                <dt>{fmtResourceName(resName).toLowerCase()}</dt>
                <dd>{fmtUnits(max)}</dd>
              </div>
            {/each}
          </dl>

          {#if p.manufacturer}
            <div class="pb__insp-mfr">{p.manufacturer}</div>
          {/if}
          {#if p.description}
            <p class="pb__insp-desc">{p.description}</p>
          {/if}

          <!-- Two footer modes:
                 • assign mode (onSelect provided, e.g. hotbar slot):
                   button reads "SELECT" and binds the part to the
                   caller's destination.
                 • browse mode (onPick provided): button reads
                   "PLACE PART" and spawns the part into the player's
                   hand via the pickPart op. -->
          <div class="pb__insp-foot">
            {#if onSelect}
              <button
                type="button"
                class="pb__place pb__place--select"
                onclick={() => onSelect?.(p.name)}
              >
                ↵ select{assignLabel ? ` → ${assignLabel}` : ''}
              </button>
            {:else if onPick}
              <button
                type="button"
                class="pb__place"
                onclick={() => onPick?.(p.name)}
              >
                ↵ place part
              </button>
            {:else}
              <button type="button" class="pb__place" disabled>
                ↵ place part
              </button>
            {/if}
          </div>
        {:else}
          <div class="pb__insp-empty">Select a part to inspect.</div>
        {/if}
      </aside>
    </div>

    <!-- ── FOOTER ──────────────────────────────────────────────── -->
    <footer class="pb__foot">
      <span class="pb__foot-grp">
        <kbd>esc</kbd> close
      </span>
      <span class="pb__foot-grp">
        <kbd>↑↓</kbd> navigate
      </span>
      <span class="pb__foot-spacer"></span>
      <span class="pb__foot-grp pb__foot-dim">
        <kbd>P</kbd> toggle browser
      </span>
      <span class="pb__foot-grp pb__foot-dim">
        <kbd>/</kbd> command palette
      </span>
      <span class="pb__foot-grp pb__foot-dim">
        <kbd>1-9</kbd> hotbar
      </span>
    </footer>
  </section>
{/if}

<style>
  /* ── BACKDROP + SHELL ─────────────────────────────────────────── */
  /* `pointer-events: auto` is load-bearing: VabEditor's parent
     `.stage` sets `pointer-events: none`, and its sibling rule
     `.stage > * { pointer-events: auto }` is Svelte-scoped to
     VabEditor's own elements (via the per-component class hash), so
     this child component's elements inherit `none` from `.stage`
     unless we set it explicitly here. Without this every click /
     hover inside the modal silently no-ops. */
  .pb-backdrop {
    position: fixed; inset: 0; z-index: 49;
    pointer-events: auto;
    background: rgba(10, 13, 18, 0.55);
    backdrop-filter: blur(2px);
    -webkit-backdrop-filter: blur(2px);
    animation: pb-fade 180ms ease both;
  }
  .pb {
    /* Bottom inset clears the hotbar (--hb-h from Hotbar.svelte's
       :root) with a 14px breathing gap so the picker chrome and the
       hotbar don't visually collide. The hotbar still paints atop
       this modal (z:51 > 50), but keeping the modal off the hotbar
       row means the picker's footer + cards stay fully visible. */
    position: fixed; inset: 46px 14px calc(var(--hb-h, 64px) + 14px) 14px; z-index: 50;
    pointer-events: auto;
    display: grid;
    grid-template-rows: 32px 1fr 24px;
    min-height: 0;
    background:
      linear-gradient(180deg, rgba(17, 22, 29, 0.92), rgba(17, 22, 29, 0.86)),
      repeating-linear-gradient(0deg, transparent 0 23px, var(--rule-0) 23px 24px);
    border: 1px solid var(--rule-2);
    box-shadow:
      0 1px 0 0 var(--rule-0) inset,
      0 0 0 1px rgba(0, 0, 0, 0.55),
      0 26px 70px -22px rgba(0, 0, 0, 0.75);
    backdrop-filter: blur(14px);
    -webkit-backdrop-filter: blur(14px);
    clip-path: polygon(
      0 0, 100% 0,
      100% calc(100% - 12px), calc(100% - 12px) 100%,
      12px 100%, 0 calc(100% - 12px)
    );
    animation: pb-rise 220ms cubic-bezier(0.2, 0.7, 0.2, 1) both;
    outline: none;
    color: var(--text-1);
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 13px;
    font-weight: 500;
  }
  .pb::before {
    /* Left accent stripe — same affordance as VabEditor's .win--tree */
    content: ''; position: absolute; left: 0; top: 0; bottom: 0;
    width: 2px; background: var(--warm); opacity: 0.7;
  }

  /* ── HEADER ───────────────────────────────────────────────────── */
  .pb__title {
    display: flex; align-items: center;
    gap: 10px; padding: 0 6px 0 10px; height: 32px;
    background: linear-gradient(180deg, rgba(35, 44, 57, 0.55), rgba(24, 31, 41, 0.55));
    border-bottom: 1px solid var(--rule-2);
    user-select: none;
  }
  .pb__grip {
    display: inline-flex; flex-direction: column; gap: 2px;
    padding-right: 4px; border-right: 1px solid var(--rule-2);
    height: 14px; justify-content: center;
    flex: 0 0 auto;
  }
  .pb__grip span { display: block; width: 9px; height: 0; border-top: 1px solid var(--rule-3); }
  .pb__name {
    display: inline-flex; align-items: center; gap: 7px;
    flex: 0 0 auto;
  }
  .pb__name-tag {
    font-family: 'IBM Plex Sans Condensed', sans-serif; font-size: 11px; font-weight: 600;
    color: var(--warm); letter-spacing: 0.10em;
    padding: 1px 6px; border: 1px solid var(--warm);
    background: var(--warm-bg);
    border-radius: 2px; line-height: 1.1;
  }
  .pb__name-text {
    font-family: 'IBM Plex Sans Condensed', sans-serif; font-weight: 600;
    font-size: 13px; letter-spacing: 0.14em; color: var(--text-1);
    text-transform: uppercase;
  }
  /* Pill that lights up when the picker was opened as a slot-assignment
     target (vs. browse). Reinforces the SELECT button at the bottom. */
  .pb__assign-tag {
    margin-left: 6px;
    font-family: 'IBM Plex Sans Condensed', sans-serif; font-size: 11px;
    font-weight: 600; letter-spacing: 0.10em; text-transform: uppercase;
    color: var(--accent);
    padding: 1px 6px; border: 1px solid var(--accent-dim);
    background: var(--accent-bg);
    border-radius: 2px; line-height: 1.1;
  }
  .pb__chips { display: inline-flex; align-items: center; gap: 4px; flex: 0 0 auto; }
  .pb__sep { width: 1px; height: 12px; background: var(--rule-2); margin: 0 4px; }
  .pb__close {
    width: 18px; height: 18px; padding: 0;
    background: transparent; border: 1px solid transparent;
    color: var(--text-3); cursor: pointer;
    display: inline-flex; align-items: center; justify-content: center;
  }
  .pb__close svg { width: 10px; height: 10px; }
  .pb__close:hover { color: var(--warm); border-color: var(--warm); background: var(--warm-bg); }
  .pb__search {
    flex: 1 1 auto;
    display: flex; align-items: center; gap: 8px;
    height: 22px; padding: 0 8px;
    margin: 0 4px;
    border: 1px solid var(--rule-2);
    background: rgba(10, 13, 18, 0.55);
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    color: var(--text-2);
    min-width: 0;
  }
  .pb__search-icon { color: var(--accent); font-size: 11px; flex: 0 0 auto; }
  .pb__search input {
    flex: 1 1 auto;
    background: transparent; border: none; outline: none;
    color: var(--text-1);
    font: inherit; font-size: 13px; font-weight: 500;
    letter-spacing: 0.02em;
    min-width: 0;
  }
  .pb__search input::placeholder { color: var(--text-3); }
  .pb__search-count {
    flex: 0 0 auto;
    font-size: 11px; letter-spacing: 0.10em; text-transform: uppercase;
    color: var(--text-2); font-weight: 500;
    padding-left: 8px; border-left: 1px solid var(--rule-1);
  }
  .pb__chips { gap: 4px; }
  .pb__text-btn {
    font-family: 'IBM Plex Sans Condensed', sans-serif; font-size: 11px;
    font-weight: 600; letter-spacing: 0.14em; text-transform: uppercase;
    background: transparent; border: 1px solid transparent;
    color: var(--text-2); padding: 2px 7px; cursor: pointer;
  }
  .pb__text-btn:hover { color: var(--accent); border-color: var(--accent-dim); background: var(--accent-bg); }

  /* ── BODY ────────────────────────────────────────────────────── */
  .pb__body {
    display: grid;
    grid-template-columns: 220px 1fr 320px;
    min-height: 0;
  }

  /* ── CATEGORIES ──────────────────────────────────────────────── */
  .pb__cats {
    overflow-y: auto;
    padding: 10px 0 14px;
    border-right: 1px solid var(--rule-1);
    background: rgba(10, 13, 18, 0.35);
  }
  .pb__cats::-webkit-scrollbar { width: 6px; }
  .pb__cats::-webkit-scrollbar-thumb { background: var(--rule-2); }

  .pb__rail-lbl {
    padding: 0 14px 8px;
    font-family: 'IBM Plex Sans Condensed', sans-serif; font-size: 11px;
    font-weight: 600; letter-spacing: 0.14em;
    color: var(--text-3); text-transform: uppercase;
  }
  .pb__cat {
    display: flex; align-items: center; gap: 10px;
    width: 100%;
    min-height: 30px;
    padding: 0 14px;
    background: transparent;
    border: none; border-left: 2px solid transparent;
    color: var(--text-1);
    font: inherit; text-align: left; cursor: pointer;
  }
  .pb__cat:hover {
    background: linear-gradient(90deg, var(--accent-bg) 0%, transparent 80%);
    border-left-color: var(--accent-dim);
  }
  .pb__cat--active {
    background: linear-gradient(90deg, var(--warm-bg-strong) 0%, var(--warm-bg) 70%, transparent);
    border-left-color: var(--warm);
    color: var(--text-1);
  }
  .pb__cat-glyph {
    flex: 0 0 14px; width: 14px; height: 14px; color: var(--accent);
    display: inline-flex;
  }
  .pb__cat--active .pb__cat-glyph { color: var(--warm); }
  .pb__cat-name {
    flex: 1 1 auto; font-size: 13px; font-weight: 500;
    white-space: nowrap; overflow: hidden; text-overflow: ellipsis;
  }
  .pb__cat-count {
    flex: 0 0 auto; font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 12px; font-weight: 500;
    color: var(--text-3); letter-spacing: 0.02em;
  }
  .pb__cat--active .pb__cat-count { color: var(--warm); }

  /* ── MIDDLE ──────────────────────────────────────────────────── */
  .pb__main {
    overflow-y: auto;
    padding: 8px 18px 18px;
    min-width: 0;
  }
  .pb__main::-webkit-scrollbar { width: 8px; }
  .pb__main::-webkit-scrollbar-thumb { background: var(--rule-2); }
  .pb__placeholder {
    padding: 40px 14px;
    color: var(--text-2); font-size: 13px; text-align: center;
  }
  .pb__placeholder strong { color: var(--text-1); }
  .pb__empty {
    padding: 14px;
    color: var(--text-3); font-size: 12px; letter-spacing: 0.08em;
    font-family: 'IBM Plex Sans Condensed', sans-serif; font-weight: 500;
    text-transform: uppercase;
  }

  .pb__major {
    display: flex; align-items: center; gap: 10px;
    width: 100%;
    margin-top: 12px;
    padding: 6px 0;
    background: transparent;
    border: none;
    color: var(--text-1);
    font: inherit; text-align: left; cursor: pointer;
    border-bottom: 1px solid var(--rule-1);
  }
  .pb__major:first-child { margin-top: 0; }
  .pb__major:hover { color: var(--accent); border-color: var(--accent-dim); }
  .pb__major-chev { color: var(--accent); font-size: 12px; width: 12px; text-align: center; }
  .pb__major-name {
    font-family: 'IBM Plex Sans Condensed', sans-serif; font-weight: 600;
    font-size: 14px; letter-spacing: 0.14em; text-transform: uppercase;
    color: var(--text-1);
  }
  .pb__major-count {
    margin-left: auto;
    font-family: 'IBM Plex Sans Condensed', sans-serif; font-size: 12px;
    font-weight: 500; color: var(--text-3); letter-spacing: 0.02em;
  }

  .pb__minor {
    margin-top: 10px;
    padding-left: 0;
  }
  .pb__minor-row {
    display: flex; align-items: center; gap: 8px;
    width: 100%;
    padding: 4px 0 6px;
    background: transparent; border: none;
    color: var(--text-1);
    font: inherit; text-align: left; cursor: pointer;
  }
  .pb__minor-chev { color: var(--accent); font-size: 11px; width: 10px; text-align: center; flex: 0 0 auto; }
  .pb__minor-name {
    font-family: 'IBM Plex Sans Condensed', sans-serif; font-size: 12px;
    font-weight: 600; letter-spacing: 0.10em; text-transform: uppercase;
    color: var(--accent);
  }
  .pb__minor-rule {
    flex: 1 1 auto; height: 1px; background: var(--rule-1);
  }
  .pb__minor-count {
    font-family: 'IBM Plex Sans Condensed', sans-serif; font-size: 12px;
    font-weight: 500; color: var(--text-3); letter-spacing: 0.02em;
  }
  .pb__minor-row:hover .pb__minor-name { color: var(--text-1); }
  .pb__minor-row:hover .pb__minor-chev { color: var(--text-1); }
  .pb__cards {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(150px, 1fr));
    gap: 10px;
  }

  /* Card layout: stacked, title on top, icon middle, stat bottom.
     Selected state uses higher specificity (`.pb__card.pb__card--selected`)
     than `:hover` (specificity 0,2,0 from class+pseudo) so the warm
     selection styling beats the cyan hover styling. */
  .pb__card {
    display: grid;
    grid-template-rows: auto 1fr auto;
    gap: 6px;
    padding: 8px 10px 8px;
    min-height: 124px;
    background: rgba(24, 31, 41, 0.45);
    border: 1px solid var(--rule-1);
    color: var(--text-1);
    font: inherit; text-align: left; cursor: pointer;
  }
  .pb__card:hover {
    border-color: var(--accent-dim);
    background: linear-gradient(135deg, var(--accent-bg) 0%, rgba(24, 31, 41, 0.65) 80%);
  }
  .pb__card.pb__card--selected,
  .pb__card.pb__card--selected:hover {
    border-color: var(--warm);
    background: linear-gradient(135deg, var(--warm-bg-strong) 0%, rgba(24, 31, 41, 0.7) 90%);
    box-shadow: 0 0 0 1px var(--warm-bg-strong) inset, 0 0 18px -4px rgba(240, 185, 107, 0.4);
  }
  .pb__card-title {
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 13px; font-weight: 600; color: var(--text-1);
    line-height: 1.15;
    /* Up to two lines, ellipsis on overflow. -webkit-line-clamp keeps
       the visual rhythm consistent across cards. */
    display: -webkit-box;
    -webkit-box-orient: vertical;
    -webkit-line-clamp: 2;
    line-clamp: 2;
    overflow: hidden;
    word-break: break-word;
  }
  .pb__card.pb__card--selected .pb__card-title { color: var(--warm); }
  .pb__card-icon {
    align-self: center; justify-self: center;
    width: 72px; height: 72px;
    display: inline-flex; align-items: center; justify-content: center;
  }
  .pb__card-icon img {
    width: 100%; height: 100%; object-fit: contain;
    /* Belt-and-suspenders to the `draggable="false"` attribute on
       the <img>: kill Chromium's HTML5 native drag at the CSS level
       too, so any future <img> added under a card doesn't break the
       drag-to-hotbar gesture by firing dragstart + pointercancel
       the moment the user mousedowns on the icon. */
    -webkit-user-drag: none;
    user-select: none;
  }
  .pb__card-glyph {
    width: 36px; height: 36px; color: var(--accent);
    display: inline-flex;
  }
  .pb__card-stat {
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 12px; font-weight: 500;
    color: var(--text-3); letter-spacing: 0.02em;
    white-space: nowrap; overflow: hidden; text-overflow: ellipsis;
  }
  .pb__card.pb__card--selected .pb__card-stat { color: var(--warm); opacity: 0.85; }

  /* ── INSPECTOR ───────────────────────────────────────────────── */
  .pb__insp {
    overflow-y: auto;
    padding: 14px 16px 16px;
    border-left: 1px solid var(--rule-1);
    background: rgba(10, 13, 18, 0.35);
    display: flex; flex-direction: column;
  }
  .pb__insp::-webkit-scrollbar { width: 6px; }
  .pb__insp::-webkit-scrollbar-thumb { background: var(--rule-2); }

  .pb__insp-empty {
    margin: auto; color: var(--text-2); font-size: 13px;
    font-family: 'IBM Plex Sans Condensed', sans-serif; letter-spacing: 0.04em;
  }
  .pb__insp-iconwrap {
    width: 100%; height: 168px;
    display: flex; align-items: center; justify-content: center;
    background: rgba(10, 13, 18, 0.6);
    border: 1px solid var(--rule-1);
    margin-bottom: 12px;
  }
  .pb__insp-icon {
    max-width: 80%; max-height: 80%;
    object-fit: contain;
  }
  .pb__insp-iconfallback {
    width: 56px; height: 56px; color: var(--accent);
    display: inline-flex;
  }
  .pb__insp-title {
    margin: 0;
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-weight: 600; font-size: 18px; color: var(--text-1);
    letter-spacing: 0.01em; line-height: 1.15;
  }
  .pb__insp-sub {
    margin: 6px 0 12px;
    display: flex; flex-wrap: wrap; gap: 6px;
    font-family: 'IBM Plex Sans Condensed', sans-serif; font-size: 12px;
    font-weight: 500;
    color: var(--text-2); letter-spacing: 0.02em;
  }
  .pb__insp-dot { opacity: 0.5; }

  .pb__insp-data {
    margin: 0;
    display: grid;
    grid-template-columns: 1fr 1fr;
    gap: 12px 16px;
    padding: 12px 0;
    border-top: 1px solid var(--rule-1);
    border-bottom: 1px solid var(--rule-1);
  }
  .pb__insp-data > div { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
  .pb__insp-data dt {
    font-family: 'IBM Plex Sans Condensed', sans-serif; font-size: 11px;
    font-weight: 600; letter-spacing: 0.12em; text-transform: uppercase;
    color: var(--text-3);
  }
  .pb__insp-data dd {
    margin: 0; font-size: 14px; color: var(--text-1); font-weight: 500;
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    overflow: hidden; text-overflow: ellipsis; white-space: nowrap;
  }
  .pb__insp-mfr {
    margin-top: 12px;
    font-family: 'IBM Plex Sans Condensed', sans-serif; font-size: 12px;
    font-weight: 500;
    color: var(--text-2); letter-spacing: 0.02em;
  }
  .pb__insp-desc {
    margin: 8px 0 14px;
    font-size: 13px; line-height: 1.5; color: var(--text-2);
    font-weight: 500;
  }
  .pb__insp-foot {
    margin-top: auto;
    padding-top: 8px;
    border-top: 1px solid var(--rule-1);
  }
  .pb__place {
    width: 100%; height: 34px;
    background: var(--warm-bg);
    border: 1px solid var(--warm);
    color: var(--warm);
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-weight: 600; font-size: 13px; letter-spacing: 0.14em;
    text-transform: uppercase;
    cursor: pointer;
  }
  .pb__place:disabled { opacity: 0.4; cursor: not-allowed; }
  .pb__place:not(:disabled):hover {
    background: var(--warm); color: var(--ink-0);
  }
  /* Active SELECT — solid warm so it reads as the primary action of the
     dialog when in assign mode. */
  .pb__place--select {
    background: var(--warm);
    color: var(--ink-0);
  }
  .pb__place--select:hover {
    background: var(--warm); color: var(--ink-0);
    box-shadow: 0 0 0 2px var(--warm-bg-strong);
  }

  /* ── FOOTER ──────────────────────────────────────────────────── */
  .pb__foot {
    display: flex; align-items: center; gap: 14px;
    padding: 0 14px;
    background: rgba(10, 13, 18, 0.55);
    border-top: 1px solid var(--rule-1);
    font-family: 'IBM Plex Sans Condensed', sans-serif; font-size: 12px;
    font-weight: 500;
    color: var(--text-2); letter-spacing: 0.02em;
  }
  .pb__foot-grp { display: inline-flex; align-items: center; gap: 6px; }
  .pb__foot-grp kbd {
    display: inline-flex; align-items: center; justify-content: center;
    min-width: 18px; height: 16px; padding: 0 5px;
    background: rgba(35, 44, 57, 0.65);
    border: 1px solid var(--rule-2);
    color: var(--text-1); font-weight: 600;
    font-family: inherit; font-size: 11px; letter-spacing: 0.02em;
  }
  .pb__foot-spacer { flex: 1 1 auto; }
  .pb__foot-dim { color: var(--text-3); }
  .pb__foot-dim kbd { color: var(--text-3); }

  /* ── CATEGORY GLYPHS (inline-styled CSS-only schematics) ────── */
  /* Each glyph is a single span with a background-image: SVG so the
     element stays tiny and we don't have to thread a `@html` set
     through every component. */
  .pb__cat-glyph, .pb__card-glyph, .pb__insp-iconfallback {
    background-repeat: no-repeat;
    background-position: center;
    background-size: contain;
  }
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
  /* Warm-tinted variants when inside the active category row */
  .pb__cat--active .g-pod,     .pb__cat--active .g-tank,    .pb__cat--active .g-engine,
  .pb__cat--active .g-srb,     .pb__cat--active .g-struct,  .pb__cat--active .g-aero,
  .pb__cat--active .g-sci,     .pb__cat--active .g-power,   .pb__cat--active .g-comm,
  .pb__cat--active .g-control, .pb__cat--active .g-misc {
    filter: hue-rotate(-180deg) saturate(2) brightness(1.08);
  }

  /* ── ANIMATIONS ──────────────────────────────────────────────── */
  @keyframes pb-fade {
    from { opacity: 0; }
    to   { opacity: 1; }
  }
  @keyframes pb-rise {
    from { opacity: 0; transform: translateY(8px) scale(0.995); }
    to   { opacity: 1; transform: translateY(0) scale(1); }
  }
</style>
