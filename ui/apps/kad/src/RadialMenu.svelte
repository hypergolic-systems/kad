<script lang="ts">
  // Radial selector for "swap held part to a sibling." Opens at the
  // cursor when the player holds T with something in their hand;
  // releasing T commits the highlighted segment via the parent's
  // onCommit callback. The parent (VabEditor) drives mount/unmount.
  //
  // Visual concept: an instrument-panel ring at ~720 px diameter,
  // dominating the editor scene. SVG draws a continuous donut backdrop
  // with per-segment fills, dividers, and outer tick marks — so the
  // radial reads as one solid dial rather than a constellation of
  // floating tiles. HTML rides on top for the icon+title content
  // (line-wrapping prefers HTML to SVG <text>) and the centre disc,
  // which becomes a live spec sheet for whichever segment the cursor
  // is over.
  //
  // Highlight: polar coords from the *ring's visual centre* (not the
  // cursor's original position) — clamping the container away from a
  // viewport edge moves the centre, and we need the angle math to
  // track. A dead-zone keeps the initial highlight steady when the
  // user has just opened the radial and not yet moved.

  import type { KadPartCatalogEntry } from './catalog/topic';

  interface Props {
    open: boolean;
    /** Anchor in viewport px — the dial centres here when possible.
     *  Clamped so the ring stays fully on screen near edges. */
    cursorX: number;
    cursorY: number;
    options: readonly KadPartCatalogEntry[];
    /** Internal name of the currently-held part. Pre-selects its
     *  segment so a no-motion release is a no-op swap. */
    currentName: string;
    /** Called when a segment is clicked. Primary commit is T-release,
     *  driven by the parent via the `highlightedName` binding. */
    onCommit: (partName: string) => void;
    /** Right-click on the shield — discard, no swap. */
    onCancel: () => void;
    /** Bindable: name of the segment under the cursor, or null when
     *  inside the dead-zone. Parent reads this on T-release. */
    highlightedName?: string | null;
  }
  let {
    open,
    cursorX,
    cursorY,
    options,
    currentName,
    onCommit,
    onCancel,
    highlightedName = $bindable(null),
  }: Props = $props();

  // ── geometry ───────────────────────────────────────────────────────
  // Single source of truth — every layout offset (tile midpoint, centre
  // disc, dividers, ticks) derives from these. Pixels in TARGET_SIZE
  // space; a uniform `transform: scale()` on the container shrinks the
  // whole dial uniformly so internal SVG path math and HTML transforms
  // never have to re-derive on viewport change.
  const SIZE = 720;
  const CX = SIZE / 2;
  const CY = SIZE / 2;
  const OUTER_R = 320;
  const INNER_R = 168;
  const TILE_R = (OUTER_R + INNER_R) / 2;  // 244 — where tile icons sit
  const CENTER_R = INNER_R - 8;            // 160 — slight gap between
                                           // inner rim stroke and disc
  const TICK_INNER = OUTER_R + 4;          // outer ticks sit *outside*
  const TICK_OUTER = OUTER_R + 12;         // the rim, like clock hours
  const DEAD_ZONE = 44;

  // ── viewport fit ──────────────────────────────────────────────────
  // CEF inside KSP runs the page in DIP space (devicePixelRatio = 2 on
  // retina) — typical viewport is 960×600, not the 1920×1200 of the
  // physical framebuffer. A 720 px dial would overflow vertically.
  // Compute a uniform scale so the dial occupies at most 80% of the
  // smaller viewport dimension; cap at 1× so big monitors don't grow
  // the dial past its design size.
  const fitMargin = 0.80;  // 80% of viewport min dimension
  const margin = 16;       // post-scale viewport edge margin
  const scale = $derived(Math.min(
    1,
    (Math.min(window.innerWidth, window.innerHeight) * fitMargin) / SIZE,
  ));
  // Scaled on-screen footprint and dead-zone radius. The internal
  // geometry stays at SIZE — only the *visible* extent and the
  // cursor-distance threshold use this scaled value.
  const scaledHalf = $derived((SIZE / 2) * scale);
  const scaledDead = $derived(DEAD_ZONE * scale);

  // ── clamped centre ────────────────────────────────────────────────
  // The dial wants to spawn at the cursor, but if the cursor is too
  // close to a viewport edge the ring would clip. Slide the dial back
  // to fit, and ALSO re-anchor the angle math to this slid centre so
  // the segment under the cursor still matches the cursor's direction
  // from where the dial actually rendered.
  const ringCx = $derived(
    Math.max(scaledHalf + margin,
      Math.min(window.innerWidth - scaledHalf - margin, cursorX)),
  );
  const ringCy = $derived(
    Math.max(scaledHalf + margin,
      Math.min(window.innerHeight - scaledHalf - margin, cursorY)),
  );

  // ── segments ──────────────────────────────────────────────────────
  // First segment's midpoint is at 12 o'clock (-π/2). With N segments,
  // each occupies (2π / N) of arc. start/end angles bracket the
  // midpoint by ±π/N. ringPath builds the SVG annulus slice path.
  interface Segment {
    opt: KadPartCatalogEntry;
    i: number;
    midAngle: number;
    startAngle: number;
    tileX: number;
    tileY: number;
    path: string;
  }
  const segments = $derived<Segment[]>(
    options.map((opt, i) => {
      const n = Math.max(1, options.length);
      const halfArc = Math.PI / n;
      const midAngle = (i / n) * 2 * Math.PI - Math.PI / 2;
      const startAngle = midAngle - halfArc;
      const endAngle = midAngle + halfArc;
      return {
        opt, i, midAngle, startAngle,
        tileX: CX + TILE_R * Math.cos(midAngle),
        tileY: CY + TILE_R * Math.sin(midAngle),
        path: ringPath(CX, CY, INNER_R, OUTER_R, startAngle, endAngle),
      };
    }),
  );

  // SVG annulus slice. ri = inner radius, ro = outer, a0/a1 in radians.
  // M outer-start → arc to outer-end → L inner-end → arc back to
  // inner-start (sweep flag flipped for the inverse direction) → Z.
  function ringPath(
    cx: number, cy: number, ri: number, ro: number,
    a0: number, a1: number,
  ): string {
    const large = (a1 - a0) > Math.PI ? 1 : 0;
    const x0o = cx + ro * Math.cos(a0), y0o = cy + ro * Math.sin(a0);
    const x1o = cx + ro * Math.cos(a1), y1o = cy + ro * Math.sin(a1);
    const x0i = cx + ri * Math.cos(a0), y0i = cy + ri * Math.sin(a0);
    const x1i = cx + ri * Math.cos(a1), y1i = cy + ri * Math.sin(a1);
    return `M ${x0o} ${y0o}`
      + ` A ${ro} ${ro} 0 ${large} 1 ${x1o} ${y1o}`
      + ` L ${x1i} ${y1i}`
      + ` A ${ri} ${ri} 0 ${large} 0 ${x0i} ${y0i} Z`;
  }

  // ── highlight state ───────────────────────────────────────────────
  let highlightedIndex = $state<number | null>(null);
  const initialIndex = $derived(
    options.findIndex((o) => o.name === currentName),
  );
  $effect(() => {
    if (open) highlightedIndex = initialIndex >= 0 ? initialIndex : null;
  });
  $effect(() => {
    if (!open) { highlightedName = null; return; }
    highlightedName = highlightedIndex == null
      ? null
      : (options[highlightedIndex]?.name ?? null);
  });

  // ── mouse → segment ──────────────────────────────────────────────
  function onMouseMove(e: MouseEvent): void {
    if (!open) return;
    if (options.length === 0) return;
    const dx = e.clientX - ringCx;
    const dy = e.clientY - ringCy;
    // Dead-zone radius scales with the dial so the "settle" gesture
    // feels consistent across viewports — proportionally the same arc
    // of the ring's inner-empty region.
    if (dx * dx + dy * dy < scaledDead * scaledDead) return;
    // atan2 returns (-π, π]; shift so 0 maps to 12 o'clock (the centre
    // of segment 0), then normalise into [0, 2π) for the modulo index.
    let theta = Math.atan2(dy, dx) + Math.PI / 2;
    if (theta < 0) theta += 2 * Math.PI;
    highlightedIndex =
      Math.round((theta / (2 * Math.PI)) * options.length) % options.length;
  }

  function onContextMenu(e: MouseEvent): void {
    e.preventDefault();
    onCancel();
  }

  $effect(() => {
    if (!open) return;
    window.addEventListener('mousemove', onMouseMove);
    return () => window.removeEventListener('mousemove', onMouseMove);
  });

  // ── centre disc derivations ──────────────────────────────────────
  // What the centre disc shows. Three states:
  //   • hovered (cursor on a segment) → spec sheet for that part;
  //     hint reads "release T to swap" or "release T to keep" if the
  //     hover already matches the currently-held part.
  //   • dead-zone with a saved initial highlight → fall back to the
  //     held part's spec sheet so the disc isn't empty mid-open.
  //   • nothing at all → empty-state glyph + prompt.
  const focusEntry = $derived<KadPartCatalogEntry | null>(
    highlightedIndex != null ? options[highlightedIndex] ?? null : null,
  );
  const heldEntry = $derived<KadPartCatalogEntry | null>(
    options.find((o) => o.name === currentName) ?? null,
  );
  const centreEntry = $derived(focusEntry ?? heldEntry);
  const centreIsCurrent = $derived(
    centreEntry != null && centreEntry.name === currentName,
  );

  // ── formatters (mirror PartBrowser's style) ──────────────────────
  function fmtMass(t: number): string {
    if (t >= 10)  return t.toFixed(1) + ' t';
    if (t >= 0.1) return t.toFixed(2) + ' t';
    return Math.round(t * 1000) + ' kg';
  }
  function fmtCost(c: number): string {
    return Math.round(c).toLocaleString('en-US');
  }
  function fmtDiameter(d: number | null): string {
    if (d == null) return '—';
    return d.toFixed(d % 1 === 0 ? 0 : 3).replace(/\.?0+$/, '') + ' m';
  }
  function fmtResources(
    resources: readonly (readonly [string, number])[],
  ): string {
    if (!resources || resources.length === 0) return '';
    return resources
      .map(([name]) => name.replace(/([a-z])([A-Z])/g, '$1 $2'))
      .join(' · ');
  }
  function trimDesc(d: string, max: number): string {
    if (!d) return '';
    const t = d.trim().replace(/\s+/g, ' ');
    if (t.length <= max) return t;
    return t.slice(0, max - 1).replace(/\s\S*$/, '') + '…';
  }

  // ── container position (offset so its centre is at ringCx/Cy) ────
  // The container itself is fixed at SIZE × SIZE so internal SVG/HTML
  // math works in the same coordinate space at every viewport. A
  // single `transform: scale(...)` on the container shrinks the visual
  // assembly uniformly. transform-origin is centred, so the dial
  // shrinks toward (ringCx, ringCy) — position the container so its
  // unscaled centre lands there.
  const offsetLeft = $derived(ringCx - SIZE / 2);
  const offsetTop = $derived(ringCy - SIZE / 2);
