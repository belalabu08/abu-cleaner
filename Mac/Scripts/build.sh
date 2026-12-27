#!/bin/zsh
# Baut dist/Abu Cleaner.app für Apple-Chips und Intel. Mit --zip entsteht zusätzlich ein Archiv zum Weitergeben,
# mit --probe nur eine schnelle Fassung für diesen Mac.
set -euo pipefail
cd "$(dirname "$0")/.."
source Scripts/sdk.sh; pick_sdk
mkdir -p build ../dist
archs=(arm64 x86_64); mode=(-O -whole-module-optimization)
if [[ "${1:-}" == "--probe" ]]; then archs=("$(uname -m)"); mode=(-Onone); fi

if [[ ! -f build/AbuCleaner.icns || Scripts/make-icon.swift -nt build/AbuCleaner.icns || Sources/Shared/LightCore.swift -nt build/AbuCleaner.icns ]]; then
  swiftc -parse-as-library -target "$(uname -m)-apple-macosx14.0" Sources/Shared/LightCore.swift Scripts/make-icon.swift -o build/make-icon
  build/make-icon build/AbuCleaner.iconset
  iconutil -c icns build/AbuCleaner.iconset -o build/AbuCleaner.icns
fi

jobs=()
for arch in $archs; do
  swiftc -swift-version 6 $mode -parse-as-library -module-name AbuCleaner \
    -target "$arch-apple-macosx14.0" Sources/Core/*.swift Sources/Shared/*.swift Sources/App/*.swift -o "build/AbuCleaner-$arch" &
  jobs+=($!)
  # Widget: eine App-Erweiterung, deren Einstieg das System vorgibt.
  swiftc -swift-version 6 $mode -parse-as-library -application-extension -module-name AbuCleanerWidget \
    -target "$arch-apple-macosx14.0" Sources/Shared/*.swift Sources/Widget/*.swift \
    -Xlinker -e -Xlinker _NSExtensionMain -o "build/AbuCleanerWidget-$arch" &
  jobs+=($!)
done
for job in $jobs; do wait "$job"; done

app="build/Abu Cleaner.app"
rm -rf "$app"; mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
lipo -create build/AbuCleaner-$^archs -output "$app/Contents/MacOS/AbuCleaner"
cp Resources/Info.plist "$app/Contents/Info.plist"
cp -R Resources/en.lproj Resources/de.lproj "$app/Contents/Resources/"
cp build/AbuCleaner.icns "$app/Contents/Resources/AbuCleaner.icns"
widget="$app/Contents/PlugIns/AbuCleanerWidget.appex"
mkdir -p "$widget/Contents/MacOS"
lipo -create build/AbuCleanerWidget-$^archs -output "$widget/Contents/MacOS/AbuCleanerWidget"
cp Resources/Widget-Info.plist "$widget/Contents/Info.plist"
# Immer dasselbe Zertifikat, damit macOS den Festplattenvollzugriff über Updates hinweg behält (siehe sign.sh).
source Scripts/sign.sh; open_signature
codesign --force --options runtime --timestamp=none --entitlements Resources/Widget.entitlements --keychain "$SIGN_CHAIN" --sign "$SIGN_ID" "$widget"
codesign --force --options runtime --timestamp=none --entitlements Resources/App.entitlements --keychain "$SIGN_CHAIN" --sign "$SIGN_ID" "$app"
codesign --verify --strict --deep -R="identifier \"app.abucleaner.mac\" and certificate leaf = H\"$SIGN_ID\"" "$app"

rm -rf "../dist/Abu Cleaner.app"; mv "$app" "../dist/Abu Cleaner.app"   # nur eine Kopie, sonst kennt macOS die App doppelt
if [[ "${1:-}" == "--zip" ]]; then rm -f "../dist/Abu Cleaner.zip"; ditto -c -k --keepParent "../dist/Abu Cleaner.app" "../dist/Abu Cleaner.zip"; fi
echo "Fertig: ../dist/Abu Cleaner.app"
