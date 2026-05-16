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

# --- Build ---

mod-build config="Release":
    cd mod/Kad && dotnet build -c {{config}}

# --- Distribution ---

# Build the Kad.zip with KSP's expected GameData/Kad/ layout.
dist: mod-build
    #!/usr/bin/env bash
    set -euo pipefail
    stage=$(mktemp -d)
    root="$stage/GameData/Kad"

    mkdir -p "$root/Plugins"
    cp mod/Kad/build/Kad.dll "$root/Plugins/"
    cp mod/Kad/build/0Harmony.dll "$root/Plugins/"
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
    rm -rf mod/Kad/build mod/Kad/obj release
