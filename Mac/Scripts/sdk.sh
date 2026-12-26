# Wählt das neueste macOS-SDK, das zum installierten Swift-Compiler passt.
# (Nach manchen Updates ist das Standard-SDK neuer als der Compiler.)
pick_sdk() {
  local cache="build/.sdk" probe dir sdk
  if [[ -z "${SDKROOT:-}" && -f "$cache" && -d "$(cat "$cache")" ]]; then SDKROOT="$(cat "$cache")"; fi
  if [[ -n "${SDKROOT:-}" ]]; then export SDKROOT; return; fi
  mkdir -p build; probe="$(mktemp -d)"
  echo 'import SwiftUI' > "$probe/probe.swift"
  dir="$(dirname "$(xcrun --sdk macosx --show-sdk-path)")"
  for sdk in "$(xcrun --sdk macosx --show-sdk-path)" $(ls -d "$dir"/MacOSX[0-9]*.sdk | sort -rV); do
    if SDKROOT="$sdk" swiftc -typecheck -target arm64-apple-macosx14.0 "$probe/probe.swift" >/dev/null 2>&1; then
      export SDKROOT="$sdk"; echo "$sdk" > "$cache"; rm -rf "$probe"; return
    fi
  done
  rm -rf "$probe"
  echo "Kein passendes macOS-SDK gefunden. Bitte die Command Line Tools aktualisieren: xcode-select --install" >&2
  exit 1
}
