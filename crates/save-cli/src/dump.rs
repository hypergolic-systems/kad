//! `dump` subcommand — reads the 8-byte KAD header, decodes the proto
//! payload (KadFile), and writes a structured text dump.
//!
//! Wire format mirrors `mod/Kad/src/Persistence/KadFileFormat.cs`:
//!   bytes 0..3: 'K' 'A' 'D'
//!   byte  3:    'W' (workspace)
//!   bytes 4..8: u32 LE version
//!   bytes 8..:  prost-encoded KadFile

use anyhow::{bail, Context, Result};
use prost::Message;
use std::fs::File;
use std::io::Read;
use std::path::Path;

use crate::proto::*;

const MAGIC: [u8; 3] = *b"KAD";

pub fn dump(path: &Path) -> Result<()> {
    let mut file = File::open(path).with_context(|| format!("open {}", path.display()))?;
    let mut header = [0u8; 8];
    file.read_exact(&mut header).context("read KAD header")?;

    if header[..3] != MAGIC {
        bail!(
            "Invalid KAD magic: {:?}",
            String::from_utf8_lossy(&header[..3])
        );
    }
    let kind = header[3] as char;
    let version = u32::from_le_bytes([header[4], header[5], header[6], header[7]]);

    println!("KAD file type='{kind}' version={version}");

    let mut payload = Vec::new();
    file.read_to_end(&mut payload).context("read payload")?;

    match kind {
        'W' => {
            let kf = KadFile::decode(payload.as_slice()).context("decode KadFile")?;
            dump_kad_file(&kf);
        }
        other => bail!("Unknown KAD file type: '{other}'"),
    }
    Ok(())
}

// --- Top-level dumpers -----------------------------------------------------

fn dump_kad_file(kf: &KadFile) {
    let Some(ws) = &kf.workspace else {
        println!("(no workspace)");
        return;
    };
    if !kf.thumbnail.is_empty() {
        println!("Thumbnail: {} bytes", kf.thumbnail.len());
    }
    dump_workspace(ws);
}

fn dump_workspace(ws: &Workspace) {
    if let Some(m) = &ws.metadata {
        println!("Workspace: {}", m.name);
        if !m.description.is_empty() {
            println!("Description: {}", m.description);
        }
        if m.created_unix_ms != 0 {
            println!("Created: {}ms (unix)", m.created_unix_ms);
        }
        if m.modified_unix_ms != 0 {
            println!("Modified: {}ms (unix)", m.modified_unix_ms);
        }
        if !m.created_by_version.is_empty() {
            println!("Created by: KAD {}", m.created_by_version);
        }
    }
    println!("Sheets ({}):", ws.sheets.len());
    for (i, sheet) in ws.sheets.iter().enumerate() {
        println!();
        println!("--- Sheet [{i}] ---");
        dump_sheet(sheet, 0);
    }
}

fn dump_sheet(sheet: &Sheet, indent: usize) {
    let p = pad(indent);
    if let Some(m) = &sheet.metadata {
        println!("{p}Id: {}", m.id);
        println!("{p}Name: {}", m.name);
        if !m.description.is_empty() {
            println!("{p}Description: {}", m.description);
        }
    }
    println!("{p}Crafts ({}):", sheet.crafts.len());
    for (i, craft) in sheet.crafts.iter().enumerate() {
        println!();
        println!("{p}  --- Craft [{i}] ---");
        dump_craft(craft, indent + 2);
    }
}

fn dump_craft(craft: &Craft, indent: usize) {
    let p = pad(indent);
    if let Some(m) = &craft.metadata {
        println!("{p}Id: {}", m.id);
        println!("{p}Name: {}", m.name);
        if !m.description.is_empty() {
            println!("{p}Description: {}", m.description);
        }
        let facility = match m.facility {
            1 => "VAB".to_string(),
            2 => "SPH".to_string(),
            n => format!("Unknown({n})"),
        };
        println!("{p}Facility: {}, VesselType: {}", facility, m.vessel_type);
        if !m.thumbnail.is_empty() {
            println!("{p}Thumbnail: {} bytes", m.thumbnail.len());
        }
    }
    println!("{p}Parts ({}):", craft.parts.len());
    for part in &craft.parts {
        dump_part(part, indent + 2);
    }
}

fn dump_part(part: &Part, indent: usize) {
    let p = pad(indent);
    let pos = part
        .position
        .as_ref()
        .map(|v| format!("({:.3}, {:.3}, {:.3})", v.x, v.y, v.z))
        .unwrap_or_else(|| "(no pos)".to_string());
    let rot = part
        .rotation
        .as_ref()
        .map(|q| format!("({:.4}, {:.4}, {:.4}, {:.4})", q.x, q.y, q.z, q.w))
        .unwrap_or_else(|| "(no rot)".to_string());
    println!("{p}[{}] type={} pos={} rot={}", part.id, part.type_id, pos, rot);
}

// --- Helpers ---------------------------------------------------------------

fn pad(n: usize) -> String {
    " ".repeat(n)
}
