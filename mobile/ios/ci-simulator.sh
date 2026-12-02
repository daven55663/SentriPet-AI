#!/bin/bash
# Runs the debug build on an iPhone simulator against the desktop's real phone server (PhoneSync and PhoneServer with
# five sample AIs, on 127.0.0.1 — the simulator shares the Mac's network): pairs with the link, checks that the app
# fetched and saved the snapshot, and takes screenshots in four languages, light and dark, plus every widget size.
# CI runs it after the simulator build; on a Mac: build first (see README.md), then `bash mobile/ios/ci-simulator.sh`.
set -euo pipefail
cd "$(dirname "$0")/../.."
OUT=mobile/ios/screenshots
APP=mobile/ios/build/Build/Products/Debug-iphonesimulator/SentriPet.app
BUNDLE=io.github.daven55663.sentripet
GROUP=group.io.github.daven55663.sentripet
rm -rf "$OUT"
mkdir -p "$OUT"
DEMO_OUT=$(mktemp)

dotnet build xplat/SentriPet.Tests/SentriPet.Tests.csproj -c Release -nologo -v q
dotnet xplat/SentriPet.Tests/bin/Release/net10.0/SentriPet.Tests.dll --phone-demo 47292 1200 127.0.0.1 mix > "$DEMO_OUT" &
DEMO=$!
trap 'kill $DEMO 2>/dev/null || true; rm -f "$DEMO_OUT"' EXIT
LINK=""
for _ in $(seq 1 60); do
  LINK=$(head -1 "$DEMO_OUT" 2>/dev/null || true)
  [[ "$LINK" == sentripet://* ]] && break
  sleep 1
done
[[ "$LINK" == sentripet://* ]] || { echo "The demo phone server did not start:"; cat "$DEMO_OUT"; exit 1; }

# the newest iPhone (preferably a Pro, not a Max) of the newest iOS runtime
UDID=$(xcrun simctl list devices available -j | python3 -c '
import json, re, sys
best = None
for runtime, devices in json.load(sys.stdin)["devices"].items():
    m = re.search(r"iOS-(\d+)-(\d+)", runtime)
    if not m:
        continue
    version = (int(m.group(1)), int(m.group(2)))
    for d in devices:
        name = d["name"]
        if not name.startswith("iPhone"):
            continue
        score = (version, "Pro" in name and "Max" not in name, name)
        if best is None or score > best[0]:
            best = (score, d["udid"])
if best:
    sys.stderr.write("iOS %d.%d\n" % best[0][0])
print(best[1] if best else "")
')
[ -n "$UDID" ] || { echo "No iPhone simulator"; xcrun simctl list devices available; exit 1; }
echo "Simulator: $(xcrun simctl list devices | grep "$UDID")"
xcrun simctl boot "$UDID" || true
xcrun simctl bootstatus "$UDID" -b
xcrun simctl status_bar "$UDID" override --time "9:41" --batteryState charged --batteryLevel 100 \
  --wifiBars 3 --cellularBars 4 || true
xcrun simctl install "$UDID" "$APP"

shot() { xcrun simctl io "$UDID" screenshot "$OUT/$1.png" > /dev/null; }
launch() { xcrun simctl launch --terminate-running-process "$UDID" "$BUNDLE" "$@" > /dev/null; }
ZH=(-AppleLanguages "(zh-Hant)" -AppleLocale zh_TW)

xcrun simctl ui "$UDID" appearance light
launch "${ZH[@]}" -unpair; sleep 5; shot zh-Hant-1-pair
launch "${ZH[@]}" -pair "$LINK"; sleep 12; shot zh-Hant-2-usage

# the app must have fetched, opened and saved the snapshot (in the App Group, or its own folder without one)
GROUP_DIR=$(xcrun simctl get_app_container "$UDID" "$BUNDLE" "$GROUP" 2> /dev/null || true)
DATA_DIR=$(xcrun simctl get_app_container "$UDID" "$BUNDLE" data)
SNAPSHOT=""
for f in "$GROUP_DIR/snapshot.json" "$DATA_DIR/Library/Application Support/snapshot.json"; do
  [ -f "$f" ] && SNAPSHOT="$f" && break
done
[ -n "$SNAPSHOT" ] || { echo "The app saved no snapshot (it did not reach the phone server)"; exit 1; }
python3 - "$SNAPSHOT" << 'EOF'
import json, sys
s = json.load(open(sys.argv[1], encoding="utf-8"))
names = [p["name"] for p in s["providers"]]
assert s["format"] == "sentripet-phone" and len(names) == 5, names
print("Snapshot on the phone:", ", ".join(names))
EOF

launch "${ZH[@]}" -scroll-details; sleep 8; shot zh-Hant-3-details
launch "${ZH[@]}" -show-picker; sleep 7; shot zh-Hant-4-picker
xcrun simctl ui "$UDID" appearance dark
launch "${ZH[@]}"; sleep 8; shot zh-Hant-5-dark
xcrun simctl ui "$UDID" appearance light
launch -AppleLanguages "(en)" -AppleLocale en_US; sleep 8; shot en-usage
launch -AppleLanguages "(ja)" -AppleLocale ja_JP; sleep 8; shot ja-usage
launch -AppleLanguages "(ko)" -AppleLocale ko_KR; sleep 8; shot ko-usage

# the phone server ran all the time, so no launch may have recorded a problem (a fetch cancelled at launch once did)
python3 - "$GROUP_DIR/Library/Preferences/$GROUP.plist" "$DATA_DIR/Library/Preferences/$BUNDLE.plist" << 'EOF'
import os, plistlib, sys
for path in sys.argv[1:]:
    if os.path.isfile(path):
        problem = plistlib.load(open(path, "rb")).get("sync.problem")
        assert not problem, "the app recorded a problem: %s" % problem
print("No problem recorded")
EOF

launch "${ZH[@]}" -render-widgets
for _ in $(seq 1 40); do
  [ -f "$DATA_DIR/Documents/widgets/done.txt" ] && break
  sleep 1
done
[ -f "$DATA_DIR/Documents/widgets/done.txt" ] || { echo "The widgets were not drawn"; exit 1; }
for f in "$DATA_DIR"/Documents/widgets/*.png; do cp "$f" "$OUT/widget-$(basename "$f")"; done

ls -la "$OUT"
