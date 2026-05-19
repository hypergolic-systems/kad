<script lang="ts">
  // KAD Command Palette. Opens with `/` from VabEditor; closes on Esc,
  // Enter (commits), or 1-0 on a highlighted row (commits to a hotbar
  // slot). Center-screen card; no full-area backdrop — we want the VAB
  // visible behind. Keyboard-first by design: arrow keys move a visual
  // highlight between the input row (selectedIndex = -1) and the result
  // rows (0..results.length - 1). Input always keeps DOM focus so typing
  // continues uninterrupted; the highlight is purely visual state.

  import { useKadPartCatalog } from './catalog/use-catalog.svelte';
  import { searchCatalog } from './catalog/search';

  interface Props {
    open: boolean;
    onClose: () => void;
    /** Pick the part into the player's hand. Caller is responsible for
     *  any post-pick chrome work; the palette closes itself before
     *  invoking this so the editor sees an already-dismissed palette. */
    onPick: (partName: string) => void;
    /** Bind the part to hotbar slot `slot` (0..9 — same indexing as
     *  digitKeyToSlot in VabEditor). Caller closes the palette; the
     *  palette dispatches and then asks to close via onClose. */
    onBindSlot: (slot: number, partName: string) => void;
  }
  let { open, onClose, onPick, onBindSlot }: Props = $props();

  const catalog = useKadPartCatalog();

  // Effectively "all matches that are worth showing" — the catalog
  // hovers around 300 entries and searchCatalog already drops score=0
  // misses, so realistic single-letter queries stay well under this.
  // The results section is scroll-clamped via CSS max-height, so even
  // a noisy 80-row hit set stays visually compact.
  const RESULT_LIMIT = 100;

  let searchTerm = $state('');
  // -1 ⇒ input is highlighted (cursor sits in the input row visually);
  // 0..results.length-1 ⇒ that row is highlighted. Stays at -1 until
  // the user explicitly presses ArrowDown — matches the user's spec
  // ("vertical navigation … between the search box focus and the
  // results"), so the first key after opening is whatever they want to
  // type, not an accidental Enter committing the wrong part.
  let selectedIndex = $state(-1);
  let inputEl = $state<HTMLInputElement | null>(null);
  let listEl = $state<HTMLOListElement | null>(null);

  const results = $derived(searchCatalog(catalog.entries, searchTerm, RESULT_LIMIT));
  const totalParts = $derived(catalog.entries.length);

  // Clamp selectedIndex into [-1, results.length - 1]. When the user
  // types and the results shrink we don't want a stale highlight
  // pointing past the end — clamp on every results change.
  $effect(() => {
    const max = results.length - 1;
    if (selectedIndex > max) selectedIndex = max;
  });

  // Scroll the highlighted row into view as the user arrows through a
  // long match set. `block: 'nearest'` only scrolls when the row is
  // actually offscreen — typing or moving within the visible band
  // stays still. No smooth-scroll: instant feedback per the editor's
  // overall no-transitions-on-state-changes contract.
  $effect(() => {
    if (selectedIndex < 0 || !listEl) return;
    const row = listEl.querySelector<HTMLElement>(
      `[data-row-i="${selectedIndex}"]`,
    );
    row?.scrollIntoView({ block: 'nearest' });
  });

  // Open/close lifecycle: focus the input on transition into open;
  // reset search state on transition into closed so the next open
  // starts clean.
  $effect(() => {
    if (open) {
      requestAnimationFrame(() => inputEl?.focus());
    } else {
      searchTerm = '';
      selectedIndex = -1;
    }
  });

  // Window-level Esc fallback. If focus drifts off the input (e.g. the
  // user click-throughs into the game scene via the transparent stage),
  // the input's onkeydown won't fire — but the player still expects
  // Esc to close the palette. Same affordance PartBrowser provides via
  // its own window listener.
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

  function commit(): void {
    // Enter with no highlight picks the first result if any; Enter with
    // a highlight picks that row.
    const idx = selectedIndex >= 0 ? selectedIndex : 0;
    const row = results[idx];
    if (!row) return;
    onClose();
    onPick(row.entry.name);
  }

  function bindTo(slot: number): void {
    if (selectedIndex < 0) return;
    const row = results[selectedIndex];
    if (!row) return;
    onClose();
    onBindSlot(slot, row.entry.name);
  }

  // Hotkey → slot index. Key '1' → 0, '9' → 8, '0' → 9. Identical
  // mapping to VabEditor.digitKeyToSlot — kept local rather than
  // imported because the palette is self-contained and a one-line
  // helper is cheaper than a cross-module import for the same shape.
  function digitToSlot(key: string): number | null {
    if (key.length !== 1) return null;
    const c = key.charCodeAt(0);
    if (c >= 0x31 && c <= 0x39) return c - 0x31;  // '1'..'9' → 0..8
    if (c === 0x30) return 9;                     // '0' → 9
    return null;
  }

  function onInputKeyDown(e: KeyboardEvent): void {
    if (e.ctrlKey || e.metaKey || e.altKey) return;

    if (e.key === 'Escape') {
      e.preventDefault();
      e.stopPropagation();
      onClose();
      return;
    }
    if (e.key === 'ArrowDown') {
      e.preventDefault();
      e.stopPropagation();
      if (selectedIndex < results.length - 1) selectedIndex += 1;
      return;
    }
    if (e.key === 'ArrowUp') {
      e.preventDefault();
      e.stopPropagation();
      if (selectedIndex > -1) selectedIndex -= 1;
      return;
    }
    if (e.key === 'Enter') {
      e.preventDefault();
      e.stopPropagation();
      commit();
      return;
    }

    // Digit keys: bind-to-slot only when a row is highlighted. When
    // the input is the "selected" element, digits flow into the search
    // box untouched so part names with numbers ("mk1", "1.25m") remain
    // searchable.
    const slot = digitToSlot(e.key);
    if (slot !== null && selectedIndex >= 0) {
      e.preventDefault();
      e.stopPropagation();
      bindTo(slot);
      return;
    }
  }

  function onRowPointerEnter(i: number): void {
    selectedIndex = i;
  }

  function onRowClick(i: number): void {
    const row = results[i];
    if (!row) return;
    onClose();
    onPick(row.entry.name);
  }

  // Prevent the input from losing focus when the user clicks a row —
  // mousedown on a non-input element would otherwise blur the input
  // before the click handler runs, defocusing the autofocus contract.
  function onRowMouseDown(e: MouseEvent): void {
    e.preventDefault();
  }
