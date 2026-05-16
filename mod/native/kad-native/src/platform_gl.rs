// OpenGL backend for buffer readback.
//
// Unity's `Mesh.GetNativeVertexBufferPtr` under the OpenGL backend
// returns a `GLuint` VBO name (a small unsigned integer, not a
// pointer). Reading the bytes back requires a `glGetBufferSubData`
// call against the GL context Unity owns — that means dispatching
// from C# to the *render thread* via `GL.IssuePluginEvent`, which
// fires our `on_render_event` function with the GL context current.
//
// Flow:
//   1. C# pins its destination byte[] and calls
//      `kad_submit_vbo_readback(target, vbo, offset, size, dst)`,
//      which parks the request in PENDING.
//   2. C# triggers the render thread via
//      `GL.IssuePluginEvent(kad_get_render_event_func(), 0)`.
//   3. Unity runs `on_render_event` on the render thread; it
//      consumes the pending request, executes the GL call,
//      records the result, and flips `done = true`.
//   4. C# polls `kad_is_readback_done()` (yielding frames in a
//      coroutine), then reads `kad_get_readback_result()` to find
//      out how many bytes were copied (or which error code).
//
// One pending request at a time; the next submit while still
// pending returns KAD_ERR_BUSY. That's enough for the wall-mesh
// readback (a handful of buffers at scene load, sequential).

use std::ffi::c_void;
use std::os::raw::c_int;
use std::sync::Mutex;

use crate::{KAD_ERR_BAD_ARGS, KAD_OK};

pub const KAD_ERR_BUSY: c_int = -10;
pub const KAD_ERR_NO_REQUEST: c_int = -11;
pub const KAD_ERR_GL_ERROR: c_int = -12;

// Spec-defined GL_*_BUFFER target enums. Kept here for
// documentation; the C# side passes the literal values when
// submitting a readback, so the constants aren't referenced
// directly from Rust.
#[allow(dead_code)]
pub const GL_ARRAY_BUFFER: u32 = 0x8892;
#[allow(dead_code)]
pub const GL_ELEMENT_ARRAY_BUFFER: u32 = 0x8893;

// macOS ships glBindBuffer / glGetBufferSubData / glGetError as
// part of the OpenGL framework. `extern "system"` with the
// undecorated C names binds directly; `build.rs` adds the
// `framework=OpenGL` link flag.
extern "system" {
    fn glBindBuffer(target: u32, buffer: u32);
    fn glGetBufferSubData(target: u32, offset: isize, size: isize, data: *mut c_void);
    fn glGetError() -> u32;
}

struct Pending {
    target: u32,
    vbo: u32,
    offset: isize,
    size: isize,
    // Stored as usize so the struct is `Send` — the C# side pins
    // its destination byte[] for the lifetime of the request, so
    // the pointer stays valid across the main→render-thread hop.
    dst: usize,
    done: bool,
    result: c_int,
}

static PENDING: Mutex<Option<Pending>> = Mutex::new(None);

/// Park a buffer-readback request to be executed on the next
/// render-thread event. Returns KAD_OK on success or
/// KAD_ERR_BUSY if a previous request hasn't been consumed yet.
#[no_mangle]
pub unsafe extern "C" fn kad_submit_vbo_readback(
    target: u32,
    vbo: u32,
    offset: u64,
    size: u64,
    dst: *mut u8,
) -> c_int {
    if dst.is_null() || size == 0 || vbo == 0 {
        return KAD_ERR_BAD_ARGS;
    }
    let mut guard = PENDING.lock().unwrap();
    if let Some(req) = guard.as_ref() {
        if !req.done {
            return KAD_ERR_BUSY;
        }
    }
    *guard = Some(Pending {
        target,
        vbo,
        offset: offset as isize,
        size: size as isize,
        dst: dst as usize,
        done: false,
        result: 0,
    });
    KAD_OK
}

/// Pointer to the function `GL.IssuePluginEvent` will invoke on
/// the render thread. Stable for the lifetime of the dylib —
/// safe to cache on the C# side.
#[no_mangle]
pub extern "C" fn kad_get_render_event_func() -> *mut c_void {
    on_render_event as *mut c_void
}

/// 1 if the last submitted request has completed, 0 otherwise.
#[no_mangle]
pub extern "C" fn kad_is_readback_done() -> c_int {
    match PENDING.lock().unwrap().as_ref() {
        Some(p) if p.done => 1,
        _ => 0,
    }
}

/// Result of the last completed request: bytes copied on success,
/// or a negative KAD_ERR_*. Returns KAD_ERR_NO_REQUEST if no
/// completed request is parked. Consumes the request — next call
/// returns KAD_ERR_NO_REQUEST until another is submitted.
#[no_mangle]
pub extern "C" fn kad_take_readback_result() -> c_int {
    let mut guard = PENDING.lock().unwrap();
    let result = match guard.as_ref() {
        Some(p) if p.done => p.result,
        _ => return KAD_ERR_NO_REQUEST,
    };
    *guard = None;
    result
}

extern "system" fn on_render_event(_event_id: i32) {
    let mut guard = PENDING.lock().unwrap();
    let req = match guard.as_mut() {
        Some(r) if !r.done => r,
        _ => return,
    };

    unsafe {
        // Drain any latent error so our glGetError() actually
        // reflects whatever glGetBufferSubData reports.
        while glGetError() != 0 {}

        glBindBuffer(req.target, req.vbo);
        glGetBufferSubData(req.target, req.offset, req.size, req.dst as *mut c_void);
        // Unbind to leave the GL state how Unity expects it.
        glBindBuffer(req.target, 0);

        let err = glGetError();
        if err != 0 {
            // Surface the GL error as a sentinel; C# logs the
            // string version. We're not yet plumbing the actual
            // GLenum out — most failures here would be a stale
            // VBO id or wrong target, which we can spot from the
            // input parameters in the log.
            req.result = KAD_ERR_GL_ERROR;
        } else {
            req.result = req.size as c_int;
        }
    }
    req.done = true;
}
