<script lang="ts">
  // Reusable window chrome for Palette-mode panels. Lifted from the
  // Feature Tree scaffold (VabEditor.svelte's .win + .win__title etc.)
  // but the dock-chip / collapse / pop-out / close buttons are now
  // wired to real handlers.
  //
  // Title-bar pointerdown is the drag origin. The handler short-circuits
  // when the pointerdown target is (or is inside) a button — Photoshop-
  // style: the whole title bar background is draggable except where
  // controls live. The actual drag state machine lives in the parent
  // (PaletteWorkspace) — this component just forwards the original
  // PointerEvent.
  //
  // Snippet `body` renders the palette's content. An optional `footer`
  // snippet draws a status line below the body. `tag` is the small
  // monospace pill in the title (e.g. "P-01").

  import type { Snippet } from 'svelte';
  import type { DockSide } from './state.svelte';

  interface Props {
    title: string;
    dockedSide: DockSide | null;   // null when floating
    collapsed: boolean;
    floating: boolean;
    onTitleBarPointerDown: (e: PointerEvent) => void;
    onToggleCollapse: () => void;
    onDockChip: (side: DockSide) => void;
    onPopOut: () => void;
    onClose?: () => void;
    body: Snippet;
    footer?: Snippet;
    /** Extra class on the outer .win — palette callers use this to set
     *  width / inner-edge resize handles without re-defining .win. */
    extraClass?: string;
  }
  let {
    title, dockedSide, collapsed, floating,
    onTitleBarPointerDown, onToggleCollapse, onDockChip, onPopOut, onClose,
    body, footer, extraClass,
  }: Props = $props();

  function onHeaderPointerDown(e: PointerEvent): void {
    // Buttons in the title bar must NOT initiate a drag — they have
    // their own onclick handlers (collapse, dock, etc.). If we let
    // pointerdown bubble into the drag state machine first, the
    // subsequent click would still fire (we never call preventDefault
    // — that breaks the drag flow in CEF, see VabEditor:122-131), so
    // each chip click would also start a drag. Filtering at the
    // pointerdown layer keeps both gestures crisp.
    const target = e.target as Element | null;
    if (target?.closest('button')) return;
    if (e.button !== 0) return;
    onTitleBarPointerDown(e);
  }
</script>

