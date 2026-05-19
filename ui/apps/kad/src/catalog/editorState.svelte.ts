// Reactive subscription to the kadEditorState topic. Server-side at
// mod/Kad/src/Catalog/KadEditorStateTopic.cs polls EditorLogic.SelectedPart
// once per frame and pushes a new frame whenever the held part name
// changes — so the UI just listens and reads heldPart.
//
// Wire format (must mirror KadEditorStateTopic.WriteData):
//   {"heldPart": "fuelTankSmall"} | {"heldPart": null}
//
// Used by VabEditor's T-key handling: tap-cycle and the radial menu
// both need to know which part is in the player's hand. When
// heldPart is null, T is ignored.

import { topic } from '@dragonglass/telemetry/core';
import { getKsp } from '@dragonglass/telemetry/svelte';

export interface KadEditorStateWire {
  readonly heldPart?: string | null;
}

export interface KadEditorState {
  /** Internal name of the AvailablePart in the player's hand
   *  ("fuelTankSmall"), or null when nothing is held / not in the
   *  editor. */
  readonly heldPart: string | null;
}

/** Ops the UI dispatches on this topic via `client.send(...)`.
 *  Handled in `KadEditorStateTopic.HandleOp`. */
export interface KadEditorStateOps {
  /** Move the OS cursor to the centre of the KSP viewport. Fired by
   *  the radial swap menu on open so the dial's angle math reflects
   *  the actual pointer position without a leading-edge mismatch.
   *  Snapshots the pre-warp position so a later
   *  `restoreCursorPosition` can return the player to where they
   *  were. Silent no-op outside macOS / Windows. */
  warpCursorToCenter(): void;
  /** Warp the OS cursor back to wherever it was when
   *  `warpCursorToCenter` was last called. Fired by the radial menu
   *  on close so the player isn't stranded at viewport centre after
   *  a tap-or-cancel gesture. No-op when no warp has happened. */
  restoreCursorPosition(): void;
}

export const KadEditorStateTopic =
  topic<KadEditorStateWire, KadEditorStateOps>('kadEditorState');

/**
 * Subscribe to the held-part topic. Returns a reactive proxy whose
 * `heldPart` updates to the current part name on each server frame.
 * Must be called during component initialization — uses Svelte's
 * `$effect` for cleanup.
 */
export function useKadEditorState(): KadEditorState {
  const telemetry = getKsp();
  const data = $state<KadEditorState>({ heldPart: null });

  $effect(() => {
    return telemetry.subscribe(KadEditorStateTopic, (raw) => {
      const heldPart = typeof raw?.heldPart === 'string' ? raw.heldPart : null;
      (data as { heldPart: string | null }).heldPart = heldPart;
    });
  });

  return data;
}
