# KAD — Kerbal Assembly Designer build orchestration.
#
# DRAGONGLASS_PATH must point at a Dragonglass checkout — the mod
# depends on Dragonglass at runtime for its UI overlay. `just` forwards
# the variable to MSBuild via the env, where Kad.csproj picks it up
# as $(DragonglassPath) and validates it.

# Export so it reaches `dotnet build` and any nested `just`.
export DRAGONGLASS_PATH := env_var_or_default("DRAGONGLASS_PATH", "")

default:
    @just --list

# --- Cross-repo (~/dev/dragonglass via $DRAGONGLASS_PATH) ---

# Validate $DRAGONGLASS_PATH points at a real Dragonglass checkout.
# Used as a dependency by ui-bootstrap (the symlink target) and
# implicitly by mod-build (csproj reads DLLs from $(DragonglassPath)).
_dragonglass-check:
    #!/usr/bin/env bash
    set -euo pipefail
    if [ -z "{{DRAGONGLASS_PATH}}" ]; then
        echo "error: DRAGONGLASS_PATH not set" >&2
        exit 1
    fi
    if [ ! -d "{{DRAGONGLASS_PATH}}/ui/packages/instruments" ]; then
        echo "error: DRAGONGLASS_PATH={{DRAGONGLASS_PATH}} doesn't look like a Dragonglass checkout" >&2
        exit 1
    fi

# --- UI (ui/) ---

# One-time setup: symlink Dragonglass into ui/external/, then npm install
# the workspace. Re-run after switching DRAGONGLASS_PATH.
ui-bootstrap: _dragonglass-check
    mkdir -p ui/external
    ln -sfn "{{DRAGONGLASS_PATH}}" ui/external/dragonglass
    cd ui && npm install

# Vite library-mode build → ui/apps/kad/dist/editor.js (deployed to
# GameData/Kad/UI/ by `just dist`). Typechecks first so build never
# ships a bundle that wouldn't pass CI.
ui-build: ui-bootstrap ui-typecheck
    cd ui && npm run build

# Vite dev server (handy for iterating on VabEditor.svelte standalone;
# real integration test still requires `just install` + KSP launch).
ui-dev: ui-bootstrap
    cd ui && npm run dev

# Project-graph TS check (root `npm run typecheck` is `tsc -b`) plus
# svelte-check on each workspace — the latter catches Svelte template
# errors and unused-class-field-style checks that `tsc -b` skips.
ui-typecheck: ui-bootstrap
    cd ui && npm run typecheck

# --- Proto (proto/ → mod/Kad/src/Persistence/Protos/Generated/) ---

# Regenerate C# proto bindings via protobuf-net's protogen.
# Output is gitignored — every fresh checkout must run this before build.
proto:
    mkdir -p mod/Kad/src/Persistence/Protos/Generated
    rm -f mod/Kad/src/Persistence/Protos/Generated/*.cs
    dotnet tool restore
    dotnet protogen --csharp_out=mod/Kad/src/Persistence/Protos/Generated --proto_path=proto '+oneof=enum' kad.proto

# --- Build ---

mod-build config="Release": proto
    cd mod/Kad && dotnet build -c {{config}}

# Build the Rust native plugin for the host platform. Output:
#   libKadNative.dylib on macOS, KadNative.dll on Windows.
# KSP 1.12.5 ships an x86_64 Mac binary (runs under Rosetta 2 on
# Apple Silicon), so the dylib targets x86_64-apple-darwin —
# anything else won't load into KSP's process.
native-build:
    #!/usr/bin/env bash
    set -euo pipefail
    case "$(uname -s)" in
        Darwin)
            cargo build --release -p kad-native --target x86_64-apple-darwin
            ;;
        MINGW*|MSYS*|CYGWIN*)
            cargo build --release -p kad-native --target x86_64-pc-windows-msvc
            ;;
        *)
            echo "error: native plugin not supported on $(uname -s)" >&2
            exit 1
            ;;
    esac

# --- save-cli (offline KAD file inspector) ---

save-cli-build:
    cargo build --release -p kad-save-cli

save-cli *args: save-cli-build
    target/release/kad-save-cli "$@"

save-cli-test:
    cargo test --release -p kad-save-cli

# --- Distribution ---

# Build the Kad.zip with KSP's expected GameData/Kad/ layout.
dist: mod-build native-build ui-build
    #!/usr/bin/env bash
    set -euo pipefail
    stage=$(mktemp -d)
    root="$stage/GameData/Kad"

    mkdir -p "$root/Plugins" "$root/UI"
    cp mod/Kad/build/Kad.dll "$root/Plugins/"
    # protobuf-net is a runtime dep of Kad.dll; nuget drops it next to
    # Kad.dll during build, ship it alongside so KSP's AssemblyLoader
    # can resolve it.
    cp mod/Kad/build/protobuf-net.dll "$root/Plugins/"
    case "$(uname -s)" in
        Darwin)
            cp target/x86_64-apple-darwin/release/libKadNative.dylib "$root/Plugins/"
            ;;
        MINGW*|MSYS*|CYGWIN*)
            cp target/x86_64-pc-windows-msvc/release/KadNative.dll "$root/Plugins/"
            ;;
    esac
    # UI bundle — Dragonglass importmap exposes these as @kad/<file>
    cp -R ui/apps/kad/dist/. "$root/UI/"
    cp LICENSE "$root/"

    mkdir -p release
    out="{{justfile_directory()}}/release/Kad.zip"
    rm -f "$out"
    cd "$stage"
    case "$(uname -s)" in
        MINGW*|MSYS*|CYGWIN*)
            src_win=$(cygpath -w "$PWD/GameData")
            out_win=$(cygpath -w "$out")
            powershell.exe -NoProfile -Command "Compress-Archive -Path '$src_win' -DestinationPath '$out_win' -Force" >/dev/null
            ;;
        *)
            zip -qr "$out" GameData/
            ;;
    esac
    rm -rf "$stage"
    echo "Built → release/Kad.zip"

# --- Install ---

# Build and install into a KSP directory.
#   just install ~/KSP_osx
#   just install ~/Documents/KSP_win64
install ksp_path: dist
    #!/usr/bin/env bash
    set -euo pipefail
    ksp="{{ksp_path}}"

    if [ ! -d "$ksp" ]; then
        echo "error: KSP directory not found: $ksp" >&2
        exit 1
    fi
    if [ ! -d "$ksp/GameData" ]; then
        echo "error: $ksp/GameData missing — is this really a KSP root?" >&2
        exit 1
    fi

    rm -rf "$ksp/GameData/Kad"

    case "$(uname -s)" in
        MINGW*|MSYS*|CYGWIN*)
            src_win=$(cygpath -w "release/Kad.zip")
            dst_win=$(cygpath -w "$ksp")
            powershell.exe -NoProfile -Command "Expand-Archive -Path '$src_win' -DestinationPath '$dst_win' -Force"
            ;;
        Darwin)
            ditto -x -k release/Kad.zip "$ksp"
            ;;
        *)
            unzip -qo release/Kad.zip -d "$ksp"
            ;;
    esac
    echo "Installed → $ksp/GameData/Kad/"

# --- Cleanup ---

clean:
    rm -rf mod/Kad/build mod/Kad/obj mod/Kad/src/Persistence/Protos/Generated release
    cargo clean
    rm -rf ui/apps/kad/dist ui/apps/kad/.vite ui/**/tsconfig.tsbuildinfo