<section class="win {extraClass ?? ''}" class:win--collapsed={collapsed} class:win--floating={floating}>
  <!-- svelte-ignore a11y_no_static_element_interactions -->
  <header class="win__title" onpointerdown={onHeaderPointerDown}>
    <span class="win__grip" aria-hidden="true">
      <span></span><span></span><span></span><span></span>
    </span>
    <span class="win__name">
      <span class="win__name-text">{title}</span>
    </span>
    <span class="win__chips">
      <button
        type="button"
        class="win__dock"
        class:win__dock--on={dockedSide === 'left'}
        aria-label="Dock left"
        onclick={() => onDockChip('left')}
      >
        <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1"><rect x="0.5" y="0.5" width="9" height="9"/><rect x="0.5" y="0.5" width="3" height="9" fill="currentColor"/></svg>
      </button>
      <button
        type="button"
        class="win__dock"
        class:win__dock--on={floating}
        aria-label="Float"
        onclick={onPopOut}
      >
        <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1"><rect x="0.5" y="0.5" width="9" height="9"/></svg>
      </button>
      <button
        type="button"
        class="win__dock"
        class:win__dock--on={dockedSide === 'right'}
        aria-label="Dock right"
        onclick={() => onDockChip('right')}
      >
        <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1"><rect x="0.5" y="0.5" width="9" height="9"/><rect x="6.5" y="0.5" width="3" height="9" fill="currentColor"/></svg>
      </button>
      <span class="win__sep"></span>
      <button type="button" class="win__btn" aria-label="Collapse" onclick={onToggleCollapse}>
        <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1.2" stroke-linecap="round">
          {#if collapsed}
            <polyline points="2,3.5 5,6.5 8,3.5"/>
          {:else}
            <polyline points="2,6.5 5,3.5 8,6.5"/>
          {/if}
        </svg>
      </button>
      {#if onClose}
        <button type="button" class="win__btn" aria-label="Close" onclick={onClose}>
          <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1.2" stroke-linecap="round"><line x1="2.5" y1="2.5" x2="7.5" y2="7.5"/><line x1="7.5" y1="2.5" x2="2.5" y2="7.5"/></svg>
        </button>
      {/if}
    </span>
  </header>

  {#if !collapsed}
    <div class="win__body">{@render body()}</div>
    {#if footer}
      <footer class="win__foot">{@render footer()}</footer>
    {/if}
  {/if}
</section>

<style>
  .win {
    position: relative;
    display: flex;
    flex-direction: column;
    min-height: 0;
    background:
      linear-gradient(180deg, rgba(17, 22, 29, 0.88), rgba(17, 22, 29, 0.80)),
      repeating-linear-gradient(0deg, transparent 0 23px, var(--rule-0) 23px 24px);
    border: 1px solid var(--rule-2);
    box-shadow:
      0 1px 0 0 var(--rule-0) inset,
      0 0 0 1px rgba(0, 0, 0, 0.45),
      0 26px 70px -22px rgba(0, 0, 0, 0.65);
    backdrop-filter: blur(12px);
    -webkit-backdrop-filter: blur(12px);
    clip-path: polygon(0 0, 100% 0, 100% calc(100% - 10px), calc(100% - 10px) 100%, 0 100%);
  }

  .win--floating {
    position: absolute;
  }

  .win__title {
    display: flex;
    align-items: center;
    gap: 8px;
    height: 22px;
    padding: 0 6px 0 8px;
    background: linear-gradient(180deg, rgba(35, 44, 57, 0.55), rgba(24, 31, 41, 0.55));
    border-bottom: 1px solid var(--rule-2);
    cursor: grab;
    user-select: none;
    flex: 0 0 auto;
  }
  .win__title:active { cursor: grabbing; }

  .win__grip {
    display: inline-flex;
    flex-direction: column;
    gap: 2px;
    padding-right: 4px;
    border-right: 1px solid var(--rule-2);
    height: 12px;
    justify-content: center;
  }
  .win__grip span { display: block; width: 9px; height: 0; border-top: 1px solid var(--rule-3); }

  .win__name {
    flex: 1 1 auto;
    display: inline-flex;
    align-items: center;
    min-width: 0;
  }
  .win__name-text {
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-weight: 500;
    font-size: 11px;
    letter-spacing: 0.18em;
    color: var(--text-1);
    text-transform: uppercase;
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
  }

  .win__chips {
    display: inline-flex;
    align-items: center;
    gap: 1px;
    flex: 0 0 auto;
  }
  .win__dock, .win__btn {
    width: 16px;
    height: 16px;
    padding: 0;
    margin: 0;
    background: transparent;
    border: 1px solid transparent;
    color: var(--text-3);
    cursor: pointer;
    display: inline-flex;
    align-items: center;
    justify-content: center;
  }
  .win__dock svg, .win__btn svg { width: 10px; height: 10px; }
  .win__dock:hover, .win__btn:hover {
    color: var(--accent);
    border-color: var(--accent-dim);
    background: var(--accent-bg);
  }
  .win__dock--on {
    color: var(--accent);
    border-color: var(--accent-dim);
    background: var(--accent-bg);
  }
  .win__sep {
    width: 1px;
    height: 12px;
    background: var(--rule-2);
    margin: 0 4px;
  }

  .win__body {
    flex: 1 1 auto;
    min-height: 0;
    display: flex;
    flex-direction: column;
  }

  .win__foot {
    padding: 6px 12px;
    border-top: 1px solid var(--rule-1);
    background: rgba(10, 13, 18, 0.5);
    display: flex;
    gap: 8px;
    font-family: 'IBM Plex Mono', monospace;
    font-size: 10px;
    color: var(--text-3);
    letter-spacing: 0.04em;
    flex: 0 0 auto;
  }
</style>
