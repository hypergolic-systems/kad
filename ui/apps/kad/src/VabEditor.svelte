<script lang="ts">
  // KAD VAB editor — round-1 layout pass.
  //
  // Aesthetic: "Hangar Console" — vintage aerospace mission-control crossed
  // with modern CAD precision. Charcoal base, hairline rules, cool cyan
  // chrome with a warm amber accent reserved for selection / live signals.
  //
  // Composition:
  //   header (32px) — brand · breadcrumb · technical readouts (SCENE/SCALE/UTC)
  //   middle        — transparent; KSP scene shows through. Two floats inhabit it:
  //                     • feature-tree panel (top-left)
  //                     • tool rail (top-right, slim)
  //                   plus a bottom-right selection inspector and a centred datum.
  //   status (24px) — link status · craft stats · build version
  //
  // Everything beyond the bars floats — there are no full-height side columns.
  // That gives the viewport the whole width except for ~340px on the left
  // and ~48px on the right, which is what the user asked for.

  // ── types ──────────────────────────────────────────────────────────────
  type PartClass = 'pod' | 'tank' | 'engine' | 'srb' | 'decoupler';
  type AttachLabel = 'TOP' | 'BOT' | 'RAD-L' | 'RAD-R' | 'STK-0' | 'STK-1';

  interface PartNode {
    id: string;
    name: string;
    cls: PartClass;
    mass?: number;
    attachedVia?: AttachLabel;
    children?: PartNode[];
  }

  // ── mock craft ─────────────────────────────────────────────────────────
  const craft: PartNode = {
    id: 'MK1-POD-0001',
    name: 'Mk1 Command Pod',
    cls: 'pod',
    mass: 0.84,
    children: [
      {
        id: 'FL-T400-0142',
        name: 'FL-T400 Fuel Tank',
        cls: 'tank',
        mass: 2.25,
        attachedVia: 'BOT',
        children: [
          {
            id: 'LV-T45-2031',
            name: 'LV-T45 “Swivel”',
            cls: 'engine',
            mass: 1.50,
            attachedVia: 'BOT',
          },
        ],
      },
      {
        id: 'TR-18A-0007',
        name: 'TR-18A Stack Decoupler',
        cls: 'decoupler',
        mass: 0.05,
        attachedVia: 'RAD-L',
        children: [
          {
            id: 'BACC-0088',
            name: 'BACC “Thumper” SRB',
            cls: 'srb',
            mass: 7.65,
            attachedVia: 'STK-0',
          },
        ],
      },
      {
        id: 'TR-18A-0008',
        name: 'TR-18A Stack Decoupler',
        cls: 'decoupler',
        mass: 0.05,
        attachedVia: 'RAD-R',
        children: [
          {
            id: 'BACC-0089',
            name: 'BACC “Thumper” SRB',
            cls: 'srb',
            mass: 7.65,
            attachedVia: 'STK-0',
          },
        ],
      },
    ],
  };

  // ── flatten the tree into rows so each one can render its own guides ──
  interface Row {
    part: PartNode;
    depth: number;
    isLast: boolean;
    ancestorsLast: boolean[]; // length === depth; for each ancestor, was it
                              // the last child of its parent? (controls
                              // whether that ancestor's vertical guide
                              // continues past this row)
  }

  function flatten(
    node: PartNode,
    depth = 0,
    isLast = true,
    ancestorsLast: boolean[] = [],
  ): Row[] {
    const out: Row[] = [{ part: node, depth, isLast, ancestorsLast }];
    const childAncestors = depth === 0 ? [] : [...ancestorsLast, isLast];
    const kids = node.children ?? [];
    kids.forEach((kid, i) => {
      out.push(...flatten(kid, depth + 1, i === kids.length - 1, childAncestors));
    });
    return out;
  }

  const rows = flatten(craft);

  // ── selection / inspector ──────────────────────────────────────────────
  let selectedId = $state<string>('FL-T400-0142');

  function findNode(root: PartNode, id: string): PartNode | undefined {
    if (root.id === id) return root;
    for (const k of root.children ?? []) {
      const f = findNode(k, id);
      if (f) return f;
    }
    return undefined;
  }
  const selected = $derived(findNode(craft, selectedId));

  // ── totals ─────────────────────────────────────────────────────────────
  function sumMass(n: PartNode): number {
    return (n.mass ?? 0) + (n.children ?? []).reduce((s, k) => s + sumMass(k), 0);
  }
  function countParts(n: PartNode): number {
    return 1 + (n.children ?? []).reduce((s, k) => s + countParts(k), 0);
  }
  const totalMass = sumMass(craft);
  const totalParts = countParts(craft);

  // ── live UTC clock for the header ──────────────────────────────────────
  let now = $state(new Date());
  $effect(() => {
    const t = setInterval(() => { now = new Date(); }, 1000);
    return () => clearInterval(t);
  });
  function fmtClock(d: Date): string {
    return d.toISOString().substring(11, 19);
  }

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
    }
  }

  // ── tool rail icons ────────────────────────────────────────────────────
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
</script>