</script>

{#if open}
  <!-- Soft radial vignette behind the palette. Purely visual — pointer-
       events: none so clicks fall through to the scene/VAB underneath,
       not the vignette. Not a dismiss target either: spec says palette
       closes via Esc / Enter / digit-bind only. -->
  <div class="cp-vignette" aria-hidden="true"></div>

  <!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
  <!-- svelte-ignore a11y_no_noninteractive_element_to_interactive_role -->
  <section
    class="cp"
    role="dialog"
    aria-modal="true"
    aria-label="Command palette"
  >
    <div class="cp__inputrow" class:cp__inputrow--active={selectedIndex === -1}>
      <span class="cp__prompt" aria-hidden="true">❯</span>
      <input
        type="text"
        class="cp__input"
        bind:this={inputEl}
        bind:value={searchTerm}
        onkeydown={onInputKeyDown}
        placeholder="Search parts…"
        aria-label="Search parts"
        autocomplete="off"
        spellcheck="false"
      />
      <span class="cp__count">
        {#if searchTerm.trim() === ''}
          {totalParts}
        {:else}
          {results.length} / {totalParts}
        {/if}
      </span>
    </div>

    {#if searchTerm.trim() !== ''}
      <ol
        class="cp__results"
        role="listbox"
        aria-label="Matching parts"
        bind:this={listEl}
      >
        {#if results.length === 0}
          <li class="cp__empty">no matches</li>
        {:else}
          {#each results as r, i (r.entry.name)}
            {@const active = i === selectedIndex}
            <!-- svelte-ignore a11y_click_events_have_key_events -->
            <li
              class="cp__row"
              class:cp__row--active={active}
              role="option"
              aria-selected={active}
              data-row-i={i}
              onpointerenter={() => onRowPointerEnter(i)}
              onmousedown={onRowMouseDown}
              onclick={() => onRowClick(i)}
            >
              <span class="cp__row-num" aria-hidden="true">{i + 1}</span>
              <span class="cp__row-icon" aria-hidden="true">
                {#if r.entry.iconBase64}
                  <img
                    src={`data:image/png;base64,${r.entry.iconBase64}`}
                    alt=""
                    draggable="false"
                  />
                {:else}
                  <span class="cp__row-glyph"></span>
                {/if}
              </span>
              <span class="cp__row-title" title={r.entry.title}>{r.entry.title}</span>
              <span class="cp__row-cat">{r.entry.category}</span>
            </li>
          {/each}
        {/if}
      </ol>
    {/if}

    <footer class="cp__foot">
      <span class="cp__foot-grp"><kbd>↵</kbd> pick</span>
      <span class="cp__foot-dot">·</span>
      <span class="cp__foot-grp"><kbd>1-0</kbd> hotbar</span>
      <span class="cp__foot-spacer"></span>
      <span class="cp__foot-grp cp__foot-dim"><kbd>↑↓</kbd> navigate</span>
      <span class="cp__foot-dot cp__foot-dim">·</span>
      <span class="cp__foot-grp cp__foot-dim"><kbd>esc</kbd> close</span>
    </footer>
  </section>
{/if}

<style>
  /* Soft radial vignette behind the palette. Not a backdrop — no blur,
     no click-to-close — just visual emphasis that the eye locks onto.
     pointer-events: none lets clicks pass through to the VAB. */
  .cp-vignette {
    position: fixed; inset: 0; z-index: 52;
    pointer-events: none;
    background:
      radial-gradient(
        ellipse 620px 460px at 50% 38vh,
        rgba(0, 0, 0, 0.42) 0%,
        rgba(0, 0, 0, 0.18) 50%,
        rgba(0, 0, 0, 0) 80%
      );
    animation: cp-fade 100ms ease both;
  }

  .cp {
    position: fixed;
    left: 50%;
    /* Anchor the TOP of the palette, not its centre — otherwise the
       y-axis half-translate would shift the search input upward each
       time the results drawer grew, making the input "jump around" on
       every keystroke. Now the input row is pinned and results
       open as a drawer that drops below it. */
    top: 22vh;
    transform: translateX(-50%);
    width: 520px;
    max-width: calc(100vw - 32px);
    z-index: 53;
    pointer-events: auto;

    display: flex;
    flex-direction: column;
    min-height: 0;
    background:
      linear-gradient(180deg, rgba(17, 22, 29, 0.94), rgba(17, 22, 29, 0.88)),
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
    animation: cp-fade 100ms ease both;
    color: var(--text-1);
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 13px;
    font-weight: 500;
  }
  .cp::before {
    /* Left warm accent stripe — same affordance as .pb::before. */
    content: ''; position: absolute; left: 0; top: 0; bottom: 0;
    width: 2px; background: var(--warm); opacity: 0.7;
    pointer-events: none;
  }

  /* ── INPUT ROW ─────────────────────────────────────────────────── */
  .cp__inputrow {
    display: flex; align-items: center; gap: 10px;
    height: 44px;
    padding: 0 12px 0 16px;
    border-bottom: 1px solid var(--rule-1);
    background: linear-gradient(180deg, rgba(35, 44, 57, 0.32), rgba(24, 31, 41, 0.20));
  }
  .cp__inputrow--active {
    /* Subtle reinforcement that the input "row" is the cursor's slot
       when selectedIndex is -1. The blink-cursor in the <input> is the
       real affordance; this is just a quiet underline of warm. */
    box-shadow: inset 0 -2px 0 0 var(--warm);
  }
  .cp__prompt {
    color: var(--accent);
    font-family: 'IBM Plex Mono', monospace;
    font-size: 15px; font-weight: 600;
    flex: 0 0 auto;
    line-height: 1;
  }
  .cp__input {
    flex: 1 1 auto;
    height: 100%;
    background: transparent; border: none; outline: none;
    color: var(--text-1);
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 16px; font-weight: 500;
    letter-spacing: 0.02em;
    min-width: 0;
  }
  .cp__input::placeholder { color: var(--text-3); }
  .cp__count {
    flex: 0 0 auto;
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 11px;
    font-weight: 500;
    letter-spacing: 0.10em;
    text-transform: uppercase;
    color: var(--text-3);
  }

  /* ── RESULTS ───────────────────────────────────────────────────── */
  .cp__results {
    margin: 0;
    padding: 6px 0;
    list-style: none;
    border-bottom: 1px solid var(--rule-1);
    /* Scrollable drawer — keeps the palette's overall footprint
       bounded regardless of match-set size. ~5 rows visible at the
       default 52px row height; the drawer keeps growing until it
       hits this cap, then scrolls. */
    max-height: min(48vh, 380px);
    overflow-y: auto;
    overscroll-behavior: contain;
  }
  .cp__results::-webkit-scrollbar { width: 6px; }
  .cp__results::-webkit-scrollbar-thumb { background: var(--rule-2); }
  .cp__results::-webkit-scrollbar-track { background: transparent; }
  .cp__empty {
    padding: 14px 16px;
    color: var(--text-3);
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 12px;
    letter-spacing: 0.10em;
    text-transform: uppercase;
  }
  .cp__row {
    display: grid;
    grid-template-columns: 26px 36px 1fr auto;
    column-gap: 12px;
    align-items: center;
    min-height: 52px;
    padding: 6px 16px 6px 14px;
    border-left: 2px solid transparent;
    cursor: pointer;
    color: var(--text-1);
  }
  .cp__row-num {
    font-family: 'IBM Plex Mono', monospace;
    font-size: 11px;
    font-weight: 500;
    color: var(--text-3);
    text-align: right;
    letter-spacing: 0.02em;
    font-variant-numeric: tabular-nums;
  }
  .cp__row--active .cp__row-num {
    color: var(--warm);
  }
  .cp__row + .cp__row { border-top: 1px solid var(--rule-0); }
  .cp__row:hover {
    background: linear-gradient(90deg, var(--accent-bg) 0%, transparent 80%);
    border-left-color: var(--accent-dim);
  }
  .cp__row.cp__row--active,
  .cp__row.cp__row--active:hover {
    background: linear-gradient(90deg, var(--warm-bg-strong) 0%, var(--warm-bg) 60%, transparent);
    border-left-color: var(--warm);
  }
  .cp__row-icon {
    width: 36px; height: 36px;
    display: inline-flex; align-items: center; justify-content: center;
    background: rgba(10, 13, 18, 0.45);
    border: 1px solid var(--rule-1);
  }
  .cp__row-icon img {
    display: block;
    width: 30px; height: 30px;
    object-fit: contain;
    image-rendering: pixelated;
  }
  .cp__row-glyph {
    width: 18px; height: 18px;
    border: 1px solid var(--rule-2);
  }
  .cp__row-title {
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 14px; font-weight: 600;
    color: var(--text-1);
    line-height: 1.2;
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
  }
  .cp__row--active .cp__row-title {
    color: var(--warm);
  }
  .cp__row-cat {
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 11px;
    font-weight: 500;
    letter-spacing: 0.12em;
    text-transform: uppercase;
    color: var(--text-3);
    white-space: nowrap;
  }
  .cp__row--active .cp__row-cat {
    color: var(--warm);
    opacity: 0.7;
  }

  /* ── FOOTER ────────────────────────────────────────────────────── */
  .cp__foot {
    display: flex; align-items: center; gap: 8px;
    height: 24px;
    padding: 0 16px;
    background: linear-gradient(180deg, rgba(24, 31, 41, 0.30), rgba(17, 22, 29, 0.55));
    color: var(--text-3);
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 11px;
    font-weight: 500;
    letter-spacing: 0.10em;
    text-transform: uppercase;
    user-select: none;
  }
  .cp__foot-spacer { flex: 1 1 auto; }
  .cp__foot-dot { color: var(--rule-3); }
  .cp__foot-dim { color: var(--text-3); opacity: 0.7; }
  .cp__foot-grp { display: inline-flex; align-items: center; gap: 6px; }
  .cp__foot kbd {
    font-family: 'IBM Plex Mono', monospace;
    font-size: 10px;
    font-weight: 600;
    letter-spacing: 0;
    color: var(--text-2);
    background: rgba(10, 13, 18, 0.55);
    border: 1px solid var(--rule-2);
    padding: 1px 5px;
    border-radius: 2px;
  }

  /* Entry animation — opacity only, 100ms, no rise/scale. Anything
     longer fights the input-latency budget DG already eats. No exit
     animation; the {#if open} just unmounts. */
  @keyframes cp-fade {
    from { opacity: 0; }
    to   { opacity: 1; }
  }
</style>
