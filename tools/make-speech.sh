#!/usr/bin/env bash
# Pre-record the quiz answers with Piper into src/DicteeValley.Web/wwwroot/audio (called by the web deploy.sh).
set -euo pipefail
cd "$(dirname "$0")/.."
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
PIPER_PY=${PIPER_PY:-$HOME/wyoming-services/piper/venv/bin/python}
VOICE=${VOICE:-$HOME/wyoming-services/piper/voices/fr_FR-siwis-medium.onnx}
LIST=$(mktemp)
trap 'rm -f "$LIST"' EXIT
dotnet run --project tools/SpeechList -v q -- src/DicteeValley/words src/DicteeValley/assets/conjugations.json > "$LIST"
"$PIPER_PY" tools/make_speech.py "$LIST" src/DicteeValley.Web/wwwroot/audio "$VOICE"
