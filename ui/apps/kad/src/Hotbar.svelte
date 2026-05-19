<script lang="ts">
  // Bottom-edge hotbar. Stateless view — parent owns the slot array
  // and decides what each click means. Subscribes to the part catalog
  // directly so it can resolve a slot's partName → icon without
  // threading every part through props.
  //
  // Slot indexing: `slots[0]` is the leftmost slot, displayed with the
  // '1' key; `slots[9]` is the rightmost, displayed with '0'. Matches
  // most editors / KSP's stock convention.

  import { useKadPartCatalog } from './catalog/use-catalog.svelte';

  const KEY_LABELS = ['1','2','3','4','5','6','7','8','9','0'] as const;

  interface Props {
    /** Per-slot part name (kadPartCatalog `name` field), or null for empty. */
    slots: readonly (string | null)[];
    /** Fired on single click. Parent typically opens the picker for an
     *  empty slot and reserves filled-slot clicks for the future spawn
     *  gesture. Modifier-flagged variants (shift/ctrl) won't work in
     *  CEF — DG doesn't forward keyboard modifier flags on mouse
     *  events — so use `onSlotDoubleClick` for "edit existing". */
    onSlotClick: (slotIndex: number, e: MouseEvent) => void;
    /** Fired on double click — used by the parent as the canonical
     *  "open the picker to (re)assign this slot" gesture. */
    onSlotDoubleClick: (slotIndex: number, e: MouseEvent) => void;
    /** Cycle hotbar pages. The parent owns the page index + array of
     *  pages; the bar is stateless about which page it's on. */
    onPrev: () => void;
    onNext: () => void;
    /** Active page (0-indexed) and total page count, rendered as a
     *  small "N/M" indicator between the chevrons and the slots. */
    pageIndex: number;
    pageCount: number;
    /** Slot index the parent's drag-from-picker gesture is currently
     *  pointed at, or null when no drag is over a slot. Drives the
     *  drop-hint styling so the player can see which slot would
     *  receive the part if they released the pointer now. */
    dragTargetSlot?: number | null;
  }
  let {
    slots,
    onSlotClick,
    onSlotDoubleClick,
    onPrev,
    onNext,
    pageIndex,
    pageCount,
    dragTargetSlot = null,
  }: Props = $props();

  // Catalog is one-shot on EDITOR entry; map name → entry once per
  // load so we don't iterate 300 entries on every render.
  const catalog = useKadPartCatalog();
  const partsByName = $derived(
    new Map(catalog.entries.map((e) => [e.name, e])),
  );

  // Wheel cycles pages — one cycle per scroll gesture, regardless of
  // intensity. Detecting "gesture" by time: any wheel event that
  // arrives within GESTURE_GAP_MS of the previous one is treated as
  // part of the same gesture and suppressed. A real hardware wheel
  // notch is a single isolated event so each detent cycles once; a
  // Mac trackpad swipe is a burst of dozens of events spanning a
  // few hundred ms (including momentum) — they collapse to one
  // cycle. Cycling multiple pages requires multiple discrete
  // gestures with a brief pause between them.
  let lastWheelAt = 0;
  let firedInGesture = false;
  const GESTURE_GAP_MS = 100;

  function onWheel(e: WheelEvent): void {
    if (e.deltaY === 0) return;
    e.preventDefault();
    const now = performance.now();
    if (now - lastWheelAt > GESTURE_GAP_MS) {
      firedInGesture = false;
    }
    lastWheelAt = now;
    if (firedInGesture) return;
    firedInGesture = true;
    if (e.deltaY > 0) onNext();
    else onPrev();
  }
</script>

