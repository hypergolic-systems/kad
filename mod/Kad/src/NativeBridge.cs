// P/Invoke surface for the KadNative Rust plugin
// (libKadNative.dylib on macOS). KSP on macOS runs the OpenGL
// backend (Unity 2019.4 default; Metal isn't compiled in for this
// KSP build), so `Mesh.GetNativeVertexBufferPtr` returns a GLuint
// VBO name rather than a Metal buffer pointer. Buffer readback
// happens on the render thread via `GL.IssuePluginEvent` —
// see kad_submit_vbo_readback below + the C# coroutine helper.

using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Kad
{
    internal static class NativeBridge
    {
        public const int KadOk = 0;
        public const int KadErrBadArgs = -1;
        public const int KadErrNoDevice = -2;
        public const int KadErrBlitFailed = -3;
        public const int KadErrUnsupportedPlatform = -4;
        public const int KadErrBusy = -10;
        public const int KadErrNoRequest = -11;
        public const int KadErrGlError = -12;

        // GL buffer-target enums used as the `target` argument to
        // SubmitVboReadback. Values match OpenGL spec.
        public const uint GlArrayBuffer = 0x8892;
        public const uint GlElementArrayBuffer = 0x8893;

        private const string Library = "KadNative";

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int kad_ping();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int kad_default_device_name(byte[] buf, uint max_len);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int kad_submit_vbo_readback(
            uint target, uint vbo, ulong offset, ulong size, IntPtr dst);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr kad_get_render_event_func();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int kad_is_readback_done();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int kad_take_readback_result();

        public static int Ping() => kad_ping();

        public static string DefaultDeviceName()
        {
            byte[] buf = new byte[256];
            int n = kad_default_device_name(buf, (uint)buf.Length);
            if (n <= 0) return null;
            return Encoding.UTF8.GetString(buf, 0, n);
        }

        /// <summary>
        /// Submit a buffer-readback request. `dst` is a pinned
        /// pointer into managed memory big enough to hold `size`
        /// bytes; the caller must keep the underlying object
        /// pinned until the request completes (use a GCHandle
        /// with GCHandleType.Pinned).
        /// </summary>
        public static int SubmitVboReadback(uint target, uint vbo, ulong offset, ulong size, IntPtr dst)
            => kad_submit_vbo_readback(target, vbo, offset, size, dst);

        /// <summary>
        /// Function pointer to pass to `GL.IssuePluginEvent`. The
        /// native side runs the parked readback on the render
        /// thread when Unity invokes this function.
        /// </summary>
        public static IntPtr GetRenderEventFunc() => kad_get_render_event_func();

        public static bool IsReadbackDone() => kad_is_readback_done() == 1;

        /// <summary>
        /// Consume the result of the last completed readback.
        /// Returns bytes copied on success (== size submitted), or
        /// a negative KAD_ERR_*. After this call, IsReadbackDone()
        /// reverts to false until the next submit.
        /// </summary>
        public static int TakeReadbackResult() => kad_take_readback_result();

        public static string ErrToString(int code)
        {
            switch (code)
            {
                case KadOk: return "OK";
                case KadErrBadArgs: return "ERR_BAD_ARGS";
                case KadErrNoDevice: return "ERR_NO_DEVICE";
                case KadErrBlitFailed: return "ERR_BLIT_FAILED";
                case KadErrUnsupportedPlatform: return "ERR_UNSUPPORTED_PLATFORM";
                case KadErrBusy: return "ERR_BUSY (readback already in flight)";
                case KadErrNoRequest: return "ERR_NO_REQUEST";
                case KadErrGlError: return "ERR_GL_ERROR";
                default: return code >= 0 ? code.ToString() : "ERR_UNKNOWN(" + code + ")";
            }
        }
    }
}
