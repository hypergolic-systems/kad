// InteriorScaler — replaces the VAB's static-batched wall mesh at
// scene load with a 5×-scaled copy read back from the GPU.
//
// KSP ships the VAB walls as a non-readable combined mesh (Unity
// static batching baked the vertices into world space; the CPU
// copy was discarded). Setting `transform.localScale` on the
// renderer is silently ignored — the rendering matrix is identity
// for batched draws. Same with Instantiate (clones a non-readable
// mesh and gets an empty mesh back).
//
// We work around all of it by reading the GPU buffers directly:
//   1. `Mesh.GetNativeVertexBufferPtr(0)` / `GetNativeIndexBufferPtr`
//      give us the OpenGL VBO names (Unity's macOS build runs the
//      OpenGL backend, so these are GLuint integers).
//   2. KadNative's `kad_submit_vbo_readback` parks a request; a
//      `GL.IssuePluginEvent` schedules `kad_get_render_event_func`
//      to fire on the render thread, where `glGetBufferSubData`
//      copies the bytes to a pinned C# byte[].
//   3. We rewrite positions through `worldToLocalMatrix` (the
//      batched verts are in WORLD space; once we replace the
//      mesh, the renderer reverts to using the transform's matrix
//      and would apply it on top of already-world verts — invert
//      the transform so the renderer's matrix takes them back to
//      world), multiply by `Scale`, then re-encode.
//   4. Build a fresh, readable Mesh with identical vertex layout
//      and submesh descriptors, assign to MeshFilter.sharedMesh.
//
// Lighting / normals: still TODO. Float16 normals + tangents in
// the original buffer are also in world space; we pass them
// through verbatim, so the renderer applies the transform matrix
// to them and shading is slightly off. The visible effect at 5×
// is mild — we'll handle normal/tangent re-orientation as a
// follow-up.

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

        // How much to scale the VAB interior walls. 5× gives a
        // cavernous-feeling space that still keeps the stock
        // proportions visible.
        private const float Scale = 5.0f;

        // Name of the static-batched wall mesh's GameObject. KSP
        // 1.12.5 level-3 VAB uses `model_vab_interior_walls_v17`.
        // Lower-level VAB interiors / SPH equivalents have their
        // own names — we'll target each separately as we extend.
        private const string TargetGoName = "model_vab_interior_walls_v17";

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
            // Wait for the target mesh to be in the scene. KSP's
            // editor loads VABscenery + the level-specific interior
            // additively; the target GameObject appears once the
            // interior scene finishes its first frame.
            GameObject go = null;
            int waitFrames = 0;
            while ((go = GameObject.Find(TargetGoName)) == null)
            {
                yield return null;
                if (++waitFrames > 600)
                {
                    Log("gave up waiting for " + TargetGoName);
                    yield break;
                }
            }
            // Extra frame so the mesh's GPU buffers are guaranteed
            // populated before we ask Unity for their native handles.
            yield return null;

            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf == null) { Log("no MeshFilter on " + TargetGoName); yield break; }
            Mesh src = mf.sharedMesh;
            if (src == null) { Log("no sharedMesh on " + TargetGoName); yield break; }

            Log("scaling " + TargetGoName + " by " + Scale +
                " (vCount=" + src.vertexCount +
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
                Log("expected Position in stream 0, got " + posStream);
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
                Log("vertex readback failed: " + NativeBridge.ErrToString(vbResult));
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
                Log("index readback failed: " + NativeBridge.ErrToString(ibResult));
                yield break;
            }

            // ---- position rewrite: world → local × Scale ----
            // Verts came back in WORLD space (static batching baked
            // the renderer's matrix into the vertex data). Once we
            // assign a new mesh the renderer goes back to using its
            // transform's matrix, so we have to invert the transform
            // first; renderer then re-applies it and ends up at the
            // correct (scaled) world position.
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

            Log("done. new bounds=" + dst.bounds);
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
