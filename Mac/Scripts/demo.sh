#!/bin/zsh
# Legt build/demo mit künstlichen Dateien an. Mit --start öffnet sich Abu Cleaner damit; echte Dateien bleiben unberührt.
set -euo pipefail
cd "$(dirname "$0")/.."
root="$PWD/build/demo"; home="$root/Home"; lib="$home/Library"
rm -rf "$root"
mkdir -p "$home"/{Documents/Verträge,Desktop,Downloads,Pictures/2025,Movies,Music} "$lib"/{Caches,Logs,Preferences,LaunchAgents,"Application Support"} "$root/Applications" "$root/Temp" "$home/.Trash"
fill() { mkdir -p "$(dirname "$2")"; head -c "$1" /dev/urandom > "$2"; }   # Bytes, Ziel
age() { touch -t "$(date -v-"$1"d +%Y%m%d%H%M)" "$2"; }                     # Tage, Datei
app() {                                                                     # Name, Kennung, Bytes
  mkdir -p "$root/Applications/$1.app/Contents/MacOS"
  plutil -create xml1 "$root/Applications/$1.app/Contents/Info.plist"
  plutil -insert CFBundleIdentifier -string "$2" "$root/Applications/$1.app/Contents/Info.plist"
  plutil -insert CFBundleShortVersionString -string "2.4" "$root/Applications/$1.app/Contents/Info.plist"
  fill "$3" "$root/Applications/$1.app/Contents/MacOS/$1"
}
app Wellenfunk de.beispiel.wellenfunk 24000000
app Skizzenbuch de.beispiel.skizzenbuch 41000000
app "Kleine Buchhaltung" de.beispiel.buchhaltung 12000000

fill 18000000 "$lib/Caches/de.beispiel.wellenfunk/strom.db"
fill 9500000 "$lib/Caches/de.beispiel.skizzenbuch/vorschau.db"
fill 6200000 "$lib/Caches/Homebrew/downloads/paket.tar.gz"
fill 5000000 "$lib/Caches/com.apple.Beispiel/geschuetzt.db"
fill 2400000 "$lib/Logs/Skizzenbuch/verlauf.log"
fill 14000000 "$home/.npm/_cacache/inhalt"
fill 31000000 "$home/Downloads/Skizzenbuch-Installer.dmg"; age 60 "$home/Downloads/Skizzenbuch-Installer.dmg"
fill 7000000 "$home/Downloads/Urlaubsvideo.mp4.crdownload"; age 30 "$home/Downloads/Urlaubsvideo.mp4.crdownload"

fill 420000 "$lib/Application Support/Skizzenbuch/zeichnungen.db"
fill 3000 "$lib/Preferences/de.beispiel.skizzenbuch.plist"
fill 52000 "$lib/Saved Application State/de.beispiel.skizzenbuch.savedState/fenster.data"
plutil -create xml1 "$lib/LaunchAgents/de.beispiel.altdienst.plist"
plutil -insert Label -string de.beispiel.altdienst "$lib/LaunchAgents/de.beispiel.altdienst.plist"
plutil -insert Program -string /Applications/Gibt-es-nicht.app/Contents/MacOS/dienst "$lib/LaunchAgents/de.beispiel.altdienst.plist"

fill 125000000 "$home/Movies/Sommerfest 2023.mov"; age 700 "$home/Movies/Sommerfest 2023.mov"
fill 62000000 "$home/Documents/Archiv alter Rechner.zip"; age 1200 "$home/Documents/Archiv alter Rechner.zip"
fill 3100000 "$home/Documents/Verträge/Mietvertrag.pdf"; age 300 "$home/Documents/Verträge/Mietvertrag.pdf"
cat "$home/Documents/Verträge/Mietvertrag.pdf" > "$home/Downloads/Mietvertrag (1).pdf"
cat "$home/Documents/Verträge/Mietvertrag.pdf" > "$home/Desktop/Mietvertrag Kopie.pdf"
# Selbst gezeichnete Bilder: ein Motiv in drei Fassungen und einige andere
source Scripts/sdk.sh; pick_sdk
[[ -x build/demo-photos && build/demo-photos -nt Scripts/demo-photos.swift ]] || swiftc Scripts/demo-photos.swift -o build/demo-photos
build/demo-photos "$home/Pictures/2025"
cp -c "$home/Pictures/2025/Bergsee.jpg" "$home/Pictures/Bergsee.jpg"
fill 9000000 "$home/Music/Probe/Aufnahme.wav"

fill 3400000 "$root/Temp/entpackt-83121/rest.bin"; age 20 "$root/Temp/entpackt-83121/rest.bin"; age 20 "$root/Temp/entpackt-83121"
fill 22000000 "$home/.Trash/Alter Entwurf.key"
fill 1500000 "$home/.Trash/Notizen 2019.pdf"
plutil -create xml1 "$lib/LaunchAgents/de.beispiel.wellenfunk.updater.plist"
plutil -insert Label -string de.beispiel.wellenfunk.updater "$lib/LaunchAgents/de.beispiel.wellenfunk.updater.plist"
plutil -insert Program -string /bin/ls "$lib/LaunchAgents/de.beispiel.wellenfunk.updater.plist"
plutil -insert StartInterval -integer 7200 "$lib/LaunchAgents/de.beispiel.wellenfunk.updater.plist"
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