</script>

{#if open}
  <!-- Fullscreen pointer trap. Slight gradient toward the dial — also
       acts as a vignette that draws the eye in. DG's HitTestAlpha
       reads any non-zero pixel as "owned by overlay", so the shield
       swallows KSP camera input even where it's nearly transparent. -->
  <!-- svelte-ignore a11y_click_events_have_key_events -->
  <!-- svelte-ignore a11y_no_static_element_interactions -->
  <div class="rm-shield"
       style={`--cx:${ringCx}px; --cy:${ringCy}px;`}
       oncontextmenu={onContextMenu}
       role="presentation"></div>

  <div
    class="rm"
    style={`left:${offsetLeft}px; top:${offsetTop}px;
            width:${SIZE}px; height:${SIZE}px;
            --rm-scale:${scale};`}
  >
    <svg width={SIZE} height={SIZE} viewBox="0 0 {SIZE} {SIZE}" class="rm__svg">
      <defs>
        <!-- Dial backplate: deep charcoal centre, slightly lifted toward
             the rim so the ring reads as a recessed dial face. -->
        <radialGradient id="rm-dial" cx="50%" cy="50%" r="50%">
          <stop offset="0%"   stop-color="rgba(10,13,18,0.92)" />
          <stop offset="68%"  stop-color="rgba(14,18,24,0.92)" />
          <stop offset="100%" stop-color="rgba(22,29,38,0.94)" />
        </radialGradient>
        <!-- Hot fill for the active segment: amber bleed inward, fading
             out before the inner rim so the centre disc stays clean. -->
        <radialGradient id="rm-hot" cx="50%" cy="50%" r="50%">
          <stop offset="46%"  stop-color="rgba(240,185,107,0.00)" />
          <stop offset="62%"  stop-color="rgba(240,185,107,0.10)" />
          <stop offset="82%"  stop-color="rgba(240,185,107,0.28)" />
          <stop offset="100%" stop-color="rgba(240,185,107,0.42)" />
        </radialGradient>
        <!-- Subtle inner-edge glow that bleeds from the dial's inner
             rim outward by ~12 px. Sits under everything; adds depth
             without competing with the active-segment hot fill. -->
        <radialGradient id="rm-inner-glow" cx="50%" cy="50%" r="50%">
          <stop offset="48%"  stop-color="rgba(108,197,238,0.18)" />
          <stop offset="52%"  stop-color="rgba(108,197,238,0.00)" />
        </radialGradient>
        <!-- Soft outer drop shadow — applied via filter on the dial. -->
        <filter id="rm-drop" x="-20%" y="-20%" width="140%" height="140%">
          <feGaussianBlur in="SourceAlpha" stdDeviation="14" />
          <feOffset dy="6" result="o" />
          <feComponentTransfer><feFuncA type="linear" slope="0.6"/></feComponentTransfer>
          <feMerge>
            <feMergeNode/>
            <feMergeNode in="SourceGraphic"/>
          </feMerge>
        </filter>
      </defs>

      <!-- Drop-shadowed dial assembly: the donut backplate plus the
           segment fills + dividers + rim strokes all under one filter
           so the shadow is consistent. -->
      <g filter="url(#rm-drop)">
        <!-- Backplate: full disc, then we punch the inner hole below
             with the segment fills sitting on top, but we want the
             rim's inner edge to be visible so we just leave the
             backplate as a circle and rely on the centre disc fill
             to cover its middle. -->
        <circle cx={CX} cy={CY} r={OUTER_R} fill="url(#rm-dial)" />
        <circle cx={CX} cy={CY} r={OUTER_R} fill="url(#rm-inner-glow)" />

        <!-- Per-segment fills. Default = transparent (the dial shows
             through). Active = amber hot gradient. Current = cyan tint
             so the player sees "you're holding this one". -->
        {#each segments as s, i (s.opt.name)}
          <path
            d={s.path}
            class="rm__seg"
            class:rm__seg--active={i === highlightedIndex}
            class:rm__seg--current={s.opt.name === currentName}
          />
        {/each}

        <!-- Segment dividers: thin cyan-dim radial lines at each
             startAngle, running from inner rim to outer rim. -->
        {#each segments as s (s.opt.name + '-div')}
          <line
            x1={CX + INNER_R * Math.cos(s.startAngle)}
            y1={CY + INNER_R * Math.sin(s.startAngle)}
            x2={CX + OUTER_R * Math.cos(s.startAngle)}
            y2={CY + OUTER_R * Math.sin(s.startAngle)}
            class="rm__divider"
          />
        {/each}

        <!-- Outer rim — main cyan-accent stroke. -->
        <circle cx={CX} cy={CY} r={OUTER_R} class="rm__rim rm__rim--outer" />
        <!-- Inner rim — slightly dimmer; provides the edge between
             ring and centre disc. -->
        <circle cx={CX} cy={CY} r={INNER_R} class="rm__rim rm__rim--inner" />

        <!-- Tick marks at each segment boundary, sitting outside the
             outer rim like an instrument's index marks. -->
        {#each segments as s (s.opt.name + '-tick')}
          <line
            x1={CX + TICK_INNER * Math.cos(s.startAngle)}
            y1={CY + TICK_INNER * Math.sin(s.startAngle)}
            x2={CX + TICK_OUTER * Math.cos(s.startAngle)}
            y2={CY + TICK_OUTER * Math.sin(s.startAngle)}
            class="rm__tick"
          />
        {/each}

        <!-- Compass indicator: tiny amber triangle outside 12 o'clock
             pointing inward. Marks "segment 0 lives here" and gives
             the otherwise-symmetric dial a clear top reference. -->
        <polygon
          points={`${CX},${CY - OUTER_R - 4} ${CX - 7},${CY - OUTER_R - 18} ${CX + 7},${CY - OUTER_R - 18}`}
          class="rm__compass"
        />
      </g>
    </svg>

    <!-- Per-segment HTML overlays. Anchored at each segment's TILE_R
         midpoint and held upright (no rotation) so titles stay readable
         regardless of which side of the dial they're on. -->
    {#each segments as s, i (s.opt.name)}
      {@const active = i === highlightedIndex}
      {@const isCurrent = s.opt.name === currentName}
      <button
        type="button"
        class="rm__tile"
        class:rm__tile--active={active}
        class:rm__tile--current={isCurrent}
        style={`--tx:${s.tileX}px; --ty:${s.tileY}px;
                animation-delay:${i * 18}ms;`}
        onclick={() => onCommit(s.opt.name)}
      >
        <span class="rm__tile-icon">
          {#if s.opt.iconBase64}
            <img src={`data:image/png;base64,${s.opt.iconBase64}`} alt="" />
          {/if}
          {#if isCurrent}
            <span class="rm__tile-dot" aria-label="currently held"></span>
          {/if}
        </span>
        <span class="rm__tile-label">{s.opt.title}</span>
      </button>
    {/each}

    <!-- Centre disc — live spec sheet for the currently-hovered (or,
         when nothing is hovered, currently-held) part. -->
    <div class="rm__centre"
         style={`width:${CENTER_R * 2}px; height:${CENTER_R * 2}px;`}>
      {#if centreEntry}
        {@const e = centreEntry}
        <div class="rm__centre-inner">
          <div class="rm__centre-bucket">
            {e.category} · {e.minorGroup}
          </div>
          <div class="rm__centre-icon">
            {#if e.iconBase64}
              <img src={`data:image/png;base64,${e.iconBase64}`} alt="" />
            {/if}
          </div>
          <h2 class="rm__centre-title">{e.title}</h2>
          {#if e.majorGroup}
            <div class="rm__centre-major">{e.majorGroup}</div>
          {/if}
          <dl class="rm__centre-stats">
            <div><dt>mass</dt><dd>{fmtMass(e.mass)}</dd></div>
            <div><dt>cost</dt><dd>{fmtCost(e.cost)}<span class="rm__centre-unit"> √</span></dd></div>
            <div><dt>size</dt><dd>{fmtDiameter(e.diameterM)}</dd></div>
          </dl>
          {#if e.resources.length > 0}
            <div class="rm__centre-res">{fmtResources(e.resources)}</div>
          {/if}
          {#if e.description}
            <p class="rm__centre-desc">{trimDesc(e.description, 110)}</p>
          {/if}
          <div class="rm__centre-hint"
               class:rm__centre-hint--keep={centreIsCurrent}>
            {centreIsCurrent ? 'release · keep holding' : 'release · swap to this'}
          </div>
        </div>
      {:else}
        <div class="rm__centre-inner rm__centre-inner--empty">
          <div class="rm__centre-empty-glyph">
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="0.8">
              <circle cx="12" cy="12" r="9.5"/>
              <line x1="12" y1="0" x2="12" y2="24" stroke-dasharray="0.5 2"/>
              <line x1="0" y1="12" x2="24" y2="12" stroke-dasharray="0.5 2"/>
              <circle cx="12" cy="12" r="1" fill="currentColor"/>
            </svg>
          </div>
          <div class="rm__centre-empty-text">
            move cursor<br/>release to cancel
          </div>
        </div>
      {/if}
    </div>
  </div>
{/if}

<style>
  /* ── shield ─────────────────────────────────────────────────────
     A subtle radial vignette centred on the dial. The visible dim
     draws focus inward but stays restrained — KSP's craft is still
     readable through it. Non-zero alpha everywhere so DG's HitTest
     swallows clicks. */
  .rm-shield {
    position: fixed; inset: 0; z-index: 60;
    pointer-events: auto;
    background:
      radial-gradient(
        circle at var(--cx, 50%) var(--cy, 50%),
        rgba(10, 13, 18, 0.10) 0,
        rgba(10, 13, 18, 0.48) 360px,
        rgba(10, 13, 18, 0.62) 100%
      );
    backdrop-filter: blur(1.5px);
    -webkit-backdrop-filter: blur(1.5px);
    animation: rm-fade 120ms ease-out both;
  }

  /* ── dial container ────────────────────────────────────────────
     Fixed-size SIZE × SIZE square positioned so its centre lands at
     the viewport midpoint. A uniform `transform: scale(--rm-scale)`
     shrinks the assembly to fit the viewport at ≤80% of its smaller
     dimension. transform-origin defaults to 50% 50%, so the dial
     shrinks toward its own centre and stays aligned with the
     position derived in script. The pop-in keyframes compose on top
     of the fit scale — see rm-pop below. */
  .rm {
    position: fixed; z-index: 61;
    pointer-events: auto;
    transform: scale(var(--rm-scale, 1));
    animation: rm-pop 220ms cubic-bezier(0.16, 0.84, 0.32, 1) both;
  }
  .rm__svg {
    position: absolute; left: 0; top: 0;
    overflow: visible;  /* compass tick + tick marks live outside */
  }

  /* ── ring segments ─────────────────────────────────────────────
     The path itself is the click-target *and* the visual fill.
     Default fill is transparent so the dial backplate shows through;
     active = amber gradient; current = cyan tint. */
  .rm__seg {
    fill: rgba(0, 0, 0, 0);
    stroke: none;
    transition: fill 90ms ease-out;
  }
  .rm__seg--current { fill: rgba(108, 197, 238, 0.08); }
  .rm__seg--active  {
    fill: url(#rm-hot);
    /* When both current AND active, the amber should win — it's the
       *will-commit* signal, not the *currently-holding* signal. */
  }

  /* Dividers + ticks share a colour family but different weights —
     dividers are inside the ring (read as structure), ticks sit
     outside (read as scale). */
  .rm__divider {
    stroke: rgba(108, 197, 238, 0.22);
    stroke-width: 1;
  }
  .rm__tick {
    stroke: rgba(108, 197, 238, 0.55);
    stroke-width: 1.5;
    stroke-linecap: round;
  }
  .rm__rim {
    fill: none;
    stroke: rgba(108, 197, 238, 0.40);
  }
  .rm__rim--outer { stroke-width: 1.6; }
  .rm__rim--inner { stroke-width: 1.2; opacity: 0.78; }
  .rm__compass {
    fill: rgba(240, 185, 107, 0.95);
    stroke: rgba(240, 185, 107, 0.40);
    stroke-width: 0.8;
  }

  /* ── tile content (icon + multi-line title) ────────────────────
     Positioned absolutely at the SVG-derived (tx, ty). Translate by
     -50% so (tx, ty) is the visual centre of the chip. Pointer
     events disabled here — segment selection runs through mousemove
     polar math against the ring; the button still receives click
     for the secondary commit path. */
  .rm__tile {
    position: absolute;
    left: 0; top: 0;
    transform: translate(calc(var(--tx) - 50%), calc(var(--ty) - 50%));
    width: 132px;
    display: flex; flex-direction: column; align-items: center;
    gap: 8px;
    padding: 8px 4px 6px;
    background: transparent;
    border: none;
    color: var(--text-2);
    font: inherit; cursor: pointer;
    opacity: 0;
    animation: rm-tile-in 280ms cubic-bezier(0.2, 0.7, 0.2, 1) both;
    pointer-events: auto;
  }
  .rm__tile-icon {
    position: relative;
    width: 56px; height: 56px;
    display: inline-flex; align-items: center; justify-content: center;
    background: linear-gradient(180deg,
      rgba(20, 26, 34, 0.96), rgba(10, 13, 18, 0.92));
    border: 1px solid rgba(108, 197, 238, 0.18);
    box-shadow:
      inset 0 1px 0 0 rgba(255, 255, 255, 0.04),
      0 2px 8px -2px rgba(0, 0, 0, 0.6);
    clip-path: polygon(
      8px 0, calc(100% - 8px) 0,
      100% 8px, 100% calc(100% - 8px),
      calc(100% - 8px) 100%, 8px 100%,
      0 calc(100% - 8px), 0 8px);
    transition: border-color 120ms ease-out, transform 120ms ease-out;
  }
  .rm__tile-icon img {
    width: 48px; height: 48px;
    object-fit: contain;
    filter: saturate(0.92);
  }
  /* Tiny cyan dot at top-right of the currently-held tile. Reads as
     a "you are here" marker — different vocabulary from the warm
     active state so the two never compete. */
  .rm__tile-dot {
    position: absolute;
    top: 4px; right: 4px;
    width: 6px; height: 6px;
    background: var(--accent);
    border-radius: 50%;
    box-shadow: 0 0 6px var(--accent);
  }
  .rm__tile-label {
    font-family: 'IBM Plex Sans Condensed', 'IBM Plex Sans', sans-serif;
    font-size: 11.5px;
    font-weight: 500;
    letter-spacing: 0.04em;
    text-align: center;
    line-height: 1.18;
    color: var(--text-2);
    /* Up to three lines, then ellipsis. */
    display: -webkit-box;
    -webkit-line-clamp: 3;
    line-clamp: 3;
    -webkit-box-orient: vertical;
    overflow: hidden;
    max-width: 120px;
    text-wrap: balance;
  }
  .rm__tile--current .rm__tile-icon { border-color: rgba(108, 197, 238, 0.55); }
  .rm__tile--current .rm__tile-label { color: var(--text-1); }
  .rm__tile--active .rm__tile-icon {
    border-color: rgba(240, 185, 107, 0.85);
    transform: translateY(-2px);
    box-shadow:
      inset 0 1px 0 0 rgba(255, 255, 255, 0.06),
      0 6px 18px -4px rgba(240, 185, 107, 0.45),
      0 0 0 1px rgba(240, 185, 107, 0.55);
  }
  .rm__tile--active .rm__tile-label {
    color: var(--warm);
    font-weight: 600;
  }
  .rm__tile--active .rm__tile-icon img {
    filter: saturate(1.05) brightness(1.04);
  }

  /* ── centre disc ───────────────────────────────────────────────
     Sits inside the inner rim of the dial. Fixed dimensions
     (CENTER_R * 2 = 320 px); content inside is a vertical stack
     with the icon up top, title below, stats grid, resource line,
     description, and a release-hint footer. */
  .rm__centre {
    position: absolute;
    left: 50%; top: 50%;
    transform: translate(-50%, -50%);
    border-radius: 50%;
    background:
      radial-gradient(circle at 50% 38%,
        rgba(20, 26, 34, 0.96) 0%,
        rgba(11, 14, 19, 0.96) 70%,
        rgba(8, 10, 14, 0.96) 100%);
    box-shadow:
      inset 0 0 0 1px rgba(108, 197, 238, 0.35),
      inset 0 0 0 2px rgba(0, 0, 0, 0.55),
      inset 0 0 28px -4px rgba(0, 0, 0, 0.7),
      0 0 24px -4px rgba(0, 0, 0, 0.55);
    color: var(--text-1);
    overflow: hidden;
    /* Soft cross-fade for the *content*, not the disc itself — the
       disc stays put; only what's inside changes per highlight. */
  }
  .rm__centre-inner {
    width: 100%; height: 100%;
    padding: 26px 30px 22px;
    display: flex; flex-direction: column;
    align-items: center;
    text-align: center;
    box-sizing: border-box;
    animation: rm-fade 120ms ease-out both;
  }
  .rm__centre-bucket {
    font-family: 'IBM Plex Mono', monospace;
    font-size: 9.5px; font-weight: 500;
    letter-spacing: 0.22em; text-transform: uppercase;
    color: var(--accent);
    opacity: 0.8;
    margin-bottom: 6px;
  }
  .rm__centre-icon {
    width: 84px; height: 84px;
    display: inline-flex; align-items: center; justify-content: center;
    background: rgba(0, 0, 0, 0.35);
    border: 1px solid rgba(108, 197, 238, 0.22);
    clip-path: polygon(
      9px 0, calc(100% - 9px) 0,
      100% 9px, 100% calc(100% - 9px),
      calc(100% - 9px) 100%, 9px 100%,
      0 calc(100% - 9px), 0 9px);
    margin-bottom: 10px;
  }
  .rm__centre-icon img { width: 76px; height: 76px; object-fit: contain; }
  .rm__centre-title {
    margin: 0;
    font-family: 'IBM Plex Sans Condensed', 'IBM Plex Sans', sans-serif;
    font-size: 20px; font-weight: 600;
    letter-spacing: -0.005em;
    line-height: 1.12;
    color: var(--warm);
    max-width: 240px;
    text-wrap: balance;
  }
  .rm__centre-major {
    margin-top: 4px;
    font-family: 'IBM Plex Sans Condensed', 'IBM Plex Sans', sans-serif;
    font-size: 11.5px; font-weight: 500;
    letter-spacing: 0.06em;
    color: var(--text-2);
    opacity: 0.85;
  }
  .rm__centre-stats {
    margin: 14px 0 0;
    display: grid;
    grid-template-columns: repeat(3, auto);
    column-gap: 22px;
    row-gap: 0;
    align-items: baseline;
    justify-content: center;
  }
  .rm__centre-stats > div {
    display: flex; flex-direction: column; align-items: center; gap: 2px;
  }
  .rm__centre-stats dt {
    font-family: 'IBM Plex Mono', monospace;
    font-size: 8.5px;
    letter-spacing: 0.22em;
    text-transform: uppercase;
    color: var(--text-3);
    margin: 0;
  }
  .rm__centre-stats dd {
    margin: 0;
    font-family: 'IBM Plex Mono', monospace;
    font-size: 13px;
    color: var(--text-1);
    letter-spacing: 0.02em;
  }
  .rm__centre-unit {
    color: var(--text-3);
    font-size: 11px;
    margin-left: 1px;
  }
  .rm__centre-res {
    margin-top: 10px;
    font-family: 'IBM Plex Mono', monospace;
    font-size: 10px;
    letter-spacing: 0.18em;
    text-transform: uppercase;
    color: var(--accent);
    opacity: 0.85;
  }
  .rm__centre-desc {
    margin: 9px 0 0;
    font-family: 'IBM Plex Sans Condensed', 'IBM Plex Sans', sans-serif;
    font-size: 11.5px;
    line-height: 1.36;
    color: var(--text-3);
    max-width: 230px;
    /* No more than two lines of description; the rest is trimmed
       upstream via trimDesc so we don't drop mid-word in CSS. */
    display: -webkit-box;
    -webkit-line-clamp: 2;
    line-clamp: 2;
    -webkit-box-orient: vertical;
    overflow: hidden;
  }
  .rm__centre-hint {
    margin-top: auto;
    padding-top: 10px;
    font-family: 'IBM Plex Mono', monospace;
    font-size: 9.5px;
    letter-spacing: 0.28em;
    text-transform: uppercase;
    color: var(--warm);
    opacity: 0.92;
  }
  .rm__centre-hint--keep { color: var(--accent); opacity: 0.85; }

  .rm__centre-inner--empty {
    justify-content: center;
    gap: 14px;
  }
  .rm__centre-empty-glyph {
    width: 70px; height: 70px;
    color: var(--accent);
    opacity: 0.45;
  }
  .rm__centre-empty-glyph :global(svg) { width: 100%; height: 100%; }
  .rm__centre-empty-text {
    font-family: 'IBM Plex Mono', monospace;
    font-size: 10px;
    letter-spacing: 0.22em;
    text-transform: uppercase;
    color: var(--text-3);
    line-height: 1.7;
  }

  /* ── animations ────────────────────────────────────────────────
     Restraint on motion — the player sees this for ~1 s per use, so
     opens are punchy and content cross-fades are short. No idle
     ambient animation that would compete with the cursor's selection
     feedback. */
  @keyframes rm-fade {
    from { opacity: 0; }
    to   { opacity: 1; }
  }
  @keyframes rm-pop {
    /* Composes the viewport-fit scale with an additional pop factor.
       Without the calc() the keyframe's `transform: scale(1)` would
       override the inline `transform: scale(--rm-scale)` and the
       dial would jump to its full intrinsic size mid-animation. */
    from { opacity: 0; transform: scale(calc(var(--rm-scale, 1) * 0.86)); }
    to   { opacity: 1; transform: scale(var(--rm-scale, 1)); }
  }
  @keyframes rm-tile-in {
    from { opacity: 0; transform: translate(calc(var(--tx) - 50%), calc(var(--ty) - 50% + 6px)); }
    to   { opacity: 1; transform: translate(calc(var(--tx) - 50%), calc(var(--ty) - 50%)); }
  }
</style>
