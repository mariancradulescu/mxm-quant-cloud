#!/usr/bin/env bash
# Compileaza harness-ul E513 impreuna cu src/Mxm.Core dintr-un checkout al repo-ului.
# Utilizare: bash build.sh <cale_repo_mxm_quant_cloud> [director_iesire]
set -euo pipefail
REPO="${1:?cale repo}"
OUT="${2:-$(dirname "$0")/publish}"
HERE="$(cd "$(dirname "$0")" && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-/workspace/tools/dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
CORE="$REPO/src/Mxm.Core/Mxm.Core.csproj"
test -f "$CORE" || { echo "LIPSA $CORE"; exit 2; }
dotnet build "$HERE/E513Replay.csproj" -c Release -p:MXM_CORE_CSPROJ="$CORE" -o "$OUT"
echo "BUILD_OK $OUT/Mxm.Replay.dll"