<footer class="hb" aria-label="Hotbar">
  <!-- One contiguous strip wrapping the chevrons + slots. The wheel
       handler lives here so scrolling anywhere over the strip cycles
       pages, including over the small gaps between slots. Pointer
       events are enabled on the strip so it captures wheel events;
       the ~0.4% alpha fill keeps DG's HitTestAlpha gate satisfied so
       the wheel reaches CEF rather than falling through to KSP's
       camera zoom. -->
  <div class="hb__strip" onwheel={onWheel}>
    <button
      type="button"
      class="hb__cycle hb__cycle--prev"
      aria-label="Previous hotbar page"
      onclick={onPrev}
    >
      <svg viewBox="0 0 10 16" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round">
        <polyline points="7,2 2,8 7,14" />
      </svg>
    </button>

    <div class="hb__slots" role="toolbar" aria-label="Part hotbar">
      {#each slots as partName, i (i)}
        {@const entry = partName ? partsByName.get(partName) : undefined}
        {@const filled = partName != null}
        {@const isDragTarget = i === dragTargetSlot}
        <button
          type="button"
          class="hb__slot"
          class:hb__slot--filled={filled}
          class:hb__slot--drop={isDragTarget}
          data-hotbar-slot={i}
          aria-label={entry ? `Hotbar slot ${KEY_LABELS[i]}: ${entry.title}` : `Hotbar slot ${KEY_LABELS[i]} (empty)`}
          title={entry?.title ?? ''}
          onclick={(e) => onSlotClick(i, e)}
          ondblclick={(e) => onSlotDoubleClick(i, e)}
        >
          <span class="hb__key">{KEY_LABELS[i]}</span>
          {#if entry?.iconBase64}
            <img class="hb__icon" src={`data:image/png;base64,${entry.iconBase64}`} alt="" />
          {:else if partName}
            <span class="hb__pending" aria-hidden="true">{partName.slice(0, 4)}</span>
          {:else}
            <span class="hb__empty" aria-hidden="true"></span>
          {/if}
        </button>
      {/each}
    </div>

    <button
      type="button"
      class="hb__cycle hb__cycle--next"
      aria-label="Next hotbar page"
      onclick={onNext}
    >
      <svg viewBox="0 0 10 16" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round">
        <polyline points="3,2 8,8 3,14" />
      </svg>
    </button>
  </div>

  <div class="hb__page" aria-live="polite">{pageIndex + 1} / {pageCount}</div>
</footer>

<style>
  /* Bottom-edge floating slot strip. No background bar — the slots are
     standalone boxes laid over whatever's behind them (game world,
     other panels). `--hb-h` is the row reserved in VabEditor's grid;
     the inner content sits along the bottom of that row with a little
     breathing room.

     Responsive scale (pure CSS — no JS resize handler). The bar's
     intrinsic content width (28 + 10 + 104×10 + 10×9 + 10 + 28 = 1206
     strip + 2×24 .hb side padding = 1254px) is the cap; below
     ~1314vw it shrinks linearly, floored at 0.5 so it stays legible.
     The `length / length = number` trick gives clamp a unitless
     middle value so it can drive `transform: scale()` and `calc(*)`. */
  :global(:root) {
    --hb-scale: clamp(0.5, calc((100vw - 60px) / 1254px), 1);
    --hb-h: calc(122px * var(--hb-scale));
  }

  .hb {
    height: var(--hb-h);
    background: transparent;
    border: none;
    box-shadow: none;
    color: var(--text-1);
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    position: relative;
    /* Stack above the part-browser modal (z:50) and its backdrop
       (z:49) so the hotbar stays visible — and crucially, un-blurred
       — while the picker is open. The backdrop's `backdrop-filter:
       blur` only affects pixels rendered BEHIND it, so painting the
       hotbar on top sidesteps the blur entirely. The radial menu's
       shield/dial (z:60/61) still wins, which is what we want — the
       radial replaces all input. */
    z-index: 51;
    /* Pointer events only on the inner strip — the surrounding
       transparent area lets clicks fall through to the game stage. */
    pointer-events: none;
    animation: hb-rise 220ms cubic-bezier(0.2, 0.7, 0.2, 1) both;
  }

  /* The interactive band: chevrons + slot row. The barely-there alpha
     fill is load-bearing — DG's wheel forwarding alpha-gates against
     the rendered CEF pixel, so a fully transparent gap between slots
     would let the wheel fall through to KSP's camera zoom mid-strip.
     2% alpha is invisible to the eye but well above any premul/round
     boundary that could collapse to 0 in the compositor (the earlier
     0.4% value occasionally rounded to alpha byte = 0 and dropped
     wheel events on slot edges / sub-pixel positions).

     Centering: absolute + translateX(-50%) instead of flex + justify-
     center. Flex breaks when the strip's intrinsic width (1206px)
     overflows .hb's content box (≤ 100vw − 48px on narrow viewports) —
     `justify-content: center` flushes overflowing children to the
     start, so the strip shifted leftward on smaller screens. Absolute
     positioning sidesteps the flex layout entirely: the scaled visual
     is always centered on the .hb's horizontal midline, and the
     fixed 12px bottom inset (scaled with --hb-scale to keep the gap
     visually proportional to the strip) anchors it to the bottom. */
  .hb__strip {
    pointer-events: auto;
    background: rgba(255, 255, 255, 0.02);
    display: flex; align-items: flex-end; gap: 10px;
    position: absolute;
    left: 50%;
    bottom: calc(12px * var(--hb-scale, 1));
    /* One transform: scale the visual and pull it back by half its
       (unscaled) width so its centre lines up with .hb's centre.
       Order matters — translate before scale so the scale factor
       doesn't shrink the translation distance. */
    transform: translateX(-50%) scale(var(--hb-scale, 1));
    transform-origin: bottom center;
  }

  .hb__slots {
    display: flex; gap: 10px;
  }

  /* Chevron cycle buttons — narrow vertical boxes flanking the slots.
     Same drop-shadow recipe as the slots so they read as part of the
     same control strip. */
  .hb__cycle {
    pointer-events: auto;
    width: 28px; height: 104px;
    background: rgba(10, 13, 18, 0.42);
    border: 1px solid var(--rule-3);
    color: var(--text-2);
    cursor: pointer; padding: 0;
    display: flex; align-items: center; justify-content: center;
    box-shadow:
      0 1px 0 0 rgba(255, 255, 255, 0.06) inset,
      0 0 0 1px rgba(0, 0, 0, 0.55),
      0 4px 18px -2px rgba(0, 0, 0, 0.75);
  }
  .hb__cycle--prev {
    clip-path: polygon(0 0, 100% 0, 100% 100%, 12px 100%, 0 calc(100% - 12px));
  }
  .hb__cycle--next {
    clip-path: polygon(0 0, 100% 0, 100% calc(100% - 12px), calc(100% - 12px) 100%, 0 100%);
  }
  .hb__cycle:hover {
    border-color: var(--accent);
    color: var(--accent);
    background: rgba(10, 13, 18, 0.62);
    box-shadow:
      0 1px 0 0 rgba(255, 255, 255, 0.10) inset,
      0 0 0 1px rgba(0, 0, 0, 0.55),
      0 4px 22px -2px rgba(0, 0, 0, 0.80),
      0 0 12px -2px var(--accent-dim);
  }
  .hb__cycle svg {
    width: 14px; height: 18px;
    filter: drop-shadow(0 1px 2px rgba(0, 0, 0, 0.8));
  }

  /* Page indicator — small mono-feel tag floating beneath the bar,
     centered. Shadowed so it stays readable against the game world. */
  .hb__page {
    position: absolute;
    left: 50%; bottom: 0;
    transform: translateX(-50%);
    pointer-events: none;
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 11px; font-weight: 600;
    letter-spacing: 0.10em; text-transform: uppercase;
    color: var(--text-2);
    text-shadow:
      0 0 4px rgba(10, 13, 18, 0.95),
      0 1px 2px rgba(10, 13, 18, 0.95);
  }

  .hb__slot {
    pointer-events: auto;
    position: relative;
    width: 104px; height: 104px;
    background: rgba(10, 13, 18, 0.42);
    border: 1px solid var(--rule-3);
    color: var(--text-1);
    font: inherit;
    cursor: pointer;
    display: flex; align-items: center; justify-content: center;
    padding: 0;
    clip-path: polygon(
      0 0, 100% 0,
      100% calc(100% - 12px), calc(100% - 12px) 100%,
      0 100%
    );
    /* Drop-shadow stack — lifts the slot off the variable game-world
       background so the border + interior stay readable over either
       black space or a bright launchpad. The dark halo around the box
       does most of the work; the inset highlight gives the rim a hint
       of depth without needing a heavier border. */
    box-shadow:
      0 1px 0 0 rgba(255, 255, 255, 0.06) inset,
      0 0 0 1px rgba(0, 0, 0, 0.55),
      0 4px 18px -2px rgba(0, 0, 0, 0.75);
  }
  .hb__slot:hover {
    border-color: var(--accent);
    background: rgba(10, 13, 18, 0.62);
    box-shadow:
      0 1px 0 0 rgba(255, 255, 255, 0.10) inset,
      0 0 0 1px rgba(0, 0, 0, 0.55),
      0 4px 22px -2px rgba(0, 0, 0, 0.80),
      0 0 14px -2px var(--accent-dim);
  }
  .hb__slot.hb__slot--filled {
    border-color: var(--rule-3);
  }
  .hb__slot.hb__slot--filled:hover {
    border-color: var(--accent);
  }
  /* Drop-target highlight while a card is being dragged onto this
     slot from the part browser. Warm tint mirrors the SELECT button
     in the picker — same "this is the destination" vocabulary so the
     player reads the slot as an active target, not a stylistic hover.
     Wins over hover/filled because of higher specificity (extra class
     in the selector chain). */
  .hb__slot.hb__slot--drop,
  .hb__slot.hb__slot--drop:hover,
  .hb__slot.hb__slot--filled.hb__slot--drop,
  .hb__slot.hb__slot--filled.hb__slot--drop:hover {
    border-color: var(--warm);
    background: var(--warm-bg-strong);
    box-shadow:
      0 1px 0 0 rgba(255, 255, 255, 0.10) inset,
      0 0 0 1px rgba(0, 0, 0, 0.55),
      0 4px 22px -2px rgba(0, 0, 0, 0.80),
      0 0 16px -2px var(--warm);
  }
  .hb__slot.hb__slot--drop .hb__key,
  .hb__slot.hb__slot--filled.hb__slot--drop .hb__key {
    color: var(--warm);
  }

  /* Number key — top-left, condensed caps. Heavy text shadow so it
     stays legible over any colored background (icon, sky, ground). */
  .hb__key {
    position: absolute; top: 6px; left: 8px;
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 16px; font-weight: 600;
    color: var(--text-2); letter-spacing: 0.02em;
    line-height: 1;
    z-index: 1;
    text-shadow:
      0 0 4px rgba(10, 13, 18, 0.95),
      0 1px 2px rgba(10, 13, 18, 0.95),
      0 0 1px rgba(10, 13, 18, 1);
  }
  .hb__slot:hover .hb__key { color: var(--accent); }

  .hb__icon {
    width: 88px; height: 88px;
    object-fit: contain;
    /* drop-shadow on the icon itself so a transparent-edge PNG still
       reads against the slot's translucent background. */
    filter: drop-shadow(0 1px 2px rgba(0, 0, 0, 0.6));
  }

  /* Pending state — slot has a partName but the catalog hasn't
     arrived yet (cold scene). Show the first few chars so the user
     sees *something* is bound here. Rare in practice (one-shot topic
     fires before user can interact). */
  .hb__pending {
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 14px; font-weight: 600;
    color: var(--text-3); letter-spacing: 0.02em;
    text-shadow: 0 0 4px rgba(10, 13, 18, 0.95);
  }

  /* Empty-slot interior — subtle crosshair scaled up for the bigger
     box. Hidden once an icon lands in the slot. */
  .hb__empty {
    width: 22px; height: 22px;
    background-image:
      linear-gradient(0deg,  transparent calc(50% - 0.5px), var(--rule-3) calc(50% - 0.5px), var(--rule-3) calc(50% + 0.5px), transparent calc(50% + 0.5px)),
      linear-gradient(90deg, transparent calc(50% - 0.5px), var(--rule-3) calc(50% - 0.5px), var(--rule-3) calc(50% + 0.5px), transparent calc(50% + 0.5px));
    opacity: 0.55;
    filter: drop-shadow(0 0 2px rgba(0, 0, 0, 0.85));
  }
  .hb__slot:hover .hb__empty { opacity: 0.85; }

  @keyframes hb-rise {
    from { opacity: 0; transform: translateY(8px); }
    to   { opacity: 1; transform: translateY(0); }
  }
</style>