<div class="kad">
  <!-- ── TOP BAR ─────────────────────────────────────────────────── -->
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
      <span class="crumbs__cur">craft · 01</span>
      <span class="crumbs__lock" title="Document is auto-saved">◉ live</span>
    </nav>

    <div class="metrics">
      <span class="metric">
        <em>SCENE</em>
        <strong>EDITOR / VAB</strong>
      </span>
      <span class="metric">
        <em>SCALE</em>
        <strong>×5.000</strong>
      </span>
      <span class="metric metric--clock">
        <em>UTC</em>
        <strong>{fmtClock(now)}</strong>
      </span>
    </div>
  </header>

  <!-- ── MIDDLE (transparent; floats live here) ─────────────────── -->
  <div class="stage">
    <!-- Centred datum / origin marker. Sits at the editor coordinate
         origin and gives the viewport a sense of reference frame. -->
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

    <!-- ── FEATURE TREE (floats top-left, dockable) ───────────── -->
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
        <span>1 root</span>
        <span class="win__meta-dot">·</span>
        <span>{totalMass.toFixed(2)} t</span>
        <span class="win__meta-dot">·</span>
        <span>×5.000</span>
      </div>

      <ol class="rows" role="tree">
        {#each rows as row, i (row.part.id)}
          <li
            class="row"
            class:row--selected={row.part.id === selectedId}
            style="--row-i: {i};"
            role="treeitem"
            aria-selected={row.part.id === selectedId}
          >
            <span class="row__rail">
              {#each row.ancestorsLast as last, j (j)}
                <span class="rail-col" class:rail-col--cont={!last}></span>
              {/each}
              {#if row.depth > 0}
                <span
                  class="elbow"
                  class:elbow--last={row.isLast}
                >
                  <span class="elbow__horiz"></span>
                  {#if row.part.attachedVia}
                    <span class="attach">{row.part.attachedVia}</span>
                  {/if}
                </span>
              {/if}
            </span>

            <button
              type="button"
              class="chip"
              onclick={() => (selectedId = row.part.id)}
            >
              <span class="chip__glyph" aria-hidden="true">{@html glyph(row.part.cls)}</span>
              <span class="chip__name">{row.part.name}</span>
              <span class="chip__cls">{row.part.cls}</span>
              <span class="chip__id">{row.part.id}</span>
            </button>
          </li>
        {/each}
      </ol>

      <footer class="win__foot">
        <span>⌥↑↓ reorder</span>
        <span class="win__foot-dot">·</span>
        <span>⌘F find</span>
        <span class="win__foot-dot">·</span>
        <span>↵ open</span>
      </footer>
    </section>

    <!-- ── TOOL RAIL (floats top-right) ──────────────────────── -->
    <aside class="rail" aria-label="Tools">
      {#each tools as tool (tool.id)}
        <button
          type="button"
          class="rail__btn"
          class:rail__btn--on={tool.active}
          aria-label={tool.label}
        >
          <span class="rail__icon" aria-hidden="true">{@html tool.icon}</span>
          <span class="rail__lbl">{tool.label}</span>
        </button>
        {#if tool.id === 'select' || tool.id === 'symmetry' || tool.id === 'redo'}
          <span class="rail__divider" aria-hidden="true"></span>
        {/if}
      {/each}
    </aside>

    <!-- ── SELECTION INSPECTOR (floats bottom-right, dockable) ─ -->
    {#if selected}
      <aside class="win win--inspector" aria-label="Selection">
        <header class="win__title" data-dock="right">
          <span class="win__grip" aria-hidden="true">
            <span></span><span></span><span></span><span></span>
          </span>
          <span class="win__name">
            <span class="win__name-tag win__name-tag--warm">SEL</span>
            <span class="win__name-text inspector__title-name">{selected.name}</span>
          </span>
          <span class="win__chips">
            <button type="button" class="win__dock" aria-label="Dock left">
              <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1"><rect x="0.5" y="0.5" width="9" height="9"/><rect x="0.5" y="0.5" width="3" height="9" fill="currentColor"/></svg>
            </button>
            <button type="button" class="win__dock win__dock--on" aria-label="Float">
              <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1"><rect x="0.5" y="0.5" width="9" height="9"/></svg>
            </button>
            <button type="button" class="win__dock" aria-label="Dock right">
              <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1"><rect x="0.5" y="0.5" width="9" height="9"/><rect x="6.5" y="0.5" width="3" height="9" fill="currentColor"/></svg>
            </button>
            <span class="win__sep"></span>
            <button type="button" class="win__btn" aria-label="Collapse">
              <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1.2" stroke-linecap="round"><polyline points="2,3.5 5,6.5 8,3.5"/></svg>
            </button>
            <button type="button" class="win__btn" aria-label="Close">
              <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1.2" stroke-linecap="round"><line x1="2.5" y1="2.5" x2="7.5" y2="7.5"/><line x1="7.5" y1="2.5" x2="2.5" y2="7.5"/></svg>
            </button>
          </span>
        </header>

        <div class="inspector__id-row">
          <span class="inspector__id">{selected.id}</span>
          <span class="inspector__class">{selected.cls.toUpperCase()}</span>
        </div>

        <dl class="inspector__data">
          <div><dt>mass</dt><dd>{(selected.mass ?? 0).toFixed(2)} t</dd></div>
          <div><dt>attach</dt><dd>{selected.attachedVia ?? '— (root)'}</dd></div>
          <div><dt>origin</dt><dd class="inspector__num">0.000  1.250  0.000</dd></div>
          <div><dt>euler</dt><dd class="inspector__num">0.0°  0.0°  0.0°</dd></div>
        </dl>
      </aside>
    {/if}
  </div>

  <!-- ── STATUS BAR ──────────────────────────────────────────────── -->
  <footer class="bar bar--bot">
    <span class="link" title="Link to host">
      <span class="link__dot"></span>
      <span>KSP 1.12.5</span>
      <span class="link__sep">·</span>
      <span>linked</span>
    </span>

    <div class="stats">
      <span class="stat"><em>parts</em><strong>{totalParts}</strong></span>
      <span class="stat"><em>mass</em><strong>{totalMass.toFixed(2)} t</strong></span>
      <span class="stat"><em>Δv</em><strong>1 840 m/s</strong></span>
      <span class="stat"><em>twr</em><strong>1.42</strong></span>
    </div>

    <span class="ver">
      <span>kad</span>
      <span class="ver__num">v0.0.0-α1</span>
      <span class="ver__sep">·</span>
      <span>interior ×5.000</span>
    </span>
  </footer>
</div>

<style>
  /* Fonts: IBM Plex Sans (body), Plex Sans Condensed (headers),
     Plex Mono (IDs, numbers, technical labels). The mainframe-era
     family gives the whole UI a mission-control gravitas without
     resorting to the obvious "terminal font". */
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

    --text-1: #d9e1ea;
    --text-2: #8a96a4;
    --text-3: #5a6573;

    --accent:        #6cc5ee;
    --accent-dim:    rgba(108, 197, 238, 0.35);
    --accent-bg:     rgba(108, 197, 238, 0.06);

    --warm:          #f0b96b;
    --warm-bg:       rgba(240, 185, 107, 0.08);
    --warm-bg-strong:rgba(240, 185, 107, 0.14);
  }

  /* Shell — transparent overlay; only the bars and floats are visible
     and grab input. Everything else passes through to the KSP scene. */
  .kad {
    position: fixed;
    inset: 0;
    display: grid;
    grid-template-rows: 32px 1fr 24px;
    color: var(--text-1);
    font-family: 'IBM Plex Sans', sans-serif;
    font-size: 12px;
    line-height: 1.4;
    pointer-events: none;
    -webkit-font-smoothing: antialiased;
    text-rendering: geometricPrecision;
  }
  .kad > * { pointer-events: auto; }
  .stage { pointer-events: none; position: relative; }
  .stage > * { pointer-events: auto; }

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
  .bar--bot {
    height: 24px;
    padding: 0 14px;
    gap: 16px;
    border-top: 1px solid var(--rule-1);
    box-shadow: 0 -1px 0 0 var(--rule-0);
    font-size: 11px;
    animation: fade-in 220ms ease 240ms both;
  }

  /* brand */
  .brand {
    display: flex;
    align-items: center;
    gap: 8px;
    flex: 0 0 auto;
    color: var(--accent);
  }
  .brand__mark { width: 14px; height: 14px; opacity: 0.95; }
  .brand__name {
    font-family: 'IBM Plex Mono', monospace;
    font-weight: 600;
    font-size: 12px;
    letter-spacing: 0.18em;
    color: var(--accent);
  }
  .brand__sub {
    font-size: 11px;
    color: var(--text-3);
    letter-spacing: 0.04em;
    padding-left: 8px;
    border-left: 1px solid var(--rule-2);
    margin-left: 2px;
  }

  /* breadcrumb */
  .crumbs {
    display: flex;
    align-items: center;
    gap: 8px;
    flex: 1 1 auto;
    color: var(--text-2);
    font-family: 'IBM Plex Mono', monospace;
    font-size: 11px;
    letter-spacing: 0.02em;
  }
  .crumbs__sep { color: var(--text-3); opacity: 0.65; }
  .crumbs__cur { color: var(--text-1); }
  .crumbs__lock {
    margin-left: auto;
    padding: 1px 6px;
    border: 1px solid var(--rule-2);
    border-radius: 2px;
    color: var(--warm);
    font-size: 10px;
    letter-spacing: 0.1em;
    text-transform: uppercase;
  }

  /* metrics chips on the right of the top bar */
  .metrics {
    display: flex;
    gap: 14px;
    flex: 0 0 auto;
  }
  .metric {
    display: inline-flex;
    align-items: baseline;
    gap: 6px;
    font-family: 'IBM Plex Mono', monospace;
  }
  .metric em {
    font-style: normal;
    font-size: 9px;
    letter-spacing: 0.15em;
    color: var(--text-3);
    text-transform: uppercase;
  }
  .metric strong {
    font-weight: 500;
    font-size: 11px;
    color: var(--text-1);
  }
  .metric--clock strong { color: var(--accent); }

  /* status bar pieces */
  .link {
    display: inline-flex;
    align-items: center;
    gap: 6px;
    font-family: 'IBM Plex Mono', monospace;
    color: var(--text-2);
    font-size: 10px;
    letter-spacing: 0.06em;
    text-transform: uppercase;
  }
  .link__dot {
    width: 6px; height: 6px; border-radius: 50%;
    background: var(--warm);
    box-shadow: 0 0 6px var(--warm);
    animation: pulse 2.4s ease-in-out infinite;
  }
  .link__sep { color: var(--text-3); }
  .stats {
    display: flex;
    gap: 14px;
    flex: 1 1 auto;
    justify-content: center;
  }
  .stat {
    display: inline-flex;
    align-items: baseline;
    gap: 5px;
    font-family: 'IBM Plex Mono', monospace;
  }
  .stat em {
    font-style: normal;
    font-size: 9px;
    color: var(--text-3);
    letter-spacing: 0.1em;
    text-transform: uppercase;
  }
  .stat strong {
    font-weight: 500;
    font-size: 11px;
    color: var(--text-1);
  }
  .ver {
    display: inline-flex;
    gap: 6px;
    align-items: baseline;
    font-family: 'IBM Plex Mono', monospace;
    font-size: 10px;
    color: var(--text-3);
    letter-spacing: 0.04em;
  }
  .ver__num { color: var(--text-2); }
  .ver__sep { opacity: 0.6; }

  /* ── DATUM / ORIGIN MARKER ───────────────────────────────────── */
  .datum {
    position: absolute;
    left: 50%; top: 50%;
    transform: translate(-50%, -50%);
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 4px;
    color: var(--accent);
    opacity: 0.22;
    pointer-events: none;
    user-select: none;
    animation: fade-in 600ms ease 400ms both;
  }
  .datum svg { width: 36px; height: 36px; }
  .datum__lbl {
    display: flex;
    flex-direction: column;
    align-items: center;
    font-family: 'IBM Plex Mono', monospace;
    font-size: 9px;
    letter-spacing: 0.18em;
    text-transform: uppercase;
    text-align: center;
    line-height: 1.5;
  }
  .datum__nums { letter-spacing: 0.1em; opacity: 0.85; }

  /* ── DOCKABLE WINDOW (shared frame for tree + inspector) ───── */
  .win {
    position: absolute;
    display: flex;
    flex-direction: column;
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

  /* docked-to-left window has a flush left edge + a notched
     bottom-right corner. The dock indicator (vertical accent
     stripe) anchors it to the edge it's docked against. */
  .win--tree {
    top: 14px; left: 0;
    width: 320px;
    max-height: calc(100% - 28px);
    border-left: none;
    clip-path: polygon(
      0 0,
      100% 0,
      100% calc(100% - 10px),
      calc(100% - 10px) 100%,
      0 100%
    );
    animation: panel-in-left 360ms cubic-bezier(0.2, 0.7, 0.2, 1) both;
  }
  .win--tree::before {
    /* dock-anchor stripe — visually pins the window to the left edge */
    content: '';
    position: absolute;
    left: 0; top: 0; bottom: 0;
    width: 2px;
    background: var(--accent);
    opacity: 0.55;
  }

  .win--inspector {
    right: 76px;
    bottom: 14px;
    width: 300px;
    /* this one is floating (not docked) — sits free in the
       bottom-right and has notched corners on two sides */
    clip-path: polygon(
      10px 0,
      100% 0,
      100% calc(100% - 10px),
      calc(100% - 10px) 100%,
      0 100%,
      0 10px
    );
    animation: panel-in-right 360ms cubic-bezier(0.2, 0.7, 0.2, 1) 200ms both;
  }

  /* ── WINDOW TITLE BAR ───────────────────────────────────────── */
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
  }
  .win__title:active { cursor: grabbing; }

  /* drag grip — four short hash lines, like an aerospace doc handle */
  .win__grip {
    display: inline-flex;
    flex-direction: column;
    gap: 2px;
    padding-right: 4px;
    border-right: 1px solid var(--rule-2);
    height: 12px;
    justify-content: center;
  }
  .win__grip span {
    display: block;
    width: 9px;
    height: 0;
    border-top: 1px solid var(--rule-3);
  }

  .win__name {
    flex: 1 1 auto;
    display: inline-flex;
    align-items: center;
    gap: 7px;
    min-width: 0;
  }
  .win__name-tag {
    font-family: 'IBM Plex Mono', monospace;
    font-size: 9px;
    font-weight: 500;
    color: var(--accent);
    letter-spacing: 0.12em;
    padding: 1px 5px;
    border: 1px solid var(--accent-dim);
    border-radius: 2px;
    line-height: 1;
  }
  .win__name-tag--warm {
    color: var(--warm);
    border-color: var(--warm);
    background: var(--warm-bg);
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

  /* window chrome buttons — dock toggles + collapse + close */
  .win__chips {
    display: inline-flex;
    align-items: center;
    gap: 1px;
    flex: 0 0 auto;
  }
  .win__dock,
  .win__btn {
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
    transition: color 120ms ease, border-color 120ms ease, background 120ms ease;
  }
  .win__dock svg,
  .win__btn svg { width: 10px; height: 10px; }
  .win__dock:hover,
  .win__btn:hover {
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

  /* sub-header strip under the title (meta / craft summary) */
  .win__meta {
    padding: 6px 12px;
    border-bottom: 1px solid var(--rule-1);
    font-family: 'IBM Plex Mono', monospace;
    font-size: 10px;
    color: var(--text-3);
    letter-spacing: 0.06em;
    display: flex;
    gap: 6px;
  }
  .win__meta-dot { opacity: 0.5; }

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
  }
  .win__foot-dot { opacity: 0.5; }

  /* tree row list — overflow auto on the body */
  .rows {
    list-style: none;
    margin: 0;
    padding: 6px 12px 10px;
    overflow-y: auto;
    overflow-x: hidden;
    flex: 1 1 auto;
  }
  .rows::-webkit-scrollbar { width: 6px; }
  .rows::-webkit-scrollbar-thumb {
    background: var(--rule-2);
    border-radius: 0;
  }

  /* ── one tree row ────────────────────────────────────────────── */
  .row {
    display: flex;
    align-items: stretch;
    min-height: 30px;
    margin: 2px 0;
    opacity: 0;
    animation: row-in 320ms cubic-bezier(0.2, 0.7, 0.2, 1) both;
    animation-delay: calc(140ms + var(--row-i) * 32ms);
  }

  /* the guide/rail column on the left of each row */
  .row__rail {
    display: flex;
    align-items: stretch;
    flex: 0 0 auto;
    position: relative;
  }
  .rail-col {
    flex: 0 0 18px;
    position: relative;
  }
  .rail-col--cont::before {
    content: '';
    position: absolute;
    left: 6px;
    top: 0;
    bottom: 0;
    border-left: 1px solid var(--rule-2);
  }

  /* the L-shape connecting this row to its parent's vertical line.
     - vertical: from row top to centre
     - horizontal: from centre to chip
     If row is NOT the last child, the vertical continues past centre too. */
  .elbow {
    flex: 0 0 22px;
    position: relative;
  }
  .elbow::before {
    /* vertical half */
    content: '';
    position: absolute;
    left: 6px;
    top: 0;
    bottom: 50%;
    border-left: 1px solid var(--rule-2);
  }
  .elbow:not(.elbow--last)::after {
    /* vertical continues below midpoint */
    content: '';
    position: absolute;
    left: 6px;
    top: 50%;
    bottom: 0;
    border-left: 1px solid var(--rule-2);
  }
  .elbow__horiz {
    position: absolute;
    left: 6px;
    top: 50%;
    width: 14px;
    height: 0;
    border-top: 1px solid var(--rule-2);
  }
  /* the attach-node label — the visual signature of the tree */
  .attach {
    position: absolute;
    left: 50%;
    top: 50%;
    transform: translate(-50%, -50%);
    z-index: 1;
    padding: 1px 4px;
    background: var(--ink-1);
    border: 1px solid var(--rule-2);
    border-radius: 2px;
    font-family: 'IBM Plex Mono', monospace;
    font-size: 8.5px;
    font-weight: 500;
    letter-spacing: 0.08em;
    color: var(--accent);
    white-space: nowrap;
    line-height: 1;
  }

  /* ── the part chip ───────────────────────────────────────────── */
  .chip {
    flex: 1 1 auto;
    display: flex;
    align-items: center;
    gap: 10px;
    min-height: 30px;
    padding: 0 10px 0 8px;
    background: rgba(24, 31, 41, 0.78);
    border: 1px solid var(--rule-1);
    color: var(--text-1);
    font: inherit;
    text-align: left;
    cursor: pointer;
    transition: border-color 130ms ease, background 130ms ease, transform 130ms ease;
    position: relative;
  }
  .chip::before {
    /* left datum bar — colored when selected */
    content: '';
    position: absolute;
    left: -1px; top: -1px; bottom: -1px;
    width: 2px;
    background: var(--rule-2);
    transition: background 130ms ease;
  }
  .chip:hover {
    border-color: var(--accent-dim);
    background: rgba(28, 38, 50, 0.85);
  }
  .chip:hover::before { background: var(--accent); }
  .row--selected .chip {
    border-color: var(--warm);
    background: var(--warm-bg-strong);
    color: var(--text-1);
  }
  .row--selected .chip::before { background: var(--warm); }

  .chip__glyph {
    flex: 0 0 14px;
    width: 14px; height: 14px;
    display: inline-flex;
    color: var(--accent);
  }
  .row--selected .chip__glyph { color: var(--warm); }
  .chip__glyph :global(svg) { width: 100%; height: 100%; }

  .chip__name {
    flex: 1 1 auto;
    font-size: 12px;
    color: var(--text-1);
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
  }
  .chip__cls {
    font-family: 'IBM Plex Mono', monospace;
    font-size: 9px;
    letter-spacing: 0.1em;
    text-transform: uppercase;
    color: var(--text-3);
    padding: 1px 4px;
    border: 1px solid var(--rule-1);
    border-radius: 2px;
    flex: 0 0 auto;
  }
  .chip__id {
    font-family: 'IBM Plex Mono', monospace;
    font-size: 10px;
    color: var(--text-2);
    letter-spacing: 0.02em;
    flex: 0 0 auto;
  }

  /* ── TOOL RAIL ───────────────────────────────────────────────── */
  .rail {
    position: absolute;
    top: 14px; right: 14px;
    width: 48px;
    padding: 8px 0;
    display: flex;
    flex-direction: column;
    align-items: stretch;
    gap: 2px;
    background:
      linear-gradient(180deg, rgba(17, 22, 29, 0.86), rgba(17, 22, 29, 0.78));
    border: 1px solid var(--rule-2);
    backdrop-filter: blur(10px);
    -webkit-backdrop-filter: blur(10px);
    clip-path: polygon(
      0 0,
      100% 0,
      100% 100%,
      10px 100%,
      0 calc(100% - 10px)
    );
    box-shadow:
      0 1px 0 0 var(--rule-0) inset,
      0 24px 60px -20px rgba(0,0,0,0.55);
    animation: panel-in-right 360ms cubic-bezier(0.2, 0.7, 0.2, 1) 80ms both;
  }
  .rail__btn {
    position: relative;
    height: 38px;
    margin: 0 6px;
    padding: 0;
    background: transparent;
    color: var(--text-2);
    border: 1px solid transparent;
    cursor: pointer;
    display: flex;
    align-items: center;
    justify-content: center;
    transition: color 130ms ease, background 130ms ease, border-color 130ms ease;
  }
  .rail__btn:hover {
    color: var(--accent);
    background: var(--accent-bg);
    border-color: var(--accent-dim);
  }
  .rail__btn--on {
    color: var(--warm);
    background: var(--warm-bg);
    border-color: var(--warm);
  }
  .rail__icon { width: 16px; height: 16px; display: inline-flex; }
  .rail__icon :global(svg) { width: 100%; height: 100%; }
  .rail__lbl {
    position: absolute;
    right: calc(100% + 8px);
    top: 50%;
    transform: translateY(-50%) translateX(4px);
    padding: 4px 8px;
    background: rgba(10, 13, 18, 0.94);
    border: 1px solid var(--rule-2);
    font-family: 'IBM Plex Mono', monospace;
    font-size: 10px;
    letter-spacing: 0.06em;
    color: var(--text-1);
    white-space: nowrap;
    opacity: 0;
    pointer-events: none;
    transition: opacity 130ms ease, transform 130ms ease;
  }
  .rail__btn:hover .rail__lbl,
  .rail__btn:focus-visible .rail__lbl {
    opacity: 1;
    transform: translateY(-50%) translateX(0);
  }
  .rail__divider {
    display: block;
    margin: 4px 12px;
    height: 0;
    border-top: 1px solid var(--rule-1);
  }

  /* ── INSPECTOR BODY (window chrome comes from .win/.win__title) ─ */
  .inspector__title-name {
    /* the part name in the title bar uses the selection (warm) hue */
    color: var(--warm);
    letter-spacing: 0.04em;
    text-transform: none;
    font-family: 'IBM Plex Sans Condensed', sans-serif;
    font-size: 12px;
  }
  .inspector__id-row {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
    padding: 6px 12px;
    border-bottom: 1px solid var(--rule-1);
    font-family: 'IBM Plex Mono', monospace;
    font-size: 10px;
    color: var(--text-2);
    letter-spacing: 0.04em;
  }
  .inspector__id { color: var(--text-2); }
  .inspector__class {
    color: var(--text-3);
    padding: 1px 5px;
    border: 1px solid var(--rule-1);
    border-radius: 2px;
    font-size: 9px;
    letter-spacing: 0.16em;
  }
  .inspector__data {
    margin: 0;
    padding: 10px 12px 12px;
    display: grid;
    grid-template-columns: repeat(2, 1fr);
    gap: 8px 16px;
  }
  .inspector__data > div {
    display: flex;
    flex-direction: column;
    gap: 1px;
  }
  .inspector__data dt {
    font-family: 'IBM Plex Mono', monospace;
    font-size: 9px;
    letter-spacing: 0.16em;
    text-transform: uppercase;
    color: var(--text-3);
  }
  .inspector__data dd {
    margin: 0;
    font-size: 12px;
    color: var(--text-1);
  }
  .inspector__num {
    font-family: 'IBM Plex Mono', monospace;
    font-size: 11px;
    letter-spacing: 0.04em;
    color: var(--warm);
  }

  /* ── ANIMATIONS ──────────────────────────────────────────────── */
  @keyframes fade-in {
    from { opacity: 0; }
    to   { opacity: 1; }
  }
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
  @keyframes pulse {
    0%, 100% { opacity: 1; box-shadow: 0 0 6px var(--warm); }
    50%      { opacity: 0.55; box-shadow: 0 0 2px var(--warm); }
  }
</style>
