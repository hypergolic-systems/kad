<script lang="ts">
  // KAD VAB editor — round 2 (feature tree).
  //
  // Aesthetic carried over from round 1 ("Hangar Console"): charcoal +
  // cyan chrome + warm amber selection. The tree-rendering logic moved
  // into model/{craft,prefabs,tree,mockCrafts}.ts; this file now just
  // mounts the result and adds interactions (select, collapse, kb nav,
  // symmetry-fold toggle, scroll-to-selected).

  import { onMount } from 'svelte';
  import { getKsp } from '@dragonglass/telemetry/svelte';
  import type { PartClass, PartId } from './model/craft';
  import type { Row, StackRow } from './model/tree';
  import { buildTree } from './model/tree';
  import { getPrefab } from './model/prefabs';
  import { mockCraft } from './model/mockCrafts';
  import PartBrowser from './PartBrowser.svelte';
  import Hotbar from './Hotbar.svelte';
  import RadialMenu from './RadialMenu.svelte';
  import CommandPalette from './CommandPalette.svelte';
  import PaletteWorkspace from './palette/PaletteWorkspace.svelte';
  import PartInfoPopover from './palette/PartInfoPopover.svelte';
  import { KadPartCatalogTopic, type KadPartCatalogEntry } from './catalog/topic';
  import { useKadEditorState, KadEditorStateTopic } from './catalog/editorState.svelte';
  import { useKadPartCatalog } from './catalog/use-catalog.svelte';
  import { siblingsOf } from './catalog/siblings';
  import { recordPick, isStarred, starPart, unstarPart } from './palette/state.svelte';

  // DG telemetry client — kept module-scoped so both the hotkey handler
  // and the picker pickup callback share one handle. `getKsp()` must be
  // called during component init for Svelte context to resolve.
  const ksp = getKsp();

  // Temporarily hide the feature-tree window while iterating on the
  // editor camera / zoom polish so the scene reads through clean.
  // Flip to true to bring it back.
  let showFeatureTree = $state(false);
  // Hide the tool rail mockup too — its left-edge positioning fights
  // with the left dock zone of the new Palette workspace. Flip true
  // once the rail is repositioned (or migrated into the palette
  // chrome).
  let showToolRail = $state(false);

  // Top-level UI mode. Two parallel workspaces share the editor scene:
  //   • 'hotbar'  — original 5-page × 10-slot strip + P-key picker.
  //   • 'palette' — Photoshop-style dockable Parts / Favorites / Recent
  //                  palettes. The hotbar is unmounted and 1-0 keys
  //                  become inert; F (over a hovered palette card)
  //                  toggles its star instead.
  type UiMode = 'hotbar' | 'palette';
  let uiMode = $state<UiMode>('hotbar');
  // Palette card currently under the cursor. Captures both the name
  // (for the F-key star shortcut) and the card's bounding rect (for
  // the part-info popover's anchoring). Cleared on pointerleave.
  let hoveredPaletteCard = $state<{ name: string; rect: DOMRect } | null>(null);
  const hoveredPaletteCardName = $derived(hoveredPaletteCard?.name ?? null);

  // Subscriptions used by the T-key sibling-swap flow:
  //   • editorState exposes the currently-held part name (null when
  //     the player isn't dragging anything in st_place) so E only
  //     fires when there's something to swap.
  //   • catalog feeds the sibling resolver — without the catalog, we
  //     can't compute the leaf-bucket cycle / radial options.
  const editorState = useKadEditorState();
  const catalog = useKadPartCatalog();

  // Catalog lookup for the hovered card, used by the part-info popover.
  // Lives after `catalog` so the $derived sees it during initialization.
  const hoveredPartEntry = $derived<KadPartCatalogEntry | null>(
    hoveredPaletteCard
      ? catalog.entries.find((e) => e.name === hoveredPaletteCard!.name) ?? null
      : null,
  );

  // ── selection / collapse / fold state ─────────────────────────────────
  let selectedId = $state<PartId | null>('srb_l');
  let foldSymmetry = $state(true);
  let collapsedIds = $state<Set<string>>(new Set());

  // ── part browser + hotbar state ───────────────────────────────────────
  // Hotbar is paginated: HOTBAR_COUNT pages × SLOTS_PER_HOTBAR slots,
  // with `activeHotbar` indexing the currently-visible page. Slot index
  // 0 within a page is the leftmost ("1" key); index 9 is the rightmost
  // ("0" key). The picker is modal so the active page can't change
  // while assignment is pending — pickerSlotTarget carries just the
  // slot index, and assignment writes to `hotbars[activeHotbar][i]`.
  const HOTBAR_COUNT = 5;
  const SLOTS_PER_HOTBAR = 10;
  let browserOpen = $state(false);
  let pickerSlotTarget = $state<number | null>(null);
  let hotbars = $state<(string | null)[][]>(
    Array.from({ length: HOTBAR_COUNT }, () => Array(SLOTS_PER_HOTBAR).fill(null)),
  );
  let activeHotbar = $state(0);
  const currentSlots = $derived(hotbars[activeHotbar] ?? []);
  // Name of the part card the cursor is currently over inside the
  // picker, or null. Used by the 1-0 hotkey path while the picker is
  // open: pressing a digit binds the hovered card to that hotbar
  // slot without going through the picker's footer button or a drag
  // gesture. Cleared on picker close so a stale value can't leak
  // into the next open.
  let hoveredPickerPart = $state<string | null>(null);

  // Command palette modal. Opens via `/`. Exclusive with the part
  // browser (P) and the T-hold radial — only one keyboard-driven modal
  // is interactive at a time. The palette owns its own input focus and
  // window-level Esc fallback, so VabEditor's global handler just
  // returns early while it's open (mirrors how `browserOpen` gates).
  let paletteOpen = $state(false);

  function openPickerForBrowse(): void {
    pickerSlotTarget = null;
    browserOpen = true;
  }
  function openPickerForSlot(i: number): void {
    pickerSlotTarget = i;
    browserOpen = true;
  }
  function closePicker(): void {
    browserOpen = false;
    pickerSlotTarget = null;
    hoveredPickerPart = null;
  }
  // Write `partName` into slot `i` on the active hotbar page. Used by
  // both the picker assignment flow and the "drop held part on slot"
  // gesture — the latter binds directly without going through the
  // picker. Replaces an existing binding silently; the hotbar is a
  // single-slot view, not an ordered queue.
  function bindSlot(slot: number, partName: string): void {
    const page = activeHotbar;
    hotbars = hotbars.map((h, i) =>
      i === page ? h.map((p, j) => (j === slot ? partName : p)) : h,
    );
  }
  function assignPartToSlot(partName: string): void {
    if (pickerSlotTarget == null) return;
    bindSlot(pickerSlotTarget, partName);
    closePicker();
  }

  // ── drag-from-picker → hotbar slot ────────────────────────────────────
  // The part browser is modal but the hotbar paints on top of it
  // (z-index gate, see Hotbar.svelte), so a single drag gesture can
  // start on a picker card and end on a slot. The picker reports the
  // pointerdown on a card; from there we own move + up tracking at
  // the document level, render a cursor-following ghost, and resolve
  // the slot under the cursor via the pointermove's actual event
  // target (`e.target` — the deepest element the cursor is over),
  // walked up to a `data-hotbar-slot` data attribute on each slot
  // button. Threshold-gated so a plain click still selects (the
  // card's onclick fires normally on a no-move release).
  //
  // Deliberately *not* using `preventDefault` or `setPointerCapture`
  // here — both were tried earlier and broke the gesture in CEF
  // (`setPointerCapture` on a <button> + `preventDefault` on
  // pointerdown stopped pointermove from flowing at all). The
  // simplest possible flow — bare pointerdown → doc listeners →
  // pointerup — has the fewest places to misbehave. `e.target` on
  // the doc-level pointermove handler is whatever the cursor is on,
  // since no capture is set; that's exactly what we want for drop
  // detection.
  const CARD_DRAG_THRESHOLD_PX = 4;
  interface CardDrag {
    part: KadPartCatalogEntry;
    startX: number;
    startY: number;
    x: number;
    y: number;
    active: boolean;
    targetSlot: number | null;
  }
  let cardDrag = $state<CardDrag | null>(null);
  const cardDragTargetSlot = $derived(
    cardDrag?.active ? cardDrag.targetSlot : null,
  );

  function onPartCardPointerDown(part: KadPartCatalogEntry, e: PointerEvent): void {
    cardDrag = {
      part,
      startX: e.clientX,
      startY: e.clientY,
      x: e.clientX,
      y: e.clientY,
      active: false,
      targetSlot: null,
    };
    document.addEventListener('pointermove', onCardPointerMove);
    document.addEventListener('pointerup', onCardPointerUp);
    document.addEventListener('pointercancel', onCardPointerUp);
  }
  function onCardPointerMove(e: PointerEvent): void {
    if (cardDrag == null) return;
    const dx = e.clientX - cardDrag.startX;
    const dy = e.clientY - cardDrag.startY;
    if (!cardDrag.active) {
      if (dx * dx + dy * dy < CARD_DRAG_THRESHOLD_PX * CARD_DRAG_THRESHOLD_PX) return;
      cardDrag.active = true;
    }
    cardDrag.x = e.clientX;
    cardDrag.y = e.clientY;
    // No pointer capture set, so `e.target` on the doc-level
    // pointermove is the actual element under the cursor (not the
    // source button). Walk up its ancestor chain to find the slot
    // marker — when the cursor is genuinely on a slot, that walk
    // reaches the button with `data-hotbar-slot`. Anywhere else
    // (picker chrome, modal body, game scene) the walk returns null
    // and the drop cancels on pointerup.
    const target = e.target as Element | null;
    const slotEl = target?.closest('[data-hotbar-slot]') ?? null;
    cardDrag.targetSlot = slotEl
      ? Number(slotEl.getAttribute('data-hotbar-slot'))
      : null;
  }
  function onCardPointerUp(_e: PointerEvent): void {
    document.removeEventListener('pointermove', onCardPointerMove);
    document.removeEventListener('pointerup', onCardPointerUp);
    document.removeEventListener('pointercancel', onCardPointerUp);
    const drag = cardDrag;
    cardDrag = null;
    if (drag && drag.active && drag.targetSlot != null) {
      bindSlot(drag.targetSlot, drag.part.name);
    }
  }
  // Central pick choke point. Every path that hands a part to the
  // player — picker, hotbar click, hotbar digit key, command palette,
  // palette-mode card click — funnels through here so the server-bound
  // op call lives in one place. Recent-tracking lives elsewhere (a
  // $effect on heldPart) so it counts placements, not picks.
  function dispatchPick(partName: string): void {
    ksp.send(KadPartCatalogTopic, 'pickPart', partName);
  }
  function dispatchSwap(partName: string): void {
    ksp.send(KadPartCatalogTopic, 'swapHeldPart', partName);
  }
  // Browse-mode pickup. Close the picker before dispatching the op so
  // any tick-after-event work the server kicks off (heldPart update,
  // editor FSM transition) sees the UI already in its post-close state.
  // Server silently no-ops if PartLoader doesn't know the name.
  function pickPart(partName: string): void {
    closePicker();
    dispatchPick(partName);
  }
  // Hotkey → slot index. Key '1' → 0, '9' → 8, '0' → 9. Returns null
  // for any non-digit so the caller can fall through to other keys.
  function digitKeyToSlot(key: string): number | null {
    if (key.length !== 1) return null;
    const code = key.charCodeAt(0);
    if (code >= 0x31 && code <= 0x39) return code - 0x31; // '1'..'9'
    if (code === 0x30) return 9;                          // '0'
    return null;
  }

  // ── T-key sibling swap (tap-cycle + hold-radial) ─────────────────────
  // Two gestures share the T key:
  //   • TAP   — fires on keyup before the hold timer expires; cycles
  //             to the next sibling in the leaf bucket.
  //   • HOLD  — when the timer expires (HOLD_THRESHOLD_MS) the radial
  //             menu opens at the cursor; release commits whatever
  //             segment the cursor angle points at.
  // DG forwards `keydown`/`keyup` for letter keys per the Hud patch,
  // so we get clean press/release pairs without auto-repeat noise.
  const HOLD_THRESHOLD_MS = 150;
  let eHoldTimer: ReturnType<typeof setTimeout> | null = null;
  let radialOpen = $state(false);
  let radialCursor = $state({ x: 0, y: 0 });
  let radialOptions = $state<readonly KadPartCatalogEntry[]>([]);
  let radialHighlightedName = $state<string | null>(null);

  // Cursor tracking: held in module scope so the moment E goes down
  // we know where to anchor the radial. Single mousemove listener,
  // cheap enough not to gate behind state changes.
  let lastMouseX = 0;
  let lastMouseY = 0;

  function closeRadial(): void {
    radialOpen = false;
    radialOptions = [];
    radialHighlightedName = null;
    // Pair with the open-side warpCursorToCenter — return the OS
    // cursor to where the player had it before T-hold opened the
    // dial, so a tap-or-cancel doesn't strand them in the middle of
    // the screen. Server-side this is a no-op if no warp happened
    // (e.g. a tap that never made it to the hold timer).
    ksp.send(KadEditorStateTopic, 'restoreCursorPosition');
  }
  // Click-on-tile path. Identical commit behaviour to the E-release
  // path but lets the user mouse-click a segment if they prefer.
  function onRadialCommit(name: string): void {
    const held = editorState.heldPart;
    if (held && name && name !== held) {
      dispatchSwap(name);
    }
    closeRadial();
  }

  function onTKeyDown(): void {
    const heldPart = editorState.heldPart;
    if (heldPart == null) return;     // nothing in hand → T is meaningless
    if (radialOpen) return;           // already in hold gesture
    if (eHoldTimer != null) return;   // already pressed (auto-repeat guard)
    eHoldTimer = setTimeout(() => {
      eHoldTimer = null;
      const heldNow = editorState.heldPart;
      if (heldNow == null) return;
      const siblings = siblingsOf(catalog.entries, heldNow);
      // <2 siblings means the held part is the only one in its leaf
      // bucket — nothing meaningful to swap to. Skip opening rather
      // than showing a one-tile radial.
      if (siblings.length < 2) return;
      radialOptions = siblings;
      // Dial centres on the viewport, not the cursor — radialCursor
      // here is just the viewport midpoint, used as the polar-math
      // anchor inside RadialMenu. Pair this with a server-side cursor
      // warp so the player's pointer starts exactly at the dial's
      // origin instead of wherever T was pressed.
      radialCursor = {
        x: window.innerWidth / 2,
        y: window.innerHeight / 2,
      };
      radialOpen = true;
      ksp.send(KadEditorStateTopic, 'warpCursorToCenter');
    }, HOLD_THRESHOLD_MS);
  }
  function onTKeyUp(): void {
    if (eHoldTimer != null) {
      // Released before the hold timer → tap. Cycle to the next
      // sibling in title-sorted order, wrapping at the end.
      clearTimeout(eHoldTimer);
      eHoldTimer = null;
      const heldPart = editorState.heldPart;
      if (heldPart == null) return;
      const siblings = siblingsOf(catalog.entries, heldPart);
      if (siblings.length < 2) return;
      const idx = siblings.findIndex((s) => s.name === heldPart);
      const next = siblings[((idx >= 0 ? idx : -1) + 1) % siblings.length];
      dispatchSwap(next.name);
      return;
    }
    if (radialOpen) {
      // Released while the radial was up → commit highlighted segment.
      // If the cursor is still in the dead-zone (highlightedName is
      // null), keep the held part — a "release without selecting" is
      // a cancel, not a no-op swap.
      const target = radialHighlightedName;
      const held = editorState.heldPart;
      if (target && held && target !== held) {
        dispatchSwap(target);
      }
      closeRadial();
    }
  }
  function cycleHotbar(delta: number): void {
    activeHotbar = (activeHotbar + delta + HOTBAR_COUNT) % HOTBAR_COUNT;
  }
  // Click priority on a hotbar slot:
  //   1. If the player is currently holding a part, the click captures
  //      that part's name into the slot and drops the held instance.
  //      This is the "drag onto the hotbar" gesture — single-click
  //      because DG doesn't carry HTML5 drag-and-drop through CEF,
  //      so a release-style drop has to be modelled as a separate
  //      click after pickup.
  //   2. Otherwise, if the slot is filled, single-click spawns that
  //      part into the player's hand (same surface as the digit
  //      hotkeys).
  //   3. Otherwise (empty slot, nothing held), open the picker so the
  //      player can choose what to bind.
  // Double-click always opens the picker for re-assignment, regardless
  // of slot state — shift-click would be more natural, but DG doesn't
  // forward KeyboardEvent modifier flags on mouse events through CEF.
  function onHotbarSlotClick(i: number, _e: MouseEvent): void {
    const heldPart = editorState.heldPart;
    if (heldPart != null) {
      bindSlot(i, heldPart);
      ksp.send(KadPartCatalogTopic, 'dropHeldPart');
      return;
    }
    const partName = currentSlots[i];
    if (partName == null) {
      openPickerForSlot(i);
      return;
    }
    dispatchPick(partName);
  }
  function onHotbarSlotDoubleClick(i: number, _e: MouseEvent): void {
    openPickerForSlot(i);
  }
  function hotbarLabel(i: number | null): string | undefined {
    if (i == null) return undefined;
    const key = i === 9 ? '0' : String(i + 1);
    return `HB${activeHotbar + 1} · Slot ${key}`;
  }

  const craft = $derived(mockCraft);
  const rows = $derived(buildTree(craft, getPrefab, { foldSymmetry }));
  const visibleRows = $derived(
    rows.filter((r) => r.collapseChain.every((id) => !collapsedIds.has(id))),
  );
  const selectableRowIds = $derived(
    visibleRows
      .filter((r): r is StackRow => r.kind === 'stack-member')
      .map((r) => r.part.id),
  );
  // ── totals (computed off the model, not the rendered rows) ────────────
  const totalParts = $derived(Object.keys(craft.parts).length);
  const totalMass = $derived(
    Object.values(craft.parts).reduce(
      (s, p) => s + getPrefab(p.typeId).mass,
      0,
    ),
  );

  // ── Recent tracking: count placements, not picks ──────────────────────
  // The server-side topic only emits `heldPart`; it doesn't emit a
  // distinct "placed X" event. We detect placement by watching the
  // held-part transition non-null → null: the player either attached
  // the part to the craft or hit Esc to cancel. Treat both as a
  // placement intent — false positives from Esc-cancel are rare and
  // benign (the recent palette catches one extra entry per cancel).
  // Importantly, when the user re-picks while holding (server drops A
  // then picks B in the same frame), the topic emits heldPart=B
  // directly with no null in between, so the A→B transition is NOT
  // counted as a placement of A.
  let prevHeldPart: string | null = null;
  $effect(() => {
    const cur = editorState.heldPart;
    if (prevHeldPart != null && cur == null) {
      recordPick(prevHeldPart);
    }
    prevHeldPart = cur;
  });

  // ── live UTC clock for the header ─────────────────────────────────────
  let now = $state(new Date());
  $effect(() => {
    const t = setInterval(() => { now = new Date(); }, 1000);
    return () => clearInterval(t);
  });
  function fmtClock(d: Date): string {
    return d.toISOString().substring(11, 19);
  }

  // ── collapse helpers ──────────────────────────────────────────────────
  function toggleCollapse(id: string): void {
    const next = new Set(collapsedIds);
    if (next.has(id)) next.delete(id);
    else next.add(id);
    collapsedIds = next;
  }
  function isCollapsed(id: string): boolean {
    return collapsedIds.has(id);
  }

  // ── keyboard navigation ───────────────────────────────────────────────
  function onTreeKeyDown(e: KeyboardEvent): void {
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault();
      const ids = selectableRowIds;
      if (ids.length === 0) return;
      const dir = e.key === 'ArrowDown' ? 1 : -1;
      const curIdx = selectedId ? ids.indexOf(selectedId) : -1;
      const nextIdx = curIdx < 0
        ? (dir > 0 ? 0 : ids.length - 1)
        : Math.max(0, Math.min(ids.length - 1, curIdx + dir));
      selectedId = ids[nextIdx] ?? null;
    }
  }

  // ── scroll-to-selected ────────────────────────────────────────────────
  let treeListEl = $state<HTMLOListElement | null>(null);
  $effect(() => {
    if (!selectedId || !treeListEl) return;
    const el = treeListEl.querySelector<HTMLElement>(
      `[data-part-id="${CSS.escape(selectedId)}"]`,
    );
    el?.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
  });

  // Focus the tree list on mount so kb nav works without an extra click.
  // Wire global hotkeys (P = open browser, 1-9/0 = hotbar pickup,
  // T = sibling swap with tap-cycle / hold-radial) via keydown+keyup.
  //
  // We use `keydown`/`keyup` rather than `keypress` because the DG
  // host now forwards both for letter keys (see Hud's
  // SampleAndForwardKeyboard — every VK-mapped KeyCode is walked,
  // not just the navigation/editing list). Unity's GetKeyDown fires
  // exactly once per physical press with no auto-repeat, so we get
  // clean tap/hold pairs without the "press fires 30Hz when held"
  // problem CHAR auto-repeat introduces.
  //
  // Also tracks the cursor position globally — the E-hold flow needs
  // a viewport-coord anchor for the radial without first asking the
  // user to mousemove inside it.
  onMount(() => {
    treeListEl?.focus({ preventScroll: true });

    function isEditable(target: EventTarget | null): boolean {
      if (!(target instanceof HTMLElement)) return false;
      const t = target.tagName;
      if (t === 'INPUT' || t === 'TEXTAREA' || t === 'SELECT') return true;
      return target.isContentEditable;
    }
    function onMouseMove(e: MouseEvent): void {
      lastMouseX = e.clientX;
      lastMouseY = e.clientY;
    }
    function onGlobalKeyDown(e: KeyboardEvent): void {
      // Picker-open hotkeys. While the part browser is modal, 1-0
      // binds the hovered card to that hotbar slot — a keyboard
      // shortcut for the drag-from-picker gesture. The editable-
      // target gate is load-bearing: the picker's search input
      // autofocuses on open, and we want digits typed there to
      // reach the search field untouched. The bind only fires when
      // focus has explicitly left the input (clicked elsewhere) AND
      // a card is hovered — "explicit hover-with-no-focus" gesture.
      // All other globals stay dormant — the picker owns Esc, etc.
      if (browserOpen) {
        if (e.ctrlKey || e.metaKey || e.altKey) return;
        if (isEditable(e.target)) return;
        const slot = digitKeyToSlot(e.key);
        if (slot !== null && hoveredPickerPart != null) {
          e.preventDefault();
          bindSlot(slot, hoveredPickerPart);
        }
        return;
      }
      // The command palette owns the keyboard while open: its input
      // handles arrows / Enter / digits, and a window-level Esc
      // fallback covers the focus-drift case. Returning here keeps
      // VabEditor's globals (P, T, 1-0) dormant so a focus-drifted
      // press can't fire a second modal on top of the palette.
      if (paletteOpen) return;
      if (e.ctrlKey || e.metaKey || e.altKey) return;
      if (isEditable(e.target)) return;

      // Esc cancels the radial without committing.
      if (e.key === 'Escape' && radialOpen) {
        e.preventDefault();
        closeRadial();
        return;
      }

      // Command palette (/). Exclusive with the part browser and the
      // T-hold radial — only one keyboard modal up at a time.
      if (e.key === '/') {
        e.preventDefault();
        if (!browserOpen && !radialOpen) paletteOpen = true;
        return;
      }

      // Part Browser hotkey (P).
      if (e.key === 'p' || e.key === 'P') {
        e.preventDefault();
        openPickerForBrowse();
        return;
      }

      // Sibling swap (E). Tap = cycle, hold = open radial. Cursor
      // anchor for hold is captured here, on keydown.
      if (e.key === 't' || e.key === 'T') {
        e.preventDefault();
        onTKeyDown();
        return;
      }

      // F — Palette-mode star toggle on the currently-hovered card.
      // Mirrors how 1-0 binds the hovered card in the picker. With no
      // card under the cursor, silently no-op (same as a digit press
      // over no hover). Gated to palette mode; in hotbar mode F is
      // free to mean something else later.
      if ((e.key === 'f' || e.key === 'F') && uiMode === 'palette') {
        if (hoveredPaletteCardName != null) {
          e.preventDefault();
          const name = hoveredPaletteCardName;
          if (isStarred(name)) unstarPart(name);
          else starPart(name);
        }
        return;
      }

      // Hotbar pickup (1-9, 0). Gated to hotbar mode — in palette mode
      // there are no slots so the digits are inert. Empty slots no-op
      // silently — pressing a digit reaches for "the part bound there";
      // with nothing bound, nothing to spawn.
      if (uiMode === 'hotbar') {
        const slotIdx = digitKeyToSlot(e.key);
        if (slotIdx !== null) {
          e.preventDefault();
          const partName = currentSlots[slotIdx];
          if (partName) dispatchPick(partName);
          return;
        }
      }
    }
    function onGlobalKeyUp(e: KeyboardEvent): void {
      // Only E has a meaningful release behaviour (commit / cycle).
      // Don't short-circuit on browserOpen — if the modal happens to
      // open mid-press for any reason, we still want to release the
      // gesture cleanly to avoid a stuck timer.
      if (e.key === 't' || e.key === 'T') {
        e.preventDefault();
        onTKeyUp();
      }
    }
    window.addEventListener('mousemove', onMouseMove);
    window.addEventListener('keydown', onGlobalKeyDown);
    window.addEventListener('keyup', onGlobalKeyUp);
    return () => {
      window.removeEventListener('mousemove', onMouseMove);
      window.removeEventListener('keydown', onGlobalKeyDown);
      window.removeEventListener('keyup', onGlobalKeyUp);
    };
  });

  // ── part-class schematic glyphs (1px stroke, 14px viewbox) ────────────
  function glyph(cls: PartClass): string {
    switch (cls) {
      case 'pod':
        return `<svg viewBox="0 0 14 14" fill="none" stroke="currentColor" stroke-width="1" stroke-linejoin="round"><path d="M3 5 Q3 1.5 7 1.5 Q11 1.5 11 5 L11 11.5 L3 11.5 Z"/><line x1="3" y1="7.5" x2="11" y2="7.5"/></svg>`;
      case 'tank':
        return `<svg viewBox="0 0 14 14" fill="none" stroke="currentColor" stroke-width="1"><rect x="3" y="1.5" width="8" height="11"/><line x1="3" y1="5" x2="11" y2="5"/><line x1="3" y1="9.5" x2="11" y2="9.5"/></svg>`;
      case 'engine':
        return `<svg viewBox="0 0 14 14" fill="none" stroke="currentColor" stroke-width="1" stroke-linejoin="round"><path d="M4.5 2 L9.5 2 L11.5 11 L2.5 11 Z"/><line x1="2.5" y1="12.5" x2="11.5" y2="12.5"/></svg>`;
      case 'srb':
        return `<svg viewBox="0 0 14 14" fill="none" stroke="currentColor" stroke-width="1" stroke-linejoin="round"><rect x="4" y="1.5" width="6" height="9"/><path d="M4 10.5 L7 13 L10 10.5 Z"/></svg>`;
      case 'decoupler':
        return `<svg viewBox="0 0 14 14" fill="none" stroke="currentColor" stroke-width="1"><rect x="1.5" y="6" width="11" height="2.5"/><line x1="4.5" y1="3" x2="4.5" y2="6"/><line x1="9.5" y1="3" x2="9.5" y2="6"/></svg>`;
      case 'adapter':
        return `<svg viewBox="0 0 14 14" fill="none" stroke="currentColor" stroke-width="1" stroke-linejoin="round"><path d="M5 1.5 L9 1.5 L11 12.5 L3 12.5 Z"/></svg>`;
      case 'nose':
        return `<svg viewBox="0 0 14 14" fill="none" stroke="currentColor" stroke-width="1" stroke-linejoin="round"><path d="M7 1.5 L11 12.5 L3 12.5 Z"/></svg>`;
      case 'sci':
        return `<svg viewBox="0 0 14 14" fill="none" stroke="currentColor" stroke-width="1"><circle cx="7" cy="7" r="3.5"/><line x1="7" y1="1.5" x2="7" y2="3.5"/><line x1="7" y1="10.5" x2="7" y2="12.5"/><line x1="1.5" y1="7" x2="3.5" y2="7"/><line x1="10.5" y1="7" x2="12.5" y2="7"/></svg>`;
      case 'dock':
        return `<svg viewBox="0 0 14 14" fill="none" stroke="currentColor" stroke-width="1"><circle cx="7" cy="7" r="5"/><circle cx="7" cy="7" r="2"/></svg>`;
      case 'misc':
        return `<svg viewBox="0 0 14 14" fill="none" stroke="currentColor" stroke-width="1" stroke-linejoin="round"><path d="M7 1.5 L12.5 7 L7 12.5 L1.5 7 Z"/></svg>`;
    }
  }

  // ── tool rail icons (unchanged from round 1) ──────────────────────────
  interface Tool { id: string; label: string; icon: string; active?: boolean; }
  const tools: Tool[] = [
    { id: 'catalog',  label: 'Part Catalog',  icon: `<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1"><rect x="2" y="2" width="5" height="5"/><rect x="9" y="2" width="5" height="5"/><rect x="2" y="9" width="5" height="5"/><rect x="9" y="9" width="5" height="5"/></svg>` },
    { id: 'select',   label: 'Select',         icon: `<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1" stroke-linejoin="round"><path d="M3 2 L3 12 L6 9 L8 14 L10 13 L8 8 L13 8 Z"/></svg>`, active: true },
    { id: 'move',     label: 'Translate',      icon: `<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1" stroke-linecap="round"><line x1="8" y1="2" x2="8" y2="14"/><line x1="2" y1="8" x2="14" y2="8"/><polyline points="5,5 8,2 11,5"/><polyline points="5,11 8,14 11,11"/><polyline points="5,5 2,8 5,11"/><polyline points="11,5 14,8 11,11"/></svg>` },
    { id: 'rotate',   label: 'Rotate',         icon: `<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1" stroke-linecap="round"><path d="M13 8 A5 5 0 1 1 8 3"/><polyline points="8,1 10,3 8,5"/></svg>` },
    { id: 'symmetry', label: 'Symmetry',       icon: `<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1" stroke-linecap="round"><line x1="8" y1="2" x2="8" y2="14" stroke-dasharray="1 2"/><path d="M3 5 L6 8 L3 11 Z" fill="currentColor"/><path d="M13 5 L10 8 L13 11 Z" fill="currentColor"/></svg>` },
    { id: 'snap',     label: 'Snap',           icon: `<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1"><line x1="2" y1="8" x2="14" y2="8"/><line x1="8" y1="2" x2="8" y2="14"/><circle cx="8" cy="8" r="2"/></svg>` },
    { id: 'measure',  label: 'Measure',        icon: `<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1" stroke-linejoin="round"><path d="M2 12 L12 2 L14 4 L4 14 Z"/><line x1="5" y1="5" x2="6" y2="6"/><line x1="7" y1="3" x2="8" y2="4"/><line x1="9" y1="5" x2="10" y2="6"/><line x1="11" y1="7" x2="12" y2="8"/></svg>` },
    { id: 'undo',     label: 'Undo',           icon: `<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1" stroke-linecap="round"><path d="M4 8 A4 4 0 0 1 12 8 A4 4 0 0 1 8 12"/><polyline points="6,5 4,8 7,9"/></svg>` },
    { id: 'redo',     label: 'Redo',           icon: `<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1" stroke-linecap="round"><path d="M12 8 A4 4 0 0 0 4 8 A4 4 0 0 0 8 12"/><polyline points="10,5 12,8 9,9"/></svg>` },
    { id: 'settings', label: 'Settings',       icon: `<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1"><circle cx="8" cy="8" r="2.2"/><circle cx="8" cy="8" r="5.5" stroke-dasharray="1.8 1.4"/></svg>` },
  ];

  // Depth → number of structural columns rendered before the chip.
  // Each column is 18px wide. The k-th column (0-indexed) draws the
  // depth-k chip's spine continuation. For a depth-N row:
  //   columns 0..N-2 are always continuation rails (ancestor spines)
  //   column N-1 is either an elbow (if row.branchEntry) or a
  //                  continuation rail (the branch's own spine).
  function railColCount(depth: number): number {
    return depth;
  }

  // Stable {#each} key per row across re-builds.
  function rowKey(r: Row): string {
    if (r.kind === 'stack-member') return `part:${r.part.id}`;
    return r.id;
  }
