// InteriorScaler — enlarges the VAB interior to `Scale` × stock
// at editor scene load.
//
// Two kinds of geometry under `VAB_Interior_Geometry`:
//
//   1. Non-static children (windows, props, elevators, lights,
//      ground, the prop truck, ...) — ordinary MeshRenderers that
//      respect their transform. We scale these by setting
//      `localScale = Scale` on the shared root `VAB_Interior_Geometry`,
//      which propagates through transform inheritance.
//
//   2. Static-batched children — the wall geometry (walls_v17,
//      walls_patch_v16/.../Mesh1). Unity baked their vertices
//      into world space at scene load and dropped the CPU copy
//      (`Mesh.isReadable == false`). The batched draw uses a
//      pre-baked Combined Mesh and ignores the renderer's
//      transform, so neither `localScale` nor `Mesh.vertices`
//      affects them. For each, we read the GPU vertex + index
//      buffers back via KadNative (`kad_submit_vbo_readback` ->
//      `glGetBufferSubData` on the render thread via
//      `GL.IssuePluginEvent`), rewrite positions through
//      `worldToLocalMatrix * Scale`, and swap in a fresh readable
//      Mesh. With the parent transform already at `Scale`× lossy,
//      the renderer's localToWorld then takes the rewritten
//      local-space verts back to `Scale` × original world.
//
// Lighting / normals: still TODO. Float16 normals + tangents in
// the original buffer are also in world space; we pass them
// through verbatim, so the renderer applies the transform matrix
// to them and shading is slightly off. The visible effect at
// these scales is mild — we'll handle normal/tangent
// re-orientation as a follow-up.

