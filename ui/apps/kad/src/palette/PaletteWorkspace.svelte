<script lang="ts">
  // Palette-mode orchestrator. Mounted inside the .stage when uiMode is
  // 'palette'. Owns:
  //   • the WindowDrag state machine (title-bar drag → dock / float)
  //   • the dock columns (left and right)
  //   • placement of floating palettes (position: absolute)
  //   • the DockZone overlays painted while a drag is in flight
  //
  // Drag mechanics mirror VabEditor.svelte:111-193 — the picker→hotbar
  // CardDrag. No setPointerCapture, no preventDefault on the source
  // pointerdown (CEF breaks under either), doc-level pointermove +
  // pointerup, threshold-gated 4px. Drop target resolved via the
  // cursor's e.target (no capture = real element under cursor),
  // `closest('[data-dock-zone]')` for the side, then a y-coordinate
  // scan of palette bounding rects for the insertion index.
  //
  // Each rendered palette slot/floater is tagged with `data-palette-id`
  // so the workspace can look up its DOM rect via querySelector without
  // wrestling with bind:this inside an each-loop.

  import type { KadPartCatalogEntry } from '../catalog/topic';
  import {
    layout, dockWidths, movePalette, setCollapsed, setHeightPx, setDockWidth, setFloatingSize,
    type PaletteId, type DockSide, type Placement, type PaletteState,
    type FloatingPlacement,
  } from './state.svelte';
  import Window from './Window.svelte';
  import DockZone from './DockZone.svelte';
  import PartPalette from './PartPalette.svelte';
  import FavoritesPalette from './FavoritesPalette.svelte';
  import RecentPalette from './RecentPalette.svelte';

  interface Props {
    entries: readonly KadPartCatalogEntry[];
    onPick: (name: string) => void;
    onHoverChange: (name: string | null, rect: DOMRect | null) => void;
  }
  let { entries, onPick, onHoverChange }: Props = $props();

  const META: Record<PaletteId, { title: string; floatSize: { w: number; h: number } }> = {
    parts:     { title: 'PARTS',     floatSize: { w: 280, h: 520 } },
    favorites: { title: 'FAVORITES', floatSize: { w: 240, h: 380 } },
    recent:    { title: 'RECENT',    floatSize: { w: 240, h: 380 } },
  };

  // Each dock column has its own user-resizable width, shared by every
  // palette docked there. The resize handle on the column's inner edge
  // drives setDockWidth(side, …).
  const leftWidth = $derived(dockWidths.left);
  const rightWidth = $derived(dockWidths.right);

  function palettesOnSide(side: DockSide): readonly PaletteState[] {
    return (Object.values(layout.palettes) as PaletteState[])
      .filter((p) => p.placement.kind === 'docked' && p.placement.side === side)
      .sort((a, b) => (a.placement as Extract<Placement, { kind: 'docked' }>).order
                    - (b.placement as Extract<Placement, { kind: 'docked' }>).order);
  }
  // While a drag is active, the source palette stays in its slot but
  // renders with visibility: hidden — so the slot's flex share is
  // preserved (no reflow / size-dancing in the column) and the user
  // also sees no shadow where the dragged palette came from. The drag
  // ghost following the cursor is the visible representation.
  function isDragSource(id: PaletteId): boolean {
    return drag?.active === true && drag.id === id;
  }
  const leftColumn = $derived(palettesOnSide('left'));
  const rightColumn = $derived(palettesOnSide('right'));
  const floatingPalettes = $derived(
    (Object.values(layout.palettes) as PaletteState[]).filter((p) => p.placement.kind === 'floating'),
  );

  // ── DOM refs ───────────────────────────────────────────────────
  let stageEl = $state<HTMLDivElement | null>(null);

  function paletteRect(id: PaletteId): DOMRect | null {
    if (!stageEl) return null;
    const el = stageEl.querySelector(`[data-palette-id="${id}"]`);
    return el ? (el as HTMLElement).getBoundingClientRect() : null;
  }

  // ── window drag state ──────────────────────────────────────────
  const DRAG_THRESHOLD_PX = 4;

  type DropTarget =
    | { readonly kind: 'dock'; readonly side: DockSide; readonly insertAt: number }
    | { readonly kind: 'float' };

  interface WindowDrag {
    readonly id: PaletteId;
    readonly grabOffsetX: number;
    readonly grabOffsetY: number;
    readonly startX: number;
    readonly startY: number;
    /** Width and height of the source palette at pointerdown. Used by
     *  the ghost preview AND by commit() so a dock→float drop carries
     *  the source's footprint, not a META default. */
    readonly originWidth: number;
    readonly originHeight: number;
    x: number;
    y: number;
    active: boolean;
    target: DropTarget | null;
  }
  let drag = $state<WindowDrag | null>(null);

  function onTitleBarDown(id: PaletteId, e: PointerEvent): void {
    const rect = paletteRect(id);
    drag = {
      id,
      grabOffsetX: rect ? e.clientX - rect.left : 0,
      grabOffsetY: rect ? e.clientY - rect.top : 0,
      startX: e.clientX,
      startY: e.clientY,
      originWidth: rect?.width ?? 240,
      originHeight: rect?.height ?? META[id].floatSize.h,
      x: e.clientX,
      y: e.clientY,
      active: false,
      target: null,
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

    const target = e.target as Element | null;
    const zoneEl = target?.closest('[data-dock-zone]') ?? null;
    if (zoneEl) {
      const side = zoneEl.getAttribute('data-dock-zone') as DockSide;
      drag.target = { kind: 'dock', side, insertAt: resolveInsertIndex(side, e.clientY) };
    } else {
      drag.target = { kind: 'float' };
    }
  }
  function onDragUp(): void {
    document.removeEventListener('pointermove', onDragMove);
    document.removeEventListener('pointerup', onDragUp);
    document.removeEventListener('pointercancel', onDragUp);
    const d = drag;
    drag = null;
    if (!d || !d.active || !d.target) return;
    commit(d);
  }
  function commit(d: WindowDrag): void {
    const cur = layout.palettes[d.id];
    if (d.target!.kind === 'dock') {
      const placement: Placement = {
        kind: 'docked',
        side: d.target!.side,
        order: d.target!.insertAt,
        collapsed: cur.placement.collapsed,
        heightPx: cur.placement.kind === 'docked' ? cur.placement.heightPx : null,
      };
      movePalette(d.id, placement);
    } else {
      // Floating placement inherits its on-screen footprint from the
      // palette's pre-drag rendering — both width AND height — so a
      // dock→float drop carries the exact window the user was
      // dragging, not a snap to a META default. originWidth and
      // originHeight are captured at pointerdown via paletteRect.
      const stageRect = stageEl?.getBoundingClientRect();
      const xRel = stageRect ? d.x - stageRect.left - d.grabOffsetX : d.x - d.grabOffsetX;
      const yRel = stageRect ? d.y - stageRect.top - d.grabOffsetY : d.y - d.grabOffsetY;
      const placement: FloatingPlacement = {
        kind: 'floating',
        x: Math.max(0, xRel),
        y: Math.max(0, yRel),
        w: cur.placement.kind === 'floating' ? cur.placement.w : d.originWidth,
        h: cur.placement.kind === 'floating' ? cur.placement.h : d.originHeight,
        collapsed: cur.placement.collapsed,
      };
      movePalette(d.id, placement);
    }
  }

  // Resolve insert-at index inside a side column given a clientY.
  // The dragged palette itself is excluded so dropping where it already
  // is yields the same index (a no-op move).
  function resolveInsertIndex(side: DockSide, clientY: number): number {
    const column = palettesOnSide(side).filter((p) => p.id !== drag?.id);
    if (column.length === 0) return 0;
    for (let i = 0; i < column.length; i++) {
      const rect = paletteRect(column[i].id);
      if (!rect) continue;
      if (clientY < rect.top + rect.height / 2) return i;
    }
    return column.length;
  }

  function markerY(side: DockSide): number | null {
    if (!drag?.active || drag.target?.kind !== 'dock' || drag.target.side !== side) return null;
    const stageRect = stageEl?.getBoundingClientRect();
    if (!stageRect) return null;
    const column = palettesOnSide(side).filter((p) => p.id !== drag?.id);
    const idx = drag.target.insertAt;
    if (column.length === 0) return 20;
    if (idx >= column.length) {
      const last = paletteRect(column[column.length - 1].id);
      return last ? last.bottom - stageRect.top + 4 : null;
    }
    if (idx === 0) {
      const first = paletteRect(column[0].id);
      return first ? first.top - stageRect.top - 4 : null;
    }
    const a = paletteRect(column[idx - 1].id);
    const b = paletteRect(column[idx].id);
    if (a && b) return (a.bottom + b.top) / 2 - stageRect.top;
    return null;
  }

  // ── chip handlers ──────────────────────────────────────────────
  function onDockChip(id: PaletteId, side: DockSide): void {
    const cur = layout.palettes[id];
    if (cur.placement.kind === 'docked' && cur.placement.side === side) return;
    const order = palettesOnSide(side).length;
    movePalette(id, {
      kind: 'docked',
      side,
      order,
      collapsed: cur.placement.collapsed,
      heightPx: cur.placement.kind === 'docked' ? cur.placement.heightPx : null,
    });
  }
  function onPopOut(id: PaletteId): void {
    const cur = layout.palettes[id];
    if (cur.placement.kind === 'floating') return;
    const stageRect = stageEl?.getBoundingClientRect();
    // Snapshot the docked window's current footprint so the popped
    // floater opens at the same width AND height the user just saw.
    // Falls back to dock-column width / META default only if the rect
    // query hits a race (paletteRect returns null pre-mount).
    const rect = paletteRect(id);
    const w = rect?.width ?? (cur.placement.side === 'left' ? leftWidth : rightWidth);
    const h = rect?.height ?? META[id].floatSize.h;
    const x = stageRect ? Math.max(20, stageRect.width / 2 - w / 2) : 80;
    const y = stageRect ? Math.max(20, stageRect.height / 2 - h / 2) : 80;
    movePalette(id, { kind: 'floating', x, y, w, h, collapsed: cur.placement.collapsed });
  }
  function onToggleCollapse(id: PaletteId): void {
    setCollapsed(id, !layout.palettes[id].placement.collapsed);
  }

  // ── horizontal column-width resize ─────────────────────────────
  interface HResizeDrag {
    readonly side: DockSide;
    readonly startX: number;
    readonly startWidth: number;
  }
  let hResize = $state<HResizeDrag | null>(null);

  function onHResizeDown(side: DockSide, e: PointerEvent): void {
    if (e.button !== 0) return;
    hResize = {
      side,
      startX: e.clientX,
      startWidth: dockWidths[side],
    };
    document.body.style.userSelect = 'none';
    document.body.style.cursor = 'ew-resize';
    document.addEventListener('pointermove', onHResizeMove);
    document.addEventListener('pointerup', onHResizeUp);
    document.addEventListener('pointercancel', onHResizeUp);
  }
  function onHResizeMove(e: PointerEvent): void {
    if (!hResize) return;
    const dx = e.clientX - hResize.startX;
    // Inner edge of a column points toward stage center: left column
    // grows on +dx, right column grows on -dx.
    const delta = hResize.side === 'left' ? dx : -dx;
    setDockWidth(hResize.side, hResize.startWidth + delta);
  }
  function onHResizeUp(): void {
    hResize = null;
    document.body.style.userSelect = '';
    document.body.style.cursor = '';
    document.removeEventListener('pointermove', onHResizeMove);
    document.removeEventListener('pointerup', onHResizeUp);
    document.removeEventListener('pointercancel', onHResizeUp);
  }

  // ── floating-window corner resize (bottom-right, both axes) ───
  interface FloatResizeDrag {
    readonly id: PaletteId;
    readonly startX: number;
    readonly startY: number;
    readonly startW: number;
    readonly startH: number;
  }
  let floatResize = $state<FloatResizeDrag | null>(null);

  function onFloatResizeDown(id: PaletteId, e: PointerEvent): void {
    if (e.button !== 0) return;
    const cur = layout.palettes[id];
    if (cur.placement.kind !== 'floating') return;
    floatResize = {
      id,
      startX: e.clientX,
      startY: e.clientY,
      startW: cur.placement.w,
      startH: cur.placement.h,
    };
    document.body.style.userSelect = 'none';
    document.body.style.cursor = 'nwse-resize';
    document.addEventListener('pointermove', onFloatResizeMove);
    document.addEventListener('pointerup', onFloatResizeUp);
    document.addEventListener('pointercancel', onFloatResizeUp);
    e.stopPropagation();
  }
  function onFloatResizeMove(e: PointerEvent): void {
    if (!floatResize) return;
    const dx = e.clientX - floatResize.startX;
    const dy = e.clientY - floatResize.startY;
    setFloatingSize(floatResize.id, floatResize.startW + dx, floatResize.startH + dy);
  }
  function onFloatResizeUp(): void {
    floatResize = null;
    document.body.style.userSelect = '';
    document.body.style.cursor = '';
    document.removeEventListener('pointermove', onFloatResizeMove);
    document.removeEventListener('pointerup', onFloatResizeUp);
    document.removeEventListener('pointercancel', onFloatResizeUp);
  }

  // ── per-window vertical resize (bottom-edge grip) ─────────────
  // Every docked, expanded window gets a bottom-edge handle. Dragging
  // it sets that window's heightPx to its rect-height at pointerdown
  // plus the cursor delta. Other windows in the column either stay
  // auto-fill (heightPx === null) and absorb the change, or are
  // already explicit and stay put — possibly creating empty space at
  // the column bottom. Acceptable for v1; users can revert via the
  // collapse chevron or by re-docking.
  interface BResize {
    readonly id: PaletteId;
    readonly startY: number;
    readonly startH: number;
  }
  let bResize = $state<BResize | null>(null);

  function onBResizeDown(id: PaletteId, e: PointerEvent): void {
    if (e.button !== 0) return;
    const rect = paletteRect(id);
    if (!rect) return;
    bResize = { id, startY: e.clientY, startH: rect.height };
    document.body.style.userSelect = 'none';
    document.body.style.cursor = 'ns-resize';
    document.addEventListener('pointermove', onBResizeMove);
    document.addEventListener('pointerup', onBResizeUp);
    document.addEventListener('pointercancel', onBResizeUp);
    e.stopPropagation();
  }
  function onBResizeMove(e: PointerEvent): void {
    if (!bResize) return;
    const dy = e.clientY - bResize.startY;
    setHeightPx(bResize.id, bResize.startH + dy);
  }
  function onBResizeUp(): void {
    bResize = null;
    document.body.style.userSelect = '';
    document.body.style.cursor = '';
    document.removeEventListener('pointermove', onBResizeMove);
    document.removeEventListener('pointerup', onBResizeUp);
    document.removeEventListener('pointercancel', onBResizeUp);
  }

</script>

<div class="ws" bind:this={stageEl}>
  <!-- ── LEFT DOCK COLUMN ────────────────────────────────── -->
  <aside class="ws__col ws__col--left" style="width: {leftWidth}px;">
    {#each leftColumn as p (p.id)}
      {@const id = p.id}
      {@const explicitH = p.placement.kind === 'docked' ? p.placement.heightPx : null}
      <div
        class="ws__slot"
        class:ws__slot--collapsed={p.placement.collapsed}
        class:ws__slot--fixed-h={explicitH != null}
        style="{explicitH != null ? `height: ${explicitH}px; flex: 0 0 ${explicitH}px;` : ''} {isDragSource(id) ? 'visibility: hidden;' : ''}"
        data-palette-id={id}
      >
        <Window
          title={META[id].title}
          dockedSide="left"
          collapsed={p.placement.collapsed}
          floating={false}
          onTitleBarPointerDown={(e) => onTitleBarDown(id, e)}
          onToggleCollapse={() => onToggleCollapse(id)}
          onDockChip={(side) => onDockChip(id, side)}
          onPopOut={() => onPopOut(id)}
        >
          {#snippet body()}
            {#if id === 'parts'}
              <PartPalette {entries} {onPick} {onHoverChange} />
            {:else if id === 'favorites'}
              <FavoritesPalette {entries} {onPick} {onHoverChange} />
            {:else}
              <RecentPalette {entries} {onPick} {onHoverChange} />
            {/if}
          {/snippet}
        </Window>
      </div>
      {#if !p.placement.collapsed && !drag?.active}
        <!-- svelte-ignore a11y_no_static_element_interactions -->
        <div
          class="ws__bresize"
          role="separator"
          aria-orientation="horizontal"
          aria-label="Resize {META[id].title} height"
          onpointerdown={(e) => onBResizeDown(id, e)}
        ></div>
      {/if}
    {/each}
    {#if leftColumn.length > 0}
      <!-- svelte-ignore a11y_no_static_element_interactions -->
      <div
        class="ws__hresize ws__hresize--left"
        role="separator"
        aria-orientation="vertical"
        aria-label="Resize left dock column"
        onpointerdown={(e) => onHResizeDown('left', e)}
      ></div>
    {/if}
  </aside>

  <!-- ── RIGHT DOCK COLUMN ───────────────────────────────── -->
  <aside class="ws__col ws__col--right" style="width: {rightWidth}px;">
    {#each rightColumn as p (p.id)}
      {@const id = p.id}
      {@const explicitH = p.placement.kind === 'docked' ? p.placement.heightPx : null}
      <div
        class="ws__slot"
        class:ws__slot--collapsed={p.placement.collapsed}
        class:ws__slot--fixed-h={explicitH != null}
        style="{explicitH != null ? `height: ${explicitH}px; flex: 0 0 ${explicitH}px;` : ''} {isDragSource(id) ? 'visibility: hidden;' : ''}"
        data-palette-id={id}
      >
        <Window
          title={META[id].title}
          dockedSide="right"
          collapsed={p.placement.collapsed}
          floating={false}
          onTitleBarPointerDown={(e) => onTitleBarDown(id, e)}
          onToggleCollapse={() => onToggleCollapse(id)}
          onDockChip={(side) => onDockChip(id, side)}
          onPopOut={() => onPopOut(id)}
        >
          {#snippet body()}
            {#if id === 'parts'}
              <PartPalette {entries} {onPick} {onHoverChange} />
            {:else if id === 'favorites'}
              <FavoritesPalette {entries} {onPick} {onHoverChange} />
            {:else}
              <RecentPalette {entries} {onPick} {onHoverChange} />
            {/if}
          {/snippet}
        </Window>
      </div>
      {#if !p.placement.collapsed && !drag?.active}
        <!-- svelte-ignore a11y_no_static_element_interactions -->
        <div
          class="ws__bresize"
          role="separator"
          aria-orientation="horizontal"
          aria-label="Resize {META[id].title} height"
          onpointerdown={(e) => onBResizeDown(id, e)}
        ></div>
      {/if}
    {/each}
    {#if rightColumn.length > 0}
      <!-- svelte-ignore a11y_no_static_element_interactions -->
      <div
        class="ws__hresize ws__hresize--right"
        role="separator"
        aria-orientation="vertical"
        aria-label="Resize right dock column"
        onpointerdown={(e) => onHResizeDown('right', e)}
      ></div>
    {/if}
  </aside>

  <!-- ── FLOATING PALETTES ───────────────────────────────── -->
  {#each floatingPalettes as p (p.id)}
    {@const id = p.id}
    {@const fp = p.placement as FloatingPlacement}
    <div
      class="ws__floater"
      data-palette-id={id}
      style="left: {fp.x}px; top: {fp.y}px; width: {fp.w}px; {p.placement.collapsed ? '' : `height: ${fp.h}px;`} {isDragSource(id) ? 'visibility: hidden;' : ''}"
    >
      <Window
        title={META[id].title}
        dockedSide={null}
        collapsed={p.placement.collapsed}
        floating={true}
        onTitleBarPointerDown={(e) => onTitleBarDown(id, e)}
        onToggleCollapse={() => onToggleCollapse(id)}
        onDockChip={(side) => onDockChip(id, side)}
        onPopOut={() => onPopOut(id)}
      >
        {#snippet body()}
          {#if id === 'parts'}
            <PartPalette {entries} {onPick} {onHoverChange} />
          {:else if id === 'favorites'}
            <FavoritesPalette {entries} {onPick} {onHoverChange} />
          {:else}
            <RecentPalette {entries} {onPick} {onHoverChange} />
          {/if}
        {/snippet}
      </Window>
      {#if !p.placement.collapsed}
        <!-- svelte-ignore a11y_no_static_element_interactions -->
        <div
          class="ws__corner-resize"
          role="separator"
          aria-label="Resize {META[id].title} window"
          onpointerdown={(e) => onFloatResizeDown(id, e)}
        >
          <svg viewBox="0 0 10 10" aria-hidden="true">
            <line x1="9" y1="3" x2="3" y2="9" stroke="currentColor" stroke-width="1"/>
            <line x1="9" y1="6" x2="6" y2="9" stroke="currentColor" stroke-width="1"/>
          </svg>
        </div>
      {/if}
    </div>
  {/each}

  <!-- ── DOCK ZONES (active while dragging) ──────────────── -->
  <!-- Drop-target width tracks the side's current footprint: a narrow
       sliver when the side is empty (so a drop near the edge is still
       reachable but doesn't take over the screen), the column width
       when palettes are already docked there. -->
  <DockZone
    side="left"
    active={drag?.active ?? false}
    over={drag?.target?.kind === 'dock' && drag.target.side === 'left'}
    markerY={markerY('left')}
    targetWidth={leftColumn.length > 0 ? leftWidth : 48}
  />
  <DockZone
    side="right"
    active={drag?.active ?? false}
    over={drag?.target?.kind === 'dock' && drag.target.side === 'right'}
    markerY={markerY('right')}
    targetWidth={rightColumn.length > 0 ? rightWidth : 48}
  />

  <!-- ── DRAG GHOST (title-bar preview following cursor) ── -->
  <!-- Width is frozen from the source palette's rect at pointerdown
       (drag.originWidth) — recomputing from layout state mid-drag
       made the ghost dance if any layout reactive value changed. -->
  {#if drag?.active}
    {@const id = drag.id}
    <div
      class="ws__ghost"
      style="left: {drag.x - drag.grabOffsetX}px; top: {drag.y - drag.grabOffsetY}px; width: {drag.originWidth}px;"
      aria-hidden="true"
    >
      <div class="ws__ghost-bar">
        <span class="ws__ghost-title">{META[id].title}</span>
      </div>
    </div>
  {/if}
</div>

<style>
  .ws {
    position: absolute;
    inset: 0;
    pointer-events: none;
  }

  .ws__col {
    position: absolute;
    top: 14px;
    bottom: 14px;
    display: flex;
    flex-direction: column;
    gap: 0;
    pointer-events: none;
    z-index: 40;
  }
  .ws__col--left { left: 0; }
  .ws__col--right { right: 0; }

  /* Auto-height slot: flex-grow shares remaining column space with
     siblings; flex-basis 0 lets the grow value carry. Once the user
     drags the bottom edge, the inline style swaps to a fixed `height`
     + `flex: 0 0 Npx` (see .ws__slot--fixed-h selector below) and
     this auto rule no longer applies. */
  .ws__slot {
    pointer-events: auto;
    display: flex;
    flex-direction: column;
    min-height: 60px;
    flex: 1 1 0;
  }
  /* Inline style on a user-resized slot wins via specificity, but
     keep this class so any future style scoping has a hook. */
  .ws__slot--fixed-h {
    flex-shrink: 0;
  }
  /* The .win inside a docked slot should fill the slot's height —
     otherwise it'd render at content size and the slot would have
     empty space below. Floating .win has explicit dimensions and
     position: absolute, so this rule doesn't disturb that case. */
  .ws__slot > :global(.win) {
    flex: 1 1 auto;
    min-height: 0;
  }
  .ws__slot--collapsed {
    flex: 0 0 auto;
    min-height: 0;
  }
  .ws__slot--collapsed > :global(.win) {
    flex: 0 0 auto;
  }

  /* Horizontal resize handle on the inner edge of each dock column.
     One per column when any palette is docked there; drives setDockWidth
     for that side. Sits inside the column's right (or left) edge so the
     window clip-path chamfer doesn't eat it. */
  .ws__hresize {
    position: absolute;
    top: 0;
    bottom: 0;
    width: 6px;
    margin: -3px 0;
    cursor: ew-resize;
    pointer-events: auto;
    z-index: 41;
  }
  .ws__hresize--left { right: 0; }
  .ws__hresize--right { left: 0; }
  .ws__hresize::before {
    content: '';
    position: absolute;
    top: 4px;
    bottom: 4px;
    left: 50%;
    width: 1px;
    background: var(--rule-2);
  }
  .ws__hresize:hover::before {
    background: var(--accent-dim);
    box-shadow: 0 0 6px -1px var(--accent-dim);
  }
  .ws__hresize:active::before {
    background: var(--accent);
    box-shadow: 0 0 6px -1px var(--accent);
  }

  /* Bottom-edge resize handle for each docked window. Lives in the
     flex flow between siblings (or at the column bottom if this is
     the last window). 8px tall hit zone with -4px margin → 0px
     layout displacement so adjacent windows visually butt up. The
     1px accent line at the middle is always painted, so the resize
     affordance is discoverable without hovering. */
  .ws__bresize {
    flex: 0 0 auto;
    height: 8px;
    margin: -4px 0;
    cursor: ns-resize;
    pointer-events: auto;
    position: relative;
    z-index: 41;
  }
  .ws__bresize::before {
    content: '';
    position: absolute;
    left: 4px;
    right: 4px;
    top: 50%;
    height: 1px;
    background: var(--rule-2);
  }
  .ws__bresize:hover::before {
    background: var(--accent-dim);
    box-shadow: 0 0 6px -1px var(--accent-dim);
  }
  .ws__bresize:active::before {
    background: var(--accent);
    box-shadow: 0 0 6px -1px var(--accent);
  }

  .ws__floater {
    position: absolute;
    pointer-events: auto;
    z-index: 45;
    display: flex;
    flex-direction: column;
  }

  /* Corner grip on floating windows. Lives outside the .win clip-path
     (sibling, not child) so its hit zone isn't masked by the chamfered
     corner. Sits in the visual notch the chamfer reveals — readable
     against any backdrop. */
  .ws__corner-resize {
    position: absolute;
    right: 0;
    bottom: 0;
    width: 18px;
    height: 18px;
    cursor: nwse-resize;
    color: var(--text-2);
    background: linear-gradient(135deg, transparent 30%, rgba(35, 44, 57, 0.7) 60%);
    display: inline-flex;
    align-items: flex-end;
    justify-content: flex-end;
    padding: 0 2px 2px 0;
    pointer-events: auto;
    z-index: 60;
  }
  .ws__corner-resize svg {
    width: 12px;
    height: 12px;
  }
  .ws__corner-resize:hover {
    color: var(--accent);
    background: linear-gradient(135deg, transparent 30%, var(--accent-bg) 60%);
  }

  /* Drag ghost intentionally below the part-browser modal (z 50) and
     the hotbar's card-from-picker ghost (z 70) — palette drags are
     always orthogonal to those gestures, never simultaneous. */
  .ws__ghost {
    position: fixed;
    z-index: 47;
    pointer-events: none;
    border: 1px solid var(--accent);
    background: rgba(17, 22, 29, 0.92);
    box-shadow:
      0 0 0 1px rgba(0, 0, 0, 0.5),
      0 8px 28px -4px rgba(0, 0, 0, 0.85),
      0 0 18px -2px var(--accent-dim);
    backdrop-filter: blur(8px);
    -webkit-backdrop-filter: blur(8px);
    clip-path: polygon(0 0, 100% 0, 100% calc(100% - 6px), calc(100% - 6px) 100%, 0 100%);
  }
  .ws__ghost-bar {
    display: flex;
    align-items: center;
    height: 22px;
    padding: 0 10px;
    background: linear-gradient(180deg, rgba(35, 44, 57, 0.65), rgba(24, 31, 41, 0.65));
  }
  .ws__ghost-title {
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-weight: 500;
    font-size: 11px;
    letter-spacing: 0.18em;
    color: var(--text-1);
    text-transform: uppercase;
  }
</style>
