#!/bin/zsh
# Legt build/demo mit künstlichen Dateien an. Mit --start öffnet sich Abu Cleaner damit; echte Dateien bleiben unberührt.
set -euo pipefail
cd "$(dirname "$0")/.."
root="$PWD/build/demo"; home="$root/Home"; lib="$home/Library"
rm -rf "$root"
mkdir -p "$home"/{Documents/Contracts,Desktop,Downloads,Pictures/2025,Movies,Music} "$lib"/{Caches,Logs,Preferences,LaunchAgents,"Application Support"} "$root/Applications" "$root/Temp" "$home/.Trash"
fill() { mkdir -p "$(dirname "$2")"; head -c "$1" /dev/urandom > "$2"; }   # Bytes, Ziel
age() { touch -t "$(date -v-"$1"d +%Y%m%d%H%M)" "$2"; }                     # Tage, Datei
app() {                                                                     # Name, Kennung, Bytes
  mkdir -p "$root/Applications/$1.app/Contents/MacOS"
  plutil -create xml1 "$root/Applications/$1.app/Contents/Info.plist"
  plutil -insert CFBundleIdentifier -string "$2" "$root/Applications/$1.app/Contents/Info.plist"
  plutil -insert CFBundleShortVersionString -string "2.4" "$root/Applications/$1.app/Contents/Info.plist"
  fill "$3" "$root/Applications/$1.app/Contents/MacOS/$1"
}
app "Ripple Radio" com.example.rippleradio 24000000
app "Doodle Desk" com.example.doodledesk 41000000
app "Tiny Ledger" com.example.tinyledger 12000000

fill 18000000 "$lib/Caches/com.example.rippleradio/stream.db"
fill 9500000 "$lib/Caches/com.example.doodledesk/preview.db"
fill 6200000 "$lib/Caches/Homebrew/downloads/package.tar.gz"
fill 5000000 "$lib/Caches/com.apple.Example/protected.db"
fill 2400000 "$lib/Logs/Doodle Desk/history.log"
fill 14000000 "$home/.npm/_cacache/content"
fill 31000000 "$home/Downloads/Doodle Desk Installer.dmg"; age 60 "$home/Downloads/Doodle Desk Installer.dmg"
fill 7000000 "$home/Downloads/Vacation video.mp4.crdownload"; age 30 "$home/Downloads/Vacation video.mp4.crdownload"

fill 420000 "$lib/Application Support/Doodle Desk/drawings.db"
fill 3000 "$lib/Preferences/com.example.doodledesk.plist"
fill 52000 "$lib/Saved Application State/com.example.doodledesk.savedState/window.data"
plutil -create xml1 "$lib/LaunchAgents/com.example.oldservice.plist"
plutil -insert Label -string com.example.oldservice "$lib/LaunchAgents/com.example.oldservice.plist"
plutil -insert Program -string /Applications/Not-there.app/Contents/MacOS/service "$lib/LaunchAgents/com.example.oldservice.plist"

fill 125000000 "$home/Movies/Summer party 2023.mov"; age 700 "$home/Movies/Summer party 2023.mov"
fill 62000000 "$home/Documents/Old computer archive.zip"; age 1200 "$home/Documents/Old computer archive.zip"
fill 3100000 "$home/Documents/Contracts/Lease.pdf"; age 300 "$home/Documents/Contracts/Lease.pdf"
cat "$home/Documents/Contracts/Lease.pdf" > "$home/Downloads/Lease (1).pdf"
cat "$home/Documents/Contracts/Lease.pdf" > "$home/Desktop/Lease copy.pdf"
# Selbst gezeichnete Bilder: ein Motiv in drei Fassungen und einige andere
source Scripts/sdk.sh; pick_sdk
[[ -x build/demo-photos && build/demo-photos -nt Scripts/demo-photos.swift ]] || swiftc Scripts/demo-photos.swift -o build/demo-photos
build/demo-photos "$home/Pictures/2025"
cp -c "$home/Pictures/2025/Mountain lake.jpg" "$home/Pictures/Mountain lake.jpg"
fill 9000000 "$home/Music/Rehearsal/Recording.wav"
# iCloud Drive: Dateien ohne belegten Platz stehen für „nur in iCloud“
drive="$lib/Mobile Documents/com~apple~CloudDocs"
cloud() { mkdir -p "$(dirname "$2")"; dd if=/dev/null of="$2" bs=1 seek="$1" count=0 2>/dev/null; age "$3" "$2"; }   # Bytes, Ziel, Tage
cloud 2840000000 "$drive/Videos/Summer party 2023.mov" 900
cloud 1360000000 "$drive/Old computer archive.zip" 1500
cloud 640000000 "$drive/Shared/Rehearsal recording.wav" 210
cloud 212000000 "$lib/Mobile Documents/com~apple~Keynote/Documents/Slides final.key" 95
cloud 48000000 "$drive/Work/House plans.pdf" 420
cloud 310000000 "$drive/Shared with me/Class trip.mov" 60
cloud 900000000 "$lib/Mobile Documents/iCloud~com~example~game/Documents/save.bin" 30
fill 26000000 "$drive/Videos/Balcony.mov"; age 40 "$drive/Videos/Balcony.mov"
fill 14000000 "$drive/Music/Demo song.wav"; age 300 "$drive/Music/Demo song.wav"
fill 6000000 "$drive/Work/Budget not uploaded.numbers"
fill 3200000 "$drive/Pictures/Garden.png"; age 610 "$drive/Pictures/Garden.png"
fill 40000 "$drive/Notes.txt"; fill 25000 "$drive/Work/Offer.docx"

fill 3400000 "$root/Temp/unpacked-83121/rest.bin"; age 20 "$root/Temp/unpacked-83121/rest.bin"; age 20 "$root/Temp/unpacked-83121"
fill 22000000 "$home/.Trash/Old draft.key"
fill 1500000 "$home/.Trash/Notes 2019.pdf"
plutil -create xml1 "$lib/LaunchAgents/com.example.rippleradio.updater.plist"
plutil -insert Label -string com.example.rippleradio.updater "$lib/LaunchAgents/com.example.rippleradio.updater.plist"
plutil -insert Program -string /bin/ls "$lib/LaunchAgents/com.example.rippleradio.updater.plist"
plutil -insert StartInterval -integer 7200 "$lib/LaunchAgents/com.example.rippleradio.updater.plist"
# Erfundener Speicherverlauf der letzten Wochen
mkdir -p "$lib/Application Support/Abu Cleaner"
python3 - "$lib/Application Support/Abu Cleaner/speicherverlauf.json" <<'PY'
import json, sys, time
free = [410, 402, 398, 371, 380, 352, 349, 330, 318, 322, 296, 301]
now = time.time() - 978307200
json.dump([{"date": now - 86400 * 2 * (len(free) - i), "available": f * 10**6, "total": 10**9} for i, f in enumerate(free)], open(sys.argv[1], "w"))
PY
echo "Demo-Daten: $root"
if [[ "${1:-}" == "--start" ]]; then open -n "../dist/Abu Cleaner.app" --args --demo "$root" "${@:2}"; fi