using System;
using System.Collections;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kad
{
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public class InteriorScaler : MonoBehaviour
    {
        private const string LogPrefix = "[KAD] ";

        // How much to scale the VAB interior. 5× gives a
        // cavernous-feeling space that still keeps the stock
        // proportions visible.
        public const float Scale = 5.0f;

        // Root of the VAB interior. All interior geometry — walls,
        // windows, props, elevators, ground, etc. — is parented
        // under this transform. Scaling it scales the non-static
        // children for free; the static-batched ones still need the
        // GPU-readback rewrite, but the math compensates for the
        // parent's now-Scale× lossy scale.
        private const string InteriorRootName = "VAB_Interior_Geometry";

        // Children of the interior root to hide entirely. Today,
        // just `walls_patch_v16` — that GameObject's static-batched
        // mesh (under Component_762_1/Mesh1, material
        // `model_vab_interior_lights`) is the emissive lighting
        // overlay drawn coplanar with `walls_v17`. At stock scale
        // KSP keeps it on top via a single batched draw call. Once
        // we swap each mesh's sharedMesh the two split into separate
        // draw calls and z-fight visibly across the wall surfaces.
        // Disabled until we work out the right offset / render-queue
        // / decal-shader fix; the visible cost is the ceiling and
        // panel lights stop glowing.
        private static readonly string[] SkipChildren =
        {
            "model_vab_interior_walls_patch_v16",
        };

        // File log alongside Debug.Log so a crash during readback
        // doesn't take its log trail with it.
        private static string LogPath
        {
            get
            {
                try { return Path.Combine(KSPUtil.ApplicationRootPath, "kad-interior.log"); }
                catch { return "kad-interior.log"; }
            }
        }

        private static void Log(string msg)
        {
            Debug.Log(LogPrefix + msg);
            try
            {
                File.AppendAllText(LogPath,
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg + "\n");
            }
            catch { }
        }

        private void Start()
        {
            StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            // Wait for the interior root to be in the scene. KSP's
            // editor loads VABscenery + the level-specific interior
            // additively; the interior GameObject (and its static-
            // batched children with populated GPU buffers) appears
            // once the interior scene finishes its first frame.
            GameObject root = null;
            int waitFrames = 0;
            while ((root = GameObject.Find(InteriorRootName)) == null)
            {
                yield return null;
                if (++waitFrames > 600)
                {
                    Log("gave up waiting for " + InteriorRootName);
                    yield break;
                }
            }
            // Extra frame so the static-batched meshes' GPU buffers
            // are guaranteed populated before we ask Unity for the
            // native handles.
            yield return null;

            // Hide skipped children before enumerating, so their
            // MeshFilters drop out of the active-only walk below.
            foreach (string name in SkipChildren)
            {
                Transform t = root.transform.Find(name);
                if (t != null) t.gameObject.SetActive(false);
            }

            // Collect static-batched MeshFilters BEFORE we touch the
            // parent scale. Identified by `sharedMesh.isReadable ==
            // false` — Unity drops the CPU-side copy after baking
            // verts into the Combined Mesh, which is the same set as
            // `MeshRenderer.isPartOfStaticBatch == true` here but
            // works even if we've already replaced one of them on a
            // re-entry (paranoia). Active-only — skip-listed children
            // are already disabled.
            var targets = new System.Collections.Generic.List<MeshFilter>();
            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>())
            {
                Mesh m = mf.sharedMesh;
                if (m != null && !m.isReadable) targets.Add(mf);
            }
            Log("interior root scaled to " + Scale + "; " +
                targets.Count + " static-batched mesh(es) to rewrite");

            // Scale the parent. Non-static children pick up the new
            // lossyScale through transform inheritance and render at
            // Scale× without further intervention. Static-batched
            // children keep drawing at original world position (the
            // batched draw ignores the transform) until we swap each
            // one's sharedMesh below — at which point the renderer
            // returns to the transform-matrix path and the rewritten
            // local-space verts land at Scale× original world.
            root.transform.localScale = Vector3.one * Scale;

            for (int i = 0; i < targets.Count; i++)
            {
                yield return ScaleMesh(targets[i]);
            }
        }

        // Read mf.sharedMesh's vertex + index buffers back from the
        // GPU, rewrite positions through worldToLocal × Scale, and
        // swap in a fresh readable Mesh. The parent transform is
        // expected to already be at the target scale: the
        // worldToLocalMatrix then includes a 1/Scale factor, so
        // `worldToLocal(P) * Scale = P` in local space, and the
        // renderer's localToWorld (with Scale× lossy) takes it back
        // out to Scale × P in world.
        private IEnumerator ScaleMesh(MeshFilter mf)
        {
            Mesh src = mf.sharedMesh;
            string name = mf.gameObject.name;
            Log("scaling " + name + " (vCount=" + src.vertexCount +
                " subMeshes=" + src.subMeshCount +
                " indexFormat=" + src.indexFormat + ")");

            // ---- layout ----
            VertexAttributeDescriptor[] attrs = src.GetVertexAttributes();
            int posStream = -1, posOffset = -1;
            for (int i = 0; i < attrs.Length; i++)
            {
                if (attrs[i].attribute == VertexAttribute.Position)
                {
                    posStream = attrs[i].stream;
                    posOffset = AttrOffset(attrs, i);
                }
            }
            if (posStream != 0)
            {
                Log("expected Position in stream 0 on " + name + ", got " + posStream);
                yield break;
            }
            int stride = StreamStride(attrs, 0);
            int indexSize = (src.indexFormat == IndexFormat.UInt16) ? 2 : 4;
            int totalIndices = 0;
            for (int sm = 0; sm < src.subMeshCount; sm++)
            {
                totalIndices += (int)src.GetIndexCount(sm);
            }

            // ---- vertex readback ----
            IntPtr vbHandle = src.GetNativeVertexBufferPtr(0);
            uint vbName = (uint)(vbHandle.ToInt64() & 0xFFFFFFFF);
            int vbSize = src.vertexCount * stride;
            byte[] vbBytes = new byte[vbSize];
            int vbResult = -1;
            yield return RunReadback(
                NativeBridge.GlArrayBuffer, vbName, 0, (ulong)vbSize, vbBytes,
                rc => vbResult = rc);
            if (vbResult != vbSize)
            {
                Log("vertex readback failed on " + name + ": " + NativeBridge.ErrToString(vbResult));
                yield break;
            }

            // ---- index readback ----
            IntPtr ibHandle = src.GetNativeIndexBufferPtr();
            uint ibName = (uint)(ibHandle.ToInt64() & 0xFFFFFFFF);
            int ibSize = totalIndices * indexSize;
            byte[] ibBytes = new byte[ibSize];
            int ibResult = -1;
            yield return RunReadback(
                NativeBridge.GlElementArrayBuffer, ibName, 0, (ulong)ibSize, ibBytes,
                rc => ibResult = rc);
            if (ibResult != ibSize)
            {
                Log("index readback failed on " + name + ": " + NativeBridge.ErrToString(ibResult));
                yield break;
            }

            // ---- position rewrite: world → local × Scale ----
            // Verts came back in WORLD space (static batching baked
            // the renderer's matrix into the vertex data — the
            // Combined Mesh was assembled with identity transforms).
            // Once we assign a new mesh the renderer goes back to
            // using its transform's matrix, so we invert the
            // transform first; renderer then re-applies it and ends
            // up at Scale × original world.
            Matrix4x4 worldToLocal = mf.transform.worldToLocalMatrix;
            unsafe
            {
                fixed (byte* p = vbBytes)
                {
                    for (int v = 0; v < src.vertexCount; v++)
                    {
                        float* pos = (float*)(p + v * stride + posOffset);
                        Vector3 world = new Vector3(pos[0], pos[1], pos[2]);
                        Vector3 local = worldToLocal.MultiplyPoint3x4(world) * Scale;
                        pos[0] = local.x;
                        pos[1] = local.y;
                        pos[2] = local.z;
                    }
                }
            }

            // ---- build replacement mesh ----
            Mesh dst = new Mesh();
            dst.name = src.name + "_kad_x" + Scale;
            dst.indexFormat = src.indexFormat;
            dst.SetVertexBufferParams(src.vertexCount, attrs);
            dst.SetVertexBufferData(vbBytes, 0, 0, vbBytes.Length, 0);
            dst.SetIndexBufferParams(totalIndices, src.indexFormat);
            dst.SetIndexBufferData(ibBytes, 0, 0, ibBytes.Length);
            dst.subMeshCount = src.subMeshCount;
            for (int sm = 0; sm < src.subMeshCount; sm++)
            {
                int start = (int)src.GetIndexStart(sm);
                int count = (int)src.GetIndexCount(sm);
                dst.SetSubMesh(sm,
                    new SubMeshDescriptor(start, count, MeshTopology.Triangles),
                    MeshUpdateFlags.DontRecalculateBounds);
            }
            dst.RecalculateBounds();
            mf.sharedMesh = dst;

            Log("done " + name + ". new bounds=" + dst.bounds);
        }

        // Pin the destination, submit, schedule the render thread,
        // and yield until the native side reports done. Caller
        // gets the result via the `onResult` callback (Unity 2019
        // C# doesn't let us yield-return a typed value).
        private static IEnumerator RunReadback(
            uint target, uint vbo, ulong offset, ulong size, byte[] dst, Action<int> onResult)
        {
            GCHandle h = GCHandle.Alloc(dst, GCHandleType.Pinned);
            try
            {
                int rc = NativeBridge.SubmitVboReadback(
                    target, vbo, offset, size, h.AddrOfPinnedObject());
                if (rc != NativeBridge.KadOk)
                {
                    onResult(rc);
                    yield break;
                }

                IntPtr fn = NativeBridge.GetRenderEventFunc();
                if (fn == IntPtr.Zero)
                {
                    onResult(NativeBridge.KadErrBadArgs);
                    yield break;
                }
                GL.IssuePluginEvent(fn, 0);

                for (int i = 0; i < 60; i++)
                {
                    yield return new WaitForEndOfFrame();
                    if (NativeBridge.IsReadbackDone())
                    {
                        onResult(NativeBridge.TakeReadbackResult());
                        yield break;
                    }
                }
                onResult(NativeBridge.KadErrBusy);
            }
            finally
            {
                h.Free();
            }
        }

        // --- vertex layout helpers (Unity 2019.4 doesn't expose
        // GetVertexBufferStride or VertexAttributeDescriptor.offset,
        // so we compute both from the declared attribute list) ---

        private static int FormatByteSize(VertexAttributeFormat fmt)
        {
            switch (fmt)
            {
                case VertexAttributeFormat.Float32:
                case VertexAttributeFormat.UInt32:
                case VertexAttributeFormat.SInt32:
                    return 4;
                case VertexAttributeFormat.Float16:
                case VertexAttributeFormat.UInt16:
                case VertexAttributeFormat.SInt16:
                case VertexAttributeFormat.UNorm16:
                case VertexAttributeFormat.SNorm16:
                    return 2;
                case VertexAttributeFormat.UInt8:
                case VertexAttributeFormat.SInt8:
                case VertexAttributeFormat.UNorm8:
                case VertexAttributeFormat.SNorm8:
                    return 1;
                default:
                    throw new Exception("unsupported vertex attribute format: " + fmt);
            }
        }

        private static int AttrByteSize(VertexAttributeDescriptor a)
        {
            return FormatByteSize(a.format) * a.dimension;
        }

        private static int StreamStride(VertexAttributeDescriptor[] attrs, int stream)
        {
            int stride = 0;
            for (int i = 0; i < attrs.Length; i++)
            {
                if (attrs[i].stream == stream) stride += AttrByteSize(attrs[i]);
            }
            return stride;
        }

        private static int AttrOffset(VertexAttributeDescriptor[] attrs, int targetIdx)
        {
            VertexAttributeDescriptor target = attrs[targetIdx];
            int offset = 0;
            for (int i = 0; i < targetIdx; i++)
            {
                if (attrs[i].stream == target.stream) offset += AttrByteSize(attrs[i]);
            }
            return offset;
        }
    }
}
