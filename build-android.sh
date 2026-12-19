#!/usr/bin/env bash
# Builds the Android Bootstrap to Output/<Config>/linux-bionic-arm64/libmain.so
# Usage: ./build-android.sh [debug|release] [extra dotnet args...]
set -euo pipefail
cd "$(dirname "$0")"

CONFIG="${1:-debug}"
[[ $# -gt 0 ]] && shift
CONFIG="${CONFIG,,}"
CONFIG="${CONFIG^}"

: "${ANDROID_NDK_ROOT:?set ANDROID_NDK_ROOT to an NDK r27 or newer}"

# Git Bash gives /f/... paths, dotnet needs F:/...
SOLUTION_DIR="$(pwd -W 2>/dev/null || pwd)/"

# the NDK .cmd wrappers are run from the project dir, which cmd skips when this is set
unset NoDefaultCurrentDirectoryInExePath

# SolutionDir: the Bootstrap includes shared source via $(SolutionDir), unset outside a .sln build
# SkipPublishAfterBuild: dotnet publish already publishes; the nested one would publish twice
dotnet publish MelonLoader.Bootstrap/MelonLoader.Bootstrap.csproj \
    -r linux-bionic-arm64 \
    -c "$CONFIG" \
    -p:Platform=arm64 \
    -p:DisableUnsupportedError=true \
    -p:PublishAotUsingRuntimePack=true \
    -p:SkipPublishAfterBuild=true \
    -p:SolutionDir="$SOLUTION_DIR" \
    -nologo "$@"

OUT="Output/$CONFIG/linux-bionic-arm64/libmain.so"
[[ -f "$OUT" ]] || { echo "build finished but $OUT is missing" >&2; exit 1; }
echo "Built $OUT"
