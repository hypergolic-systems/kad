// Prefab table — hand-authored for round 2's mock craft only.
//
// Real attach-node metadata read from stock cfgs in
// /Users/alx/dev/kad/game/GameData/Squad/Parts/, so the classifier in
// tree.ts exercises real-world naming (including non-canonical ids like
// 'bottom01' on the Aerodynamic Nose Cone).
//
// Position/orientation/size are kept honest from the cfgs for the parts
// we touch — they're unused by the tree but reserved for the 3D view.
// Later rounds will replace this whole file with a KSP-scraped source.

import type { PartPrefab } from './craft';

const PREFABS: Record<string, PartPrefab> = {
  parachuteLarge: {
    typeId: 'parachuteLarge',
    displayName: 'Mk16-XL Parachute',
    cls: 'misc',
    mass: 0.3,
    attachNodes: [
      // Mk16-XL has only a bottom — sits at top of stack.
      { id: 'bottom', kind: 'stack',
        position: [0.0, -0.020649, 0.0], orientation: [0, -1, 0], size: 1 },
      { id: 'srfAttach', kind: 'surface',
        position: [0.0, -0.020649, 0.0], orientation: [0, -1, 0] },
    ],
  },

  mk1pod_v2: {
    typeId: 'mk1pod_v2',
    displayName: 'Mk1 Command Pod',
    cls: 'pod',
    mass: 0.8,
    attachNodes: [
      { id: 'top', kind: 'stack',
        position: [0.0, 0.6423756, 0.0], orientation: [0, 1, 0], size: 0 },
      { id: 'bottom', kind: 'stack',
        position: [0.0, -0.4050379, 0.0], orientation: [0, -1, 0], size: 1 },
    ],
  },

  fuelTank: {
    typeId: 'fuelTank',
    displayName: 'FL-T400 Fuel Tank',
    cls: 'tank',
    mass: 0.25,
    attachNodes: [
      { id: 'top', kind: 'stack',
        position: [0.0, 0.981725, 0.0], orientation: [0, 1, 0], size: 1 },
      { id: 'bottom', kind: 'stack',
        position: [0.0, -0.9125, 0.0], orientation: [0, -1, 0], size: 1 },
      { id: 'srfAttach', kind: 'surface',
        position: [0.625, 0.0, 0.0], orientation: [1, 0, 0], size: 1 },
    ],
  },

  liquidEngine2_v2: {
    typeId: 'liquidEngine2_v2',
    displayName: 'LV-T45 "Swivel"',
    cls: 'engine',
    mass: 1.5,
    attachNodes: [
      { id: 'top', kind: 'stack',
        position: [0.0, 0, 0.0], orientation: [0, 1, 0], size: 1 },
      { id: 'bottom', kind: 'stack',
        position: [0.0, -1.63, 0.0], orientation: [0, -1, 0], size: 1 },
    ],
  },

  noseCone: {
    typeId: 'noseCone',
    displayName: 'Aerodynamic Nose Cone',
    cls: 'nose',
    mass: 0.03,
    attachNodes: [
      // Stock uses 'bottom01' — non-canonical. The classifier accepts
      // /^bottom\d*$/ as a "bottom-role" node iff it's the only one of
      // that role on the part (which it is here).
      { id: 'bottom01', kind: 'stack',
        position: [0.0, 0.0, 0.0], orientation: [0, -1, 0], size: 1 },
    ],
  },

  'solidBooster1-1': {
    typeId: 'solidBooster1-1',
    displayName: 'BACC "Thumper" SRB',
    cls: 'srb',
    mass: 1.5,
    attachNodes: [
      { id: 'top', kind: 'stack',
        position: [0.0, 3.920, 0.0], orientation: [0, 1, 0], size: 1 },
      { id: 'bottom', kind: 'stack',
        position: [0.0, -3.914617, 0.0], orientation: [0, -1, 0], size: 1 },
      { id: 'srfAttach', kind: 'surface',
        position: [0.0, 0.0, -0.635], orientation: [0, 0, 1], size: 1 },
    ],
  },

  radialDecoupler: {
    typeId: 'radialDecoupler',
    displayName: 'TT-38K Radial Decoupler',
    cls: 'decoupler',
    mass: 0.025,
    attachNodes: [
      // Stock TT-38K declares only `node_attach` — its surface IS its
      // attach interface, both for stuck-onto-parent and for the SRB
      // surface-attached on its outer face. Both directions use this
      // same srfAttach in our model.
      { id: 'srfAttach', kind: 'surface',
        position: [0.01, 0.0, 0.0], orientation: [1, 0, 0] },
    ],
  },
};

export function getPrefab(typeId: string): PartPrefab {
  const p = PREFABS[typeId];
  if (!p) {
    throw new Error(`Unknown prefab typeId: ${typeId}`);
  }
  return p;
}
