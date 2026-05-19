// Push-on-change topic that exposes whatever Part the player is
// currently dragging in the VAB/SPH (stock FSM state st_place), or
// null when no part is held. The UI uses this to know when E-key
// gestures are meaningful and to compute the sibling set for the
// tap-cycle / radial-swap flow — neither can fire without knowing
// which part is in the player's hand.
//
// Polled once per Update via the public static EditorLogic.SelectedPart.
// One reference compare per frame is cheap enough that we don't bother
// hooking the editor FSM events directly; if the held part changes,
// MarkDirty triggers a wire flush.
//
// Wire format (JSON object — one field):
//   {"heldPart": "fuelTankSmall"} | {"heldPart": null}

using System.Collections.Generic;
using System.Text;
using Dragonglass.Telemetry.Topics;
using Dragonglass.Telemetry.Util;
using UnityEngine;

namespace Kad.Catalog;

public sealed class KadEditorStateTopic : Topic {
  public override string Name { get { return "kadEditorState"; } }

  // Ops dispatched on this topic:
  //
  //   warpCursorToCenter []
  //     Move the OS cursor to the centre of the KSP viewport. Fired
  //     by the UI when the radial swap menu opens, so the dial's
  //     angle-from-centre math matches the player's actual pointer
  //     position. P/Invoke into CoreGraphics (macOS) / user32
  //     (Windows); silent no-op elsewhere. Snapshots the pre-warp
  //     position so a subsequent restoreCursorPosition can land the
  //     player back where they started.
  //
  //   restoreCursorPosition []
  //     Warp the OS cursor back to wherever it was when
  //     warpCursorToCenter was last called. UI fires this when the
  //     radial menu closes — players don't want their cursor stranded
  //     in the middle of the screen after a tap-or-cancel gesture.
  //     Silent no-op if no warp has happened yet.
  public override void HandleOp(string op, List<object> args) {
    switch (op) {
      case "warpCursorToCenter":
        MouseWarp.WarpToScreenCenter();
        break;
      case "restoreCursorPosition":
        MouseWarp.WarpToSavedPosition();
        break;
      default:
        base.HandleOp(op, args);
        break;
    }
  }

  // null sentinel for "nothing in hand". String compare in Update
  // detects transitions between any two non-null parts (swap),
  // null → non-null (pickup), and non-null → null (drop / place).
  private string _heldPart;

  protected override void OnEnable() {
    base.OnEnable();
    _heldPart = null;
    // Push the initial "nothing held" frame so a UI that subscribes
    // before any pickup sees a definite state rather than waiting
    // for the first transition.
    MarkDirty();
  }

  private void Update() {
    string current = ReadHeldPartName();
    if (!System.Object.ReferenceEquals(current, _heldPart)
        && !string.Equals(current, _heldPart)) {
      _heldPart = current;
      MarkDirty();
    }
  }

  private static string ReadHeldPartName() {
    Part p = EditorLogic.SelectedPart;
    if (p == null) return null;
    if (p.partInfo == null) return null;
    return p.partInfo.name;
  }

  public override void WriteData(StringBuilder sb) {
    sb.Append("{\"heldPart\":");
    if (_heldPart == null) Json.WriteNull(sb);
    else Json.WriteString(sb, _heldPart);
    sb.Append('}');
  }
}
