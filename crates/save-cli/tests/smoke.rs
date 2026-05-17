//! End-to-end smoke test: build a tiny KadFile in Rust, prepend the
//! KAD header, write to a temp file, spawn the kad-save-cli binary
//! against it, and assert that the dump contains the expected markers.
//!
//! The crate proto module is not exposed outside the bin, so we
//! re-include the generated types here via the same OUT_DIR trick.

use prost::Message;
use std::io::Write;
use std::process::Command;

#[allow(clippy::all)]
mod proto {
    include!(concat!(env!("OUT_DIR"), "/kad.v1.rs"));
}

#[test]
fn dump_roundtrip() {
    let kf = proto::KadFile {
        workspace: Some(proto::Workspace {
            metadata: Some(proto::WorkspaceMetadata {
                name: "smoke-workspace".into(),
                description: "round-trip test".into(),
                created_unix_ms: 1_700_000_000_000,
                modified_unix_ms: 1_700_000_001_000,
                created_by_version: "0.0.0-test".into(),
            }),
            sheets: vec![proto::Sheet {
                metadata: Some(proto::SheetMetadata {
                    id: "sheet-0".into(),
                    name: "main".into(),
                    description: String::new(),
                }),
                crafts: vec![proto::Craft {
                    metadata: Some(proto::CraftMetadata {
                        id: "craft-0".into(),
                        name: "scout".into(),
                        description: String::new(),
                        facility: 1,
                        vessel_type: 0,
                        thumbnail: vec![],
                    }),
                    parts: vec![proto::Part {
                        id: "part-0".into(),
                        type_id: "mk1pod_v2".into(),
                        position: Some(proto::Vec3 { x: 0.0, y: 1.0, z: 0.0 }),
                        rotation: Some(proto::Quat { x: 0.0, y: 0.0, z: 0.0, w: 1.0 }),
                    }],
                }],
            }],
        }),
        thumbnail: vec![],
    };

    let mut buf = Vec::new();
    // Header: KAD + 'W' + LE u32 version=1
    buf.write_all(b"KADW").unwrap();
    buf.write_all(&1u32.to_le_bytes()).unwrap();
    kf.encode(&mut buf).unwrap();

    let tmp = std::env::temp_dir().join("kad-save-cli-smoke.kad");
    std::fs::write(&tmp, &buf).unwrap();

    // Locate the binary built by cargo for this test run.
    let exe = env!("CARGO_BIN_EXE_kad-save-cli");
    let out = Command::new(exe)
        .args(["dump", tmp.to_str().unwrap()])
        .output()
        .expect("run kad-save-cli");

    assert!(
        out.status.success(),
        "kad-save-cli exited {}: stderr={}",
        out.status,
        String::from_utf8_lossy(&out.stderr)
    );
    let stdout = String::from_utf8_lossy(&out.stdout);
    assert!(stdout.contains("KAD file type='W' version=1"), "missing header line: {stdout}");
    assert!(stdout.contains("Workspace: smoke-workspace"), "missing workspace name: {stdout}");
    assert!(stdout.contains("mk1pod_v2"), "missing part type_id: {stdout}");
    assert!(stdout.contains("Facility: VAB"), "missing facility decode: {stdout}");
}
