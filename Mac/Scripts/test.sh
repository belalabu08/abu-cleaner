#!/bin/zsh
# Prüft den Kern der App. Mit --echter-papierkorb zusätzlich gegen den Papierkorb von macOS.
set -euo pipefail
cd "$(dirname "$0")/.."
source Scripts/sdk.sh; pick_sdk
mkdir -p build
swiftc -swift-version 6 -Onone -target "$(uname -m)-apple-macosx14.0" Sources/Core/*.swift Sources/Shared/Language.swift Tests/*.swift -o build/tests
build/tests "$@"
