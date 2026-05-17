use anyhow::Result;
use clap::{Parser, Subcommand};
use std::path::PathBuf;

mod dump;
mod proto;

#[derive(Parser)]
#[command(name = "kad-save-cli", version, about = "Inspector for KAD .kad workspace files")]
struct Cli {
    #[command(subcommand)]
    command: Command,
}

#[derive(Subcommand)]
enum Command {
    /// Dump a .kad (workspace) file as text. File type is auto-detected
    /// from the KAD magic-byte header.
    Dump {
        /// Path to a .kad file.
        file: PathBuf,
    },
}

fn main() -> Result<()> {
    let cli = Cli::parse();
    match cli.command {
        Command::Dump { file } => dump::dump(&file),
    }
}
