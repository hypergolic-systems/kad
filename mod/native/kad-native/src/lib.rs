// The crate's lib name is intentionally CamelCase to match
// `[DllImport("KadNative")]` on the managed side without per-OS
// remapping. Suppress the snake-case lint for the crate root.
#![allow(non_snake_case)]

// KadNative — Unity native plugin entry points + GPU buffer
// readback for KSP's static-batched VAB wall meshes.
//
// Implementation note on UnityPluginLoad: Unity only invokes that
// hook for plugins registered via the PluginImporter at Editor
// build time. KSP mods install plugins by dropping the .dylib /
// .dll into GameData/<mod>/Plugins/ and reaching them via
// `[DllImport]`, which dlopens the library lazily on first call —
// `UnityPluginLoad` is *never* triggered for those, so we can't
// rely on it to capture the IUnityGraphicsMetal vtable. We bypass
// the issue entirely by going to Metal directly: a startup probe
// just asks Metal for the system default device, and readback
// calls use the source MTLBuffer's own `.device` property (which
// is, by definition, the same device Unity allocated it on — works
// even on multi-GPU Macs).

#[cfg(target_os = "macos")]
mod platform_metal;
#[cfg(target_os = "macos")]
mod platform_gl;

use std::os::raw::{c_char, c_int};
use std::ptr;

// Status codes returned to managed code. Stable across builds.
pub const KAD_OK: c_int = 0;
pub const KAD_ERR_BAD_ARGS: c_int = -1;
// -2/-3/-4 were Metal-path-only error codes; kept reserved so the
// numeric mapping on the C# side doesn't drift if we re-add a
// Metal backend later.
#[allow(dead_code)]
pub const KAD_ERR_NO_DEVICE: c_int = -2;

/// Trivial sanity check. Returns 42 if the plugin loaded and
/// P/Invoke is wired correctly. Mostly useful as a positive
/// signal in the KSP.log when chasing "did the dylib load?".
#[no_mangle]
pub extern "C" fn kad_ping() -> c_int {
    42
}

// kad_buffer_length was a Metal-specific diagnostic — KSP runs the
// OpenGL backend on macOS, so `Mesh.GetNativeVertexBufferPtr` hands
// us a GLuint VBO name (small integer), not an `id<MTLBuffer>`.
// Buffer reads are now handled by `platform_gl::kad_submit_vbo_readback`
// and friends, executed on the render thread via
// `GL.IssuePluginEvent`.

/// Copies the name of Metal's system default device into `buf`
/// as a null-terminated UTF-8 string. Returns the number of bytes
/// written (excluding terminator), or a negative KAD_ERR_*.
/// On non-macOS platforms returns KAD_ERR_UNSUPPORTED_PLATFORM.
#[no_mangle]
pub unsafe extern "C" fn kad_default_device_name(
    buf: *mut c_char,
    max_len: u32,
) -> c_int {
    if buf.is_null() || max_len == 0 {
        return KAD_ERR_BAD_ARGS;
    }

    #[cfg(target_os = "macos")]
    {
        match platform_metal::default_device_name() {
            Some(name) => write_cstr(name.as_bytes(), buf, max_len),
            None => KAD_ERR_NO_DEVICE,
        }
    }
    #[cfg(not(target_os = "macos"))]
    {
        let _ = (buf, max_len);
        KAD_ERR_UNSUPPORTED_PLATFORM
    }
}

// kad_read_buffer was the Metal blit-readback. Replaced by the
// OpenGL submit/poll pair in platform_gl: callers submit a request,
// trigger `GL.IssuePluginEvent`, and pick up the result once the
// render thread has run our callback.

/// Helper: copy `bytes` into `buf` as null-terminated UTF-8.
/// Truncates if the buffer is too short. Returns bytes written
/// (excluding the terminator).
unsafe fn write_cstr(bytes: &[u8], buf: *mut c_char, max_len: u32) -> c_int {
    let n = bytes.len().min(max_len as usize - 1);
    ptr::copy_nonoverlapping(bytes.as_ptr() as *const c_char, buf, n);
    *buf.add(n) = 0;
    n as c_int
}
