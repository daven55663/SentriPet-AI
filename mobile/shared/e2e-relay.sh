#!/bin/bash
# "Away from home" end to end (#51), without any account or server: the relay on this computer (relay/dev.mjs), the
# desktop's real phone sync with sample numbers and --relay (SentriPet.Tests --phone-demo), and the stand-in phone
# (check-vectors.mjs). The phone gets the remote pass on the "same Wi-Fi" (127.0.0.1), then reads the relay's copy with
# it, registers for notifications and waits for a sealed "done" through the relay.
# Build first (dotnet build xplat/SentriPet.Tests -c Release); DOTNET may name the dotnet executable.
set -euo pipefail
cd "$(dirname "$0")/../.."
DOTNET=${DOTNET:-dotnet}
OUT=$(mktemp -d)
RELAY_PORT=${RELAY_PORT:-8787}
DEMO_PORT=${DEMO_PORT:-47293}

node relay/dev.mjs "$RELAY_PORT" > "$OUT/relay.log" 2>&1 &
RELAY=$!
"$DOTNET" xplat/SentriPet.Tests/bin/Release/net10.0/SentriPet.Tests.dll --phone-demo "$DEMO_PORT" 120 127.0.0.1 a \
  --relay "http://127.0.0.1:$RELAY_PORT" > "$OUT/demo.log" 2>&1 &
DEMO=$!
trap 'kill $RELAY $DEMO 2>/dev/null || true; echo "--- relay"; cat "$OUT/relay.log"; rm -rf "$OUT"' EXIT

LINK=""
for _ in $(seq 1 60); do
  LINK=$(head -1 "$OUT/demo.log" 2>/dev/null | tr -d '\r' || true)
  [[ "$LINK" == sentripet://* ]] && break
  sleep 1
done
[[ "$LINK" == sentripet://* ]] || { echo "The demo phone server did not start:"; cat "$OUT/demo.log"; exit 1; }

node mobile/shared/check-vectors.mjs --fetch "$LINK" --away --expect-push
