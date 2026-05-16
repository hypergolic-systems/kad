// Harmony postfix on EditorLogic.checkAttach: fix the stack-attach
// position math while the player hovers a part, so the snap target
// is correct from frame one (no oscillation, no post-attach gap).
//
// KSP's formula (EditorLogic.cs:4782):
//
//   attachment.position = part.transform.TransformPoint(
//                             attachNode2.position + attachNode2.offset)
//                         - attachment.rotation
//                           * selPart.attRotation
//                           * attachNode.position;
//
// The subtracted term applies a rotation to `attachNode.position`
// (the child's node in local coords) with NO scaling — it implicitly
// assumes the child's lossyScale is 1. With KAD shrinking parts to
// 0.2× the term is too long by (1 − 0.2) × childNode.position, so
// the snap position is short by ~80% of that local offset. Same
// formula produces both the in-flight oscillation (snap target
// keeps recomputing to a stale position so the part flickers
// between mouse-pos and snap-pos) and the residual gap once attach
// commits.
//
// Patching the formula in place via Transpiler would be precise but
// fragile (CIL pattern-match against a long expression). Postfix is
// cheaper and equally correct: we recompute `attachment.position`
// from scratch with `Vector3.Scale(lossy, childNode.position)` and
// overwrite whatever KSP just put there.
//
// `Attachment` is internal to Assembly-CSharp, so we touch its
// fields through Harmony's Traverse rather than naming the type
// directly.

using HarmonyLib;
using UnityEngine;

namespace Kad
{
    [HarmonyPatch(typeof(EditorLogic), "checkAttach")]
    public static class EditorLogic_checkAttach_Patch
    {
        public static void Postfix(Part selPart, object __result)
        {
            if (__result == null || selPart == null) return;

            Vector3 lossy = selPart.transform.lossyScale;
            // Bail out if scaling is effectively identity — the
            // stock formula is correct and we'd be doing redundant
            // work on every hover frame.
            const float eps = 1e-4f;
            if (Mathf.Abs(lossy.x - 1f) < eps &&
                Mathf.Abs(lossy.y - 1f) < eps &&
                Mathf.Abs(lossy.z - 1f) < eps)
                return;

            Traverse t = Traverse.Create(__result);
            Part parent = t.Field("potentialParent").GetValue<Part>();
            if (parent == null) return;

            AttachNode childNode = t.Field("callerPartNode").GetValue<AttachNode>();
            AttachNode parentNode = t.Field("otherPartNode").GetValue<AttachNode>();
            // Stack attaches set both; surface attaches only set
            // callerPartNode (otherPartNode is null because srf
            // attaches don't have a counterpart node). We only fix
            // the stack case here.
            if (childNode == null || parentNode == null) return;

            Quaternion rotation = t.Field("rotation").GetValue<Quaternion>();

            Vector3 parentNodeWorld = parent.transform.TransformPoint(
                parentNode.position + parentNode.offset);
            Vector3 scaledChildNodeLocal = Vector3.Scale(lossy, childNode.position);
            Vector3 childOffsetWorld = rotation * selPart.attRotation * scaledChildNodeLocal;
            Vector3 fixedPosition = parentNodeWorld - childOffsetWorld;

            t.Field("position").SetValue(fixedPosition);
        }
    }
}