</script>

<div class="kad" class:kad--palette={uiMode === 'palette'}>
  <!-- ── TOP BAR (carried over) ──────────────────────────────────── -->
  <header class="bar bar--top">
    <div class="brand">
      <svg class="brand__mark" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.2" stroke-linejoin="round">
        <rect x="2" y="2" width="12" height="12"/>
        <line x1="2" y1="8" x2="14" y2="8"/>
        <line x1="8" y1="2" x2="8" y2="14"/>
        <circle cx="8" cy="8" r="2.5" fill="currentColor" stroke="none"/>
      </svg>
      <span class="brand__name">KAD</span>
      <span class="brand__sub">VAB Assembly Designer</span>
    </div>

    <nav class="crumbs" aria-label="Document path">
      <span>untitled.kad</span>
      <span class="crumbs__sep">›</span>
      <span>sheet · 01</span>
      <span class="crumbs__sep">›</span>
      <span class="crumbs__cur">{craft.name}</span>
      <span class="crumbs__lock" title="Document is auto-saved">◉ live</span>
    </nav>

    <div class="metrics">
      <span class="mode-toggle" role="group" aria-label="UI mode">
        <button
          type="button"
          class="mode-toggle__seg"
          class:mode-toggle__seg--on={uiMode === 'hotbar'}
          aria-pressed={uiMode === 'hotbar'}
          onclick={() => (uiMode = 'hotbar')}
        >HOTBAR</button>
        <button
          type="button"
          class="mode-toggle__seg"
          class:mode-toggle__seg--on={uiMode === 'palette'}
          aria-pressed={uiMode === 'palette'}
          onclick={() => (uiMode = 'palette')}
        >PALETTE</button>
      </span>
      <span class="metric"><em>SCENE</em><strong>EDITOR / VAB</strong></span>
      <span class="metric"><em>SCALE</em><strong>×5.000</strong></span>
      <span class="metric metric--clock"><em>UTC</em><strong>{fmtClock(now)}</strong></span>
    </div>
  </header>

  <!-- ── MIDDLE (transparent; floats live here) ─────────────────── -->
  <div class="stage">
    {#if uiMode === 'palette'}
      <PaletteWorkspace
        entries={catalog.entries}
        onPick={dispatchPick}
        onHoverChange={(name, rect) => {
          hoveredPaletteCard = name != null && rect != null ? { name, rect } : null;
        }}
      />
    {/if}

    <div class="datum" aria-hidden="true">
      <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="0.8">
        <circle cx="12" cy="12" r="9"/>
        <line x1="12" y1="0" x2="12" y2="24" stroke-dasharray="1 2"/>
        <line x1="0" y1="12" x2="24" y2="12" stroke-dasharray="1 2"/>
        <circle cx="12" cy="12" r="1.2" fill="currentColor" stroke="none"/>
      </svg>
      <div class="datum__lbl">
        <span>ORIGIN · craft local</span>
        <span class="datum__nums">0.000  0.000  0.000</span>
      </div>
    </div>

    <!-- ── FEATURE TREE ────────────────────────────────────────── -->
    <!-- Temporarily hidden while iterating on the editor camera /
         zoom polish so the scene reads through clean. Flip
         `showFeatureTree` at the top of <script> to bring it back.
         A `$state(false)` gate rather than literal `{#if false}` so
         svelte-check still narrows the discriminated-union types
         inside the section (Row vs StackRow vs GroupHeaderRow). -->
    {#if showFeatureTree}
    <section class="win win--tree" aria-label="Feature tree">
      <header class="win__title" data-dock="left">
        <span class="win__grip" aria-hidden="true">
          <span></span><span></span><span></span><span></span>
        </span>
        <span class="win__name">
          <span class="win__name-tag">F-01</span>
          <span class="win__name-text">FEATURE TREE</span>
        </span>
        <span class="win__chips">
          <button type="button" class="win__dock win__dock--on" aria-label="Dock left">
            <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1"><rect x="0.5" y="0.5" width="9" height="9"/><rect x="0.5" y="0.5" width="3" height="9" fill="currentColor"/></svg>
          </button>
          <button type="button" class="win__dock" aria-label="Float">
            <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1"><rect x="0.5" y="0.5" width="9" height="9"/></svg>
          </button>
          <button type="button" class="win__dock" aria-label="Dock right">
            <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1"><rect x="0.5" y="0.5" width="9" height="9"/><rect x="6.5" y="0.5" width="3" height="9" fill="currentColor"/></svg>
          </button>
          <span class="win__sep"></span>
          <button type="button" class="win__btn" aria-label="Collapse">
            <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1.2" stroke-linecap="round"><polyline points="2,6.5 5,3.5 8,6.5"/></svg>
          </button>
          <button type="button" class="win__btn" aria-label="Close">
            <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1.2" stroke-linecap="round"><line x1="2.5" y1="2.5" x2="7.5" y2="7.5"/><line x1="7.5" y1="2.5" x2="2.5" y2="7.5"/></svg>
          </button>
        </span>
      </header>

      <div class="win__meta">
        <span>{totalParts} parts</span>
        <span class="win__meta-dot">·</span>
        <span>{totalMass.toFixed(2)} t</span>
        <span class="win__meta-dot">·</span>
        <button
          type="button"
          class="win__meta-toggle"
          class:win__meta-toggle--on={foldSymmetry}
          onclick={() => (foldSymmetry = !foldSymmetry)}
          title="Fold symmetry counterparts into one row"
        >fold sym</button>
      </div>

      <!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
      <ol
        class="rows"
        role="tree"
        tabindex="0"
        bind:this={treeListEl}
        onkeydown={onTreeKeyDown}
      >
        {#each visibleRows as row, i (rowKey(row))}
          {@const rowSelected = row.kind === 'stack-member' && row.part.id === selectedId}
          {@const isInStack = row.kind === 'stack-member' && row.stackLen >= 2}
          {@const hasBranchEntry = row.branchEntry !== null}
          {@const isLastBranch = row.branchEntry?.isLastBranch ?? false}
          <li
            class="row"
            class:row--selected={rowSelected}
            class:row--in-stack={isInStack}
            class:row--stack-head={row.kind === 'stack-member' && row.isStackHead}
            class:row--stack-tail={row.kind === 'stack-member' && row.isStackTail}
            class:row--group-header={row.kind === 'group-header'}
            style="--row-i: {i};"
            role="treeitem"
            aria-selected={rowSelected}
            data-part-id={row.kind === 'stack-member' ? row.part.id : undefined}
          >
            <!--
              Structural columns to the left of the chip. For a depth-N
              row, N columns total — each 18px, vertical at left:0.
              Columns 0..N-2 are ancestor continuation rails. Column
              N-1 is either the branch elbow (if branchEntry) or this
              branch's continuation rail.
            -->
            <span class="row__rail">
              {#each { length: Math.max(0, railColCount(row.depth) - 1) } as _, j (j)}
                <span class="rail-col rail-col--cont" aria-hidden="true"></span>
              {/each}
              {#if row.depth > 0}
                {#if hasBranchEntry}
                  <span
                    class="elbow"
                    class:elbow--last={isLastBranch}
                    title={row.branchEntry?.attachLabel}
                    aria-hidden="true"
                  >
                    <span class="elbow__horiz"></span>
                  </span>
                {:else}
                  <span class="rail-col rail-col--cont" aria-hidden="true"></span>
                {/if}
              {/if}
            </span>

            {#if row.kind === 'stack-member'}
              <button
                type="button"
                class="chip"
                onclick={() => (selectedId = row.part.id)}
              >
                <span class="chip__glyph" aria-hidden="true">{@html glyph(row.prefab.cls)}</span>
                <span class="chip__name">{row.prefab.displayName}</span>
                {#if row.groupBadge}
                  <span
                    class="chip__sym"
                    title="Symmetric group anchored here"
                  >{row.groupBadge.method} ×{row.groupBadge.count}</span>
                {:else if row.linked}
                  <span class="chip__link" title="Anchor: this part attaches to the outer world">link</span>
                {/if}
                <span class="chip__cls">{row.prefab.cls}</span>
                <span class="chip__id">{row.part.typeId}</span>
              </button>

            {:else if row.kind === 'group-header'}
              <button
                type="button"
                class="group"
                class:group--collapsed={isCollapsed(row.id)}
                onclick={() => toggleCollapse(row.id)}
                title={isCollapsed(row.id) ? 'Expand symmetry group' : 'Collapse symmetry group'}
              >
                <span class="group__chev" aria-hidden="true">
                  {#if isCollapsed(row.id)}▸{:else}▾{/if}
                </span>
                <span class="group__method">{row.method}</span>
                <span class="group__mult">×{row.count}</span>
                {#if isCollapsed(row.id)}
                  <span class="group__summary">+{row.childPartCount} part{row.childPartCount === 1 ? '' : 's'}</span>
                {/if}
              </button>
            {/if}
          </li>
        {/each}
      </ol>

      <footer class="win__foot">
        <span>↑↓ navigate</span>
        <span class="win__foot-dot">·</span>
        <span>click to select</span>
      </footer>
    </section>
    {/if}

    <!-- ── TOOL RAIL ─────────────────────────────────────────── -->
    <!-- Tool-rail mockup is hidden while the Palette workspace
         iterates — the rail's left-edge positioning conflicts with
         the left dock zone. Flip `showToolRail` to bring it back.
         The `tools` icon set and styles below stay for that revival. -->
    {#if showToolRail}
    <aside class="rail" aria-label="Tools">
      {#each tools as tool (tool.id)}
        <button
          type="button"
          class="rail__btn"
          class:rail__btn--on={tool.active}
          aria-label={tool.label}
          onclick={tool.id === 'catalog' ? openPickerForBrowse : undefined}
        >
          <span class="rail__icon" aria-hidden="true">{@html tool.icon}</span>
          <span class="rail__lbl">{tool.label}</span>
        </button>
        {#if tool.id === 'select' || tool.id === 'symmetry' || tool.id === 'redo'}
          <span class="rail__divider" aria-hidden="true"></span>
        {/if}
      {/each}
    </aside>
    {/if}

    <!-- ── PART BROWSER ──────────────────────────────────────── -->
    <PartBrowser
      open={browserOpen}
      onClose={closePicker}
      onSelect={pickerSlotTarget != null ? assignPartToSlot : undefined}
      onPick={pickerSlotTarget == null ? pickPart : undefined}
      assignLabel={hotbarLabel(pickerSlotTarget)}
      onCardPointerDown={onPartCardPointerDown}
      onHoverPart={(name) => { hoveredPickerPart = name; }}
    />

    <!-- ── E-HOLD RADIAL ─────────────────────────────────────── -->
    <!-- Anchored at cursor when the player holds E with a part in
         hand. Click-on-tile and E-release both commit through
         swapHeldPart; bind exposes the live highlight so the
         release path can read it without re-running angle math. -->
    <RadialMenu
      open={radialOpen}
      cursorX={radialCursor.x}
      cursorY={radialCursor.y}
      options={radialOptions}
      currentName={editorState.heldPart ?? ''}
      onCommit={onRadialCommit}
      onCancel={closeRadial}
      bind:highlightedName={radialHighlightedName}
    />

    <!-- ── COMMAND PALETTE ───────────────────────────────────── -->
    <!-- Center-screen quick-search. Opens with `/`. Enter picks the
         part into hand; 1-0 binds to that hotbar slot. The palette
         closes itself before invoking the callback, so the editor sees
         an already-dismissed palette by the time pickPart/bindSlot
         runs. -->
    <CommandPalette
      open={paletteOpen}
      onClose={() => (paletteOpen = false)}
      onPick={pickPart}
      onBindSlot={bindSlot}
    />
  </div>

  <!-- ── HOTBAR ──────────────────────────────────────────────── -->
  <!-- Hotbar-mode only. In palette mode the bottom grid row collapses
       to 0 (see .kad--palette below) and the Hotbar is unmounted so
       its slots can't be reached by stray pointermoves under the
       palette workspace. -->
  {#if uiMode === 'hotbar'}
    <Hotbar
      slots={currentSlots}
      onSlotClick={onHotbarSlotClick}
      onSlotDoubleClick={onHotbarSlotDoubleClick}
      onPrev={() => cycleHotbar(-1)}
      onNext={() => cycleHotbar(1)}
      pageIndex={activeHotbar}
      pageCount={HOTBAR_COUNT}
      dragTargetSlot={cardDragTargetSlot}
    />
  {/if}

  <!-- ── PART INFO POPOVER ───────────────────────────────────
       Shows a flyout with the hovered palette card's metadata. In
       palette mode only — the existing PartBrowser already has its
       own inspector pane. Hover state is owned here so the popover
       can render outside the palette workspace and avoid clipping. -->
  {#if uiMode === 'palette'}
    <PartInfoPopover
      info={hoveredPartEntry}
      anchor={hoveredPaletteCard?.rect ?? null}
    />
  {/if}

  <!-- ── DRAG GHOST ──────────────────────────────────────────
       Cursor-following thumbnail rendered while a part card is being
       dragged from the picker toward the hotbar. Sits above
       everything else (z-index in CSS) and disables pointer events
       so the cursor's e.target on pointermove resolves to the slot
       underneath, not the ghost itself. -->
  {#if cardDrag?.active}
    <div
      class="card-ghost"
      style={`left:${cardDrag.x}px; top:${cardDrag.y}px;`}
      aria-hidden="true"
    >
      {#if cardDrag.part.iconBase64}
        <img src={`data:image/png;base64,${cardDrag.part.iconBase64}`} alt="" />
      {:else}
        <span class="card-ghost__fallback">{cardDrag.part.name.slice(0, 4)}</span>
      {/if}
    </div>
  {/if}
</div>

<style>
  @import url('https://fonts.googleapis.com/css2?family=IBM+Plex+Mono:wght@400;500;600&family=IBM+Plex+Sans+Condensed:wght@500;600&family=IBM+Plex+Sans:wght@400;500;600&display=swap');

  :global(:root) {
    --ink-0: #0a0d12;
    --ink-1: #11161d;
    --ink-2: #181f29;
    --ink-3: #232c39;

    --rule-0: rgba(125, 156, 184, 0.06);
    --rule-1: rgba(125, 156, 184, 0.14);
    --rule-2: rgba(125, 156, 184, 0.26);
    --rule-3: rgba(125, 156, 184, 0.40);

    --text-1: #e8edf2;
    --text-2: #b0bbc8;
    --text-3: #8694a4;

    --accent:        #6cc5ee;
    --accent-dim:    rgba(108, 197, 238, 0.35);
    --accent-bg:     rgba(108, 197, 238, 0.06);

    --warm:          #f0b96b;
    --warm-bg:       rgba(240, 185, 107, 0.08);
    --warm-bg-strong:rgba(240, 185, 107, 0.14);
  }

  .kad {
    position: fixed;
    inset: 0;
    display: grid;
    /* row 3 height is owned by the Hotbar (--hb-h). Keep in sync if
       Hotbar's height ever changes. */
    grid-template-rows: 32px 1fr var(--hb-h, 64px);
    color: var(--text-1);
    font-family: 'IBM Plex Sans', sans-serif;
    font-size: 12px;
    line-height: 1.4;
    pointer-events: none;
    -webkit-font-smoothing: antialiased;
    text-rendering: geometricPrecision;
  }
  /* Palette mode replaces the hotbar with the dockable palette
     workspace inside the stage; collapse the bottom row to 0 so the
     stage reclaims its height. The PaletteWorkspace is absolutely
     positioned within .stage, so it doesn't disturb the grid itself. */
  .kad--palette {
    grid-template-rows: 32px 1fr 0;
  }
  .kad > * { pointer-events: auto; }
  .stage { pointer-events: none; position: relative; }
  .stage > * { pointer-events: auto; }

  /* ── MODE TOGGLE (top bar) ────────────────────────────────────── */
  .mode-toggle {
    display: inline-flex;
    align-items: stretch;
    height: 18px;
    border: 1px solid var(--rule-2);
    border-radius: 2px;
    overflow: hidden;
  }
  .mode-toggle__seg {
    padding: 0 8px;
    background: transparent;
    border: 0;
    color: var(--text-3);
    font-family: 'IBM Plex Mono', monospace;
    font-size: 9px;
    font-weight: 500;
    letter-spacing: 0.16em;
    text-transform: uppercase;
    cursor: pointer;
  }
  .mode-toggle__seg + .mode-toggle__seg {
    border-left: 1px solid var(--rule-2);
  }
  .mode-toggle__seg:hover { color: var(--accent); }
  .mode-toggle__seg--on,
  .mode-toggle__seg--on:hover {
    color: var(--warm);
    background: var(--warm-bg);
  }

  /* ── BARS ─────────────────────────────────────────────────────── */
  .bar {
    display: flex;
    align-items: center;
    background: rgba(10, 13, 18, 0.82);
    backdrop-filter: blur(10px) saturate(120%);
    -webkit-backdrop-filter: blur(10px) saturate(120%);
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-weight: 500;
    color: var(--text-2);
  }
  .bar--top {
    height: 32px;
    padding: 0 14px;
    gap: 18px;
    border-bottom: 1px solid var(--rule-1);
    box-shadow: 0 1px 0 0 var(--rule-0);
    animation: fade-in 220ms ease both;
  }
  .brand { display: flex; align-items: center; gap: 8px; flex: 0 0 auto; color: var(--accent); }
  .brand__mark { width: 14px; height: 14px; opacity: 0.95; }
  .brand__name {
    font-family: 'IBM Plex Mono', monospace; font-weight: 600; font-size: 12px;
    letter-spacing: 0.18em; color: var(--accent);
  }
  .brand__sub {
    font-size: 11px; color: var(--text-3); letter-spacing: 0.04em;
    padding-left: 8px; border-left: 1px solid var(--rule-2); margin-left: 2px;
  }

  .crumbs {
    display: flex; align-items: center; gap: 8px; flex: 1 1 auto;
    color: var(--text-2); font-family: 'IBM Plex Mono', monospace;
    font-size: 11px; letter-spacing: 0.02em;
  }
  .crumbs__sep { color: var(--text-3); opacity: 0.65; }
  .crumbs__cur { color: var(--text-1); }
  .crumbs__lock {
    margin-left: auto; padding: 1px 6px; border: 1px solid var(--rule-2);
    border-radius: 2px; color: var(--warm); font-size: 10px;
    letter-spacing: 0.1em; text-transform: uppercase;
  }

  .metrics { display: flex; gap: 14px; flex: 0 0 auto; }
  .metric {
    display: inline-flex; align-items: baseline; gap: 6px;
    font-family: 'IBM Plex Mono', monospace;
  }
  .metric em {
    font-style: normal; font-size: 9px; letter-spacing: 0.15em;
    color: var(--text-3); text-transform: uppercase;
  }
  .metric strong { font-weight: 500; font-size: 11px; color: var(--text-1); }
  .metric--clock strong { color: var(--accent); }

  /* ── DATUM ────────────────────────────────────────────────────── */
  .datum {
    position: absolute; left: 50%; top: 50%;
    transform: translate(-50%, -50%);
    display: flex; flex-direction: column; align-items: center; gap: 4px;
    color: var(--accent); opacity: 0.22;
    pointer-events: none; user-select: none;
    animation: fade-in 600ms ease 400ms both;
  }
  .datum svg { width: 36px; height: 36px; }
  .datum__lbl {
    display: flex; flex-direction: column; align-items: center;
    font-family: 'IBM Plex Mono', monospace;
    font-size: 9px; letter-spacing: 0.18em; text-transform: uppercase;
    text-align: center; line-height: 1.5;
  }
  .datum__nums { letter-spacing: 0.1em; opacity: 0.85; }

  /* ── WINDOWS (carried over) ──────────────────────────────────── */
  .win {
    position: absolute; display: flex; flex-direction: column;
    background:
      linear-gradient(180deg, rgba(17, 22, 29, 0.88), rgba(17, 22, 29, 0.80)),
      repeating-linear-gradient(0deg, transparent 0 23px, var(--rule-0) 23px 24px);
    border: 1px solid var(--rule-2);
    box-shadow:
      0 1px 0 0 var(--rule-0) inset,
      0 0 0 1px rgba(0,0,0,0.45),
      0 26px 70px -22px rgba(0,0,0,0.65);
    backdrop-filter: blur(12px);
    -webkit-backdrop-filter: blur(12px);
  }
  .win--tree {
    top: 14px; left: 0; width: 320px;
    max-height: calc(100% - 28px);
    border-left: none;
    clip-path: polygon(0 0, 100% 0, 100% calc(100% - 10px), calc(100% - 10px) 100%, 0 100%);
    animation: panel-in-left 360ms cubic-bezier(0.2, 0.7, 0.2, 1) both;
  }
  .win--tree::before {
    content: ''; position: absolute; left: 0; top: 0; bottom: 0;
    width: 2px; background: var(--accent); opacity: 0.55;
  }
  .win__title {
    display: flex; align-items: center; gap: 8px;
    height: 22px; padding: 0 6px 0 8px;
    background: linear-gradient(180deg, rgba(35, 44, 57, 0.55), rgba(24, 31, 41, 0.55));
    border-bottom: 1px solid var(--rule-2);
    cursor: grab; user-select: none;
  }
  .win__title:active { cursor: grabbing; }
  .win__grip {
    display: inline-flex; flex-direction: column; gap: 2px;
    padding-right: 4px; border-right: 1px solid var(--rule-2);
    height: 12px; justify-content: center;
  }
  .win__grip span { display: block; width: 9px; height: 0; border-top: 1px solid var(--rule-3); }
  .win__name { flex: 1 1 auto; display: inline-flex; align-items: center; gap: 7px; min-width: 0; }
  .win__name-tag {
    font-family: 'IBM Plex Mono', monospace; font-size: 9px; font-weight: 500;
    color: var(--accent); letter-spacing: 0.12em;
    padding: 1px 5px; border: 1px solid var(--accent-dim);
    border-radius: 2px; line-height: 1;
  }
  .win__name-text {
    font-family: 'IBM Plex Sans Condensed', sans-serif; font-weight: 500;
    font-size: 11px; letter-spacing: 0.18em; color: var(--text-1);
    text-transform: uppercase; white-space: nowrap; overflow: hidden;
    text-overflow: ellipsis;
  }
  .win__chips { display: inline-flex; align-items: center; gap: 1px; flex: 0 0 auto; }
  .win__dock, .win__btn {
    width: 16px; height: 16px; padding: 0; margin: 0;
    background: transparent; border: 1px solid transparent;
    color: var(--text-3); cursor: pointer;
    display: inline-flex; align-items: center; justify-content: center;
  }
  .win__dock svg, .win__btn svg { width: 10px; height: 10px; }
  .win__dock:hover, .win__btn:hover {
    color: var(--accent); border-color: var(--accent-dim); background: var(--accent-bg);
  }
  .win__dock--on { color: var(--accent); border-color: var(--accent-dim); background: var(--accent-bg); }
  .win__sep { width: 1px; height: 12px; background: var(--rule-2); margin: 0 4px; }

  .win__meta {
    padding: 6px 12px;
    border-bottom: 1px solid var(--rule-1);
    font-family: 'IBM Plex Mono', monospace;
    font-size: 10px; color: var(--text-3); letter-spacing: 0.06em;
    display: flex; gap: 6px; align-items: center;
  }
  .win__meta-dot { opacity: 0.5; }
  .win__meta-toggle {
    margin-left: auto;
    font-family: inherit; font-size: inherit; letter-spacing: inherit;
    background: transparent; border: 1px solid var(--rule-2);
    color: var(--text-3); padding: 1px 6px; border-radius: 2px;
    cursor: pointer; text-transform: uppercase;
  }
  .win__meta-toggle:hover { color: var(--accent); border-color: var(--accent-dim); }
  .win__meta-toggle--on { color: var(--warm); border-color: var(--warm); background: var(--warm-bg); }

  .win__foot {
    padding: 6px 12px;
    border-top: 1px solid var(--rule-1);
    background: rgba(10, 13, 18, 0.5);
    display: flex; gap: 8px;
    font-family: 'IBM Plex Mono', monospace;
    font-size: 10px; color: var(--text-3); letter-spacing: 0.04em;
  }
  .win__foot-dot { opacity: 0.5; }

  /* ── TREE ROWS ───────────────────────────────────────────────── */
  .rows {
    list-style: none; margin: 0; padding: 6px 12px 10px;
    overflow-y: auto; overflow-x: hidden; flex: 1 1 auto;
    outline: none;
  }
  .rows:focus-visible { box-shadow: inset 0 0 0 1px var(--accent-dim); }
  .rows::-webkit-scrollbar { width: 6px; }
  .rows::-webkit-scrollbar-thumb { background: var(--rule-2); border-radius: 0; }

  .row {
    /* All row types share one height so a tree of stack-members,
       group-headers, and branch-entries reads as a uniform list. */
    display: flex; align-items: stretch;
    min-height: 28px; margin: 0;
    opacity: 0;
    animation: row-in 320ms cubic-bezier(0.2, 0.7, 0.2, 1) both;
    animation-delay: calc(140ms + var(--row-i) * 28ms);
  }

  .row__rail { display: flex; align-items: stretch; flex: 0 0 auto; position: relative; }

  /* Every structural column (rail-col or elbow) is exactly 18px wide
     with its vertical line at left:0. That makes verticals across
     adjacent rows/columns share the same X — no offsets, no gaps.
     All structural lines use the same accent-dim hue so the chip-spine
     bars and continuation rails read as one continuous network. */
  .rail-col { flex: 0 0 18px; position: relative; }
  .rail-col--cont::before {
    content: ''; position: absolute;
    left: 0; top: 0; bottom: 0;
    border-left: 1px solid var(--accent-dim);
  }

  .elbow { flex: 0 0 18px; position: relative; }
  /* Elbow vertical always runs full row height (├─ shape, with the
     horizontal stub going right at row mid). This keeps the trunk
     continuous through the branch row — the parent's main-stack spine
     and the elbow's vertical share the same column, so they read as
     one uninterrupted line that has a branch coming off it. */
  .elbow::before {
    content: ''; position: absolute;
    left: 0; top: 0; bottom: 0;
    border-left: 1px solid var(--accent-dim);
  }
  .elbow__horiz {
    position: absolute; left: 0; top: 50%;
    width: 18px; height: 0;
    border-top: 1px solid var(--accent-dim);
  }

  /* ── chip — row entry, NOT a button-card ───────────────────────
     The structural lines (rails, elbows, spine) carry the tree feel.
     Chips are text-with-icon hanging off those lines: no persistent
     border, transparent background. Selection / hover wash a tint
     across the whole row instead of "boxing" it. */
  .chip {
    flex: 1 1 auto;
    display: flex; align-items: center; gap: 8px;
    min-height: 28px;
    padding: 0 8px 0 10px;
    background: transparent;
    border: none;
    color: var(--text-1);
    font: inherit; text-align: left; cursor: pointer;
    position: relative;
  }
  .chip::before {
    /* Left spine — the structural line for this row's stack. Sits at
       the chip's left edge (left:0), 1px wide, in the same colour as
       the rest of the tree's structural rails so they all read as one
       continuous network. Extends 1px above/below the row so adjacent
       in-stack siblings merge into a single uninterrupted column. */
    content: ''; position: absolute;
    left: 0; top: -1px; bottom: -1px; width: 1px;
    background: var(--rule-3);
  }
  /* In a stack: spine gets the accent hue + 2px so the sibling column
     reads as a unified group. */
  .row--in-stack .chip::before {
    background: var(--accent-dim);
    width: 2px;
  }
  .chip:hover {
    background: linear-gradient(90deg, var(--accent-bg) 0%, transparent 80%);
    color: var(--text-1);
  }
  .chip:hover::before { background: var(--accent); }
  .row--selected .chip {
    background: linear-gradient(90deg, var(--warm-bg-strong) 0%, var(--warm-bg) 70%, transparent);
  }
  .row--selected .chip::before { background: var(--warm); width: 2px; }

  .chip__glyph {
    flex: 0 0 14px; width: 14px; height: 14px;
    display: inline-flex; color: var(--accent);
  }
  .row--selected .chip__glyph { color: var(--warm); }
  .chip__glyph :global(svg) { width: 100%; height: 100%; }

  .chip__name {
    flex: 1 1 auto; font-size: 12px; color: var(--text-1);
    white-space: nowrap; overflow: hidden; text-overflow: ellipsis;
  }
  /* Link "badge" is now inline text — small dim warm word, no box.
     The structural meaning (this part anchors a branch) is carried
     by its prominence in the row, not by a separate boxed chip. */
  .chip__link {
    flex: 0 0 auto;
    font-family: 'IBM Plex Mono', monospace; font-size: 9.5px;
    letter-spacing: 0.16em; text-transform: uppercase;
    color: var(--warm); opacity: 0.9;
  }
  .chip__link::before { content: '⌐ '; opacity: 0.75; }

  /* Symmetry-group badge inline on the anchor chip (rule 1: anchor
     has no top/bottom stack nodes, so the group wrapper row collapses
     into here). Reads `mirror ×2` / `radial ×4` in warm mono caps —
     same visual register as `link` so the eye groups them as the same
     kind of "this row carries cross-row structural meaning" marker. */
  .chip__sym {
    flex: 0 0 auto;
    font-family: 'IBM Plex Mono', monospace; font-size: 9.5px;
    letter-spacing: 0.16em; text-transform: uppercase;
    color: var(--warm); opacity: 0.95;
  }
  .chip__sym::before { content: '⫶ '; opacity: 0.75; }
  .chip__cls {
    /* Class tag is secondary — kill the border, just dim mono text. */
    flex: 0 0 auto;
    font-family: 'IBM Plex Mono', monospace; font-size: 9px;
    letter-spacing: 0.1em; text-transform: uppercase;
    color: var(--text-3);
  }
  .chip__id {
    flex: 0 0 auto;
    font-family: 'IBM Plex Mono', monospace; font-size: 10px;
    color: var(--text-3); letter-spacing: 0.02em; opacity: 0.7;
    max-width: 90px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap;
  }

  /* ── group-header — text-only, no box ─────────────────────────
     Reads as inline text (chevron · method · multiplier) so it belongs
     to the same tree-of-lines as the chips around it. */
  .group {
    flex: 1 1 auto;
    display: flex; align-items: center; gap: 8px;
    min-height: 28px;
    padding: 0 8px 0 10px;
    background: transparent;
    border: none;
    color: var(--text-1);
    font: inherit; text-align: left; cursor: pointer;
    position: relative;
  }
  .group::before {
    /* Spine bar — visually the same as a chip's, since this row sits
       in the substack's column. */
    content: ''; position: absolute;
    left: 0; top: -1px; bottom: -1px; width: 2px;
    background: var(--accent-dim);
  }
  .group:hover {
    background: linear-gradient(90deg, var(--accent-bg) 0%, transparent 80%);
  }
  .group__chev {
    color: var(--accent); font-size: 10px; line-height: 1;
    width: 10px; text-align: center;
  }
  .group__method {
    font-family: 'IBM Plex Mono', monospace; font-size: 10px; font-weight: 500;
    color: var(--accent); letter-spacing: 0.16em; text-transform: uppercase;
  }
  .group__mult {
    font-family: 'IBM Plex Mono', monospace; font-size: 11px; font-weight: 600;
    color: var(--warm);
  }
  .group__summary {
    margin-left: auto;
    font-family: 'IBM Plex Mono', monospace; font-size: 10px;
    color: var(--text-3); letter-spacing: 0.04em;
  }

  /* ── tool rail (unchanged) ──────────────────────────────────── */
  .rail {
    position: absolute; top: 14px; right: 14px;
    width: 48px; padding: 8px 0;
    display: flex; flex-direction: column; align-items: stretch; gap: 2px;
    background: linear-gradient(180deg, rgba(17, 22, 29, 0.86), rgba(17, 22, 29, 0.78));
    border: 1px solid var(--rule-2);
    backdrop-filter: blur(10px); -webkit-backdrop-filter: blur(10px);
    clip-path: polygon(0 0, 100% 0, 100% 100%, 10px 100%, 0 calc(100% - 10px));
    box-shadow: 0 1px 0 0 var(--rule-0) inset, 0 24px 60px -20px rgba(0,0,0,0.55);
    animation: panel-in-right 360ms cubic-bezier(0.2, 0.7, 0.2, 1) 80ms both;
  }
  .rail__btn {
    position: relative; height: 38px; margin: 0 6px; padding: 0;
    background: transparent; color: var(--text-2);
    border: 1px solid transparent; cursor: pointer;
    display: flex; align-items: center; justify-content: center;
  }
  .rail__btn:hover { color: var(--accent); background: var(--accent-bg); border-color: var(--accent-dim); }
  .rail__btn--on { color: var(--warm); background: var(--warm-bg); border-color: var(--warm); }
  .rail__icon { width: 16px; height: 16px; display: inline-flex; }
  .rail__icon :global(svg) { width: 100%; height: 100%; }
  .rail__lbl {
    position: absolute; right: calc(100% + 8px); top: 50%;
    transform: translateY(-50%) translateX(4px);
    padding: 4px 8px;
    background: rgba(10, 13, 18, 0.94);
    border: 1px solid var(--rule-2);
    font-family: 'IBM Plex Mono', monospace; font-size: 10px;
    letter-spacing: 0.06em; color: var(--text-1);
    white-space: nowrap; opacity: 0; pointer-events: none;
  }
  .rail__btn:hover .rail__lbl, .rail__btn:focus-visible .rail__lbl {
    opacity: 1; transform: translateY(-50%) translateX(0);
  }
  .rail__divider {
    display: block; margin: 4px 12px; height: 0; border-top: 1px solid var(--rule-1);
  }

  /* ── DRAG GHOST ──────────────────────────────────────────────
     Floating thumbnail that follows the cursor while a card is being
     dragged from the picker to a hotbar slot. Sits above the modal
     (z:50), the hotbar (z:51), and the radial menu's shield (z:60) —
     drag is a one-shot gesture, so as long as the ghost wins all
     pointer-routing decisions during the drag, the player sees what
     they're carrying. pointer-events:none is load-bearing — the
     drop-target hit-test runs elementFromPoint at the cursor, and
     anything intercepting that test would mask the slot underneath. */
  .card-ghost {
    position: fixed;
    z-index: 70;
    pointer-events: none;
    transform: translate(-50%, -50%);
    width: 80px; height: 80px;
    display: flex; align-items: center; justify-content: center;
    background: rgba(10, 13, 18, 0.92);
    border: 1px solid var(--warm);
    box-shadow:
      0 1px 0 0 rgba(255, 255, 255, 0.08) inset,
      0 0 0 1px rgba(0, 0, 0, 0.55),
      0 8px 24px -4px rgba(0, 0, 0, 0.85),
      0 0 18px -4px var(--warm);
    clip-path: polygon(
      0 0, 100% 0,
      100% calc(100% - 10px), calc(100% - 10px) 100%,
      0 100%
    );
  }
  .card-ghost img {
    width: 68px; height: 68px;
    object-fit: contain;
    filter: drop-shadow(0 1px 2px rgba(0, 0, 0, 0.7));
  }
  .card-ghost__fallback {
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 14px; font-weight: 600;
    color: var(--warm); letter-spacing: 0.04em;
  }

  /* ── ANIMATIONS ──────────────────────────────────────────────── */
  @keyframes fade-in { from { opacity: 0; } to { opacity: 1; } }
  @keyframes panel-in-left {
    from { opacity: 0; transform: translateX(-14px); }
    to   { opacity: 1; transform: translateX(0); }
  }
  @keyframes panel-in-right {
    from { opacity: 0; transform: translateX(14px); }
    to   { opacity: 1; transform: translateX(0); }
  }
  @keyframes row-in {
    from { opacity: 0; transform: translateX(-6px); }
    to   { opacity: 1; transform: translateX(0); }
  }
</style>
