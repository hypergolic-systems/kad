// Link the macOS OpenGL framework when building for macOS.
// `glGetBufferSubData` + a couple of related calls live in the
// deprecated-but-still-shipped OpenGL.framework; on KSP 1.12.5
// (Unity 2019.4 running OpenGL 4.1 via Apple's GL-on-Metal driver)
// that's where the VBO readback path resolves to.

fn main() {
    let target_os = std::env::var("CARGO_CFG_TARGET_OS").unwrap_or_default();
    if target_os == "macos" {
        println!("cargo:rustc-link-lib=framework=OpenGL");
    }
}
