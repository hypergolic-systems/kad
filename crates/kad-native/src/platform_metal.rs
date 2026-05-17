// macOS Metal helpers — diagnostic only.
//
// We don't actually do GPU work via Metal in this build (KSP runs
// the OpenGL backend), but querying the system default Metal
// device's name is a useful startup probe: it confirms the
// `metal` crate works inside KSP's Rosetta'd process before
// committing to it for any real work. Future Metal-backed builds
// (if KSP ever exposes a Metal renderer) would expand this with
// blit-readback machinery; for now the file stays small.

use std::ffi::c_void;

extern "C" {
    fn objc_retain(obj: *mut c_void) -> *mut c_void;
}

pub fn default_device_name() -> Option<String> {
    let dev = metal::Device::system_default()?;
    Some(dev.name().to_owned())
}

#[allow(dead_code)]
fn _ensure_objc_retain_linked() {
    let _: unsafe extern "C" fn(*mut c_void) -> *mut c_void = objc_retain;
}
