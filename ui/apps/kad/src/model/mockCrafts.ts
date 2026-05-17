// Round-2 mock craft: a basic 5-part stack with a mirror-symmetric pair
// of TT-38K Radial Decouplers on the upper FL-T400, each carrying a
// BACC SRB with a nose cone on top. Exercises:
//
//   • stack-as-siblings on the main stack (5 parts)
//   • branch (srf) off the upper FL-T400
//   • group-header for the mirror pair (folded into one canonical copy)
//   • [link] on the decoupler — the part whose srfAttach mates to the
//                                tank's side; carries the whole branch
//   • nested branch (srf) off the decoupler — the SRB surface-attaches
//                                              to the decoupler's outer
//                                              face (also srfAttach in
//                                              our model)
//   • [link] on the SRB — anchor of the nested branch
//   • stack-as-siblings inside the nested branch (nose cone above SRB)

import type { Craft } from './craft';

export const mockCraft: Craft = {
  id: 'mock-craft-1',
  name: 'Round 2 Demo',
  parts: {
    chute:   { id: 'chute',   typeId: 'parachuteLarge' },
    pod:     { id: 'pod',     typeId: 'mk1pod_v2' },
    tank_a:  { id: 'tank_a',  typeId: 'fuelTank' },
    tank_b:  { id: 'tank_b',  typeId: 'fuelTank' },
    engine:  { id: 'engine',  typeId: 'liquidEngine2_v2' },
    // Mirror-symmetric side assemblies:
    dec_l:   { id: 'dec_l',   typeId: 'radialDecoupler' },
    dec_r:   { id: 'dec_r',   typeId: 'radialDecoupler' },
    srb_l:   { id: 'srb_l',   typeId: 'solidBooster1-1' },
    srb_r:   { id: 'srb_r',   typeId: 'solidBooster1-1' },
    nose_l:  { id: 'nose_l',  typeId: 'noseCone' },
    nose_r:  { id: 'nose_r',  typeId: 'noseCone' },
  },
  edges: [
    // Main stack: chute → pod → tank_a → tank_b → engine.
    { parent: 'chute',  parentNode: 'bottom',    child: 'pod',    childNode: 'top' },
    { parent: 'pod',    parentNode: 'bottom',    child: 'tank_a', childNode: 'top' },
    { parent: 'tank_a', parentNode: 'bottom',    child: 'tank_b', childNode: 'top' },
    { parent: 'tank_b', parentNode: 'bottom',    child: 'engine', childNode: 'top' },

    // Decouplers surface-attached to tank_a's side.
    { parent: 'tank_a', parentNode: 'srfAttach', child: 'dec_l',  childNode: 'srfAttach' },
    { parent: 'tank_a', parentNode: 'srfAttach', child: 'dec_r',  childNode: 'srfAttach' },

    // SRBs surface-attached to the decouplers' outer face. (Stock model
    // re-uses the decoupler's srfAttach in both directions — the part's
    // surface IS its attach interface either way.)
    { parent: 'dec_l',  parentNode: 'srfAttach', child: 'srb_l',  childNode: 'srfAttach' },
    { parent: 'dec_r',  parentNode: 'srfAttach', child: 'srb_r',  childNode: 'srfAttach' },

    // Nose cones stacked on top of each SRB.
    { parent: 'srb_l',  parentNode: 'top',       child: 'nose_l', childNode: 'bottom01' },
    { parent: 'srb_r',  parentNode: 'top',       child: 'nose_r', childNode: 'bottom01' },
  ],
  symmetry: [
    // The symmetry group spans the whole decoupler+SRB+nose subassembly.
    // We only need to flag the decouplers as the symmetry primaries —
    // the tree builder's markSubgraphVisited walks the counterpart's
    // subtree (dec_r → srb_r → nose_r) so the whole right-hand branch
    // is folded away and only the left-hand canonical copy renders.
    {
      id: 'sym-side-boosters',
      method: 'mirror',
      count: 2,
      primary: 'dec_l',
      counterparts: ['dec_r'],
    },
  ],
};
