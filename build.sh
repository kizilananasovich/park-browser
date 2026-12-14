#!/usr/bin/env bash
# Park Browser builder: Windows + Android -> release/v0.0.1-alpha/
# Usage: ./build.sh [windows|android|all]
set -e
cd "$(dirname "$0")"
TARGET="${1:-all}"
VERSION="0.0.1"
TAG="v${VERSION}-alpha"
OUT="release/${TAG}"
mkdir -p "$OUT"

build_windows() {
  echo "=== Windows (dotnet publish, self-contained) ==="
  taskkill //IM ParkBrowser.exe //F 2>/dev/null || true
  rm -rf ParkBrowser-Windows/dist-final
  dotnet publish ParkBrowser-Windows/src/ParkBrowserWin.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o ParkBrowser-Windows/dist-final
  cp ParkBrowser-Windows/dist-final/ParkBrowser.exe "$OUT/ParkBrowser.exe"
  cp ParkBrowser-Windows/src/ui.html "$OUT/ui.html"
  cp ParkBrowser-Windows/src/ParkBrowser.ico "$OUT/ParkBrowser.ico" 2>/dev/null || true
  mkdir -p ParkBrowser-Windows/release
  cp ParkBrowser-Windows/dist-final/ParkBrowser.exe ParkBrowser-Windows/release/ParkBrowser.exe
  cp ParkBrowser-Windows/src/ui.html ParkBrowser-Windows/release/ui.html
  echo "Windows -> $OUT/ParkBrowser.exe (+ ui.html)"
}

build_android() {
  echo "=== Android (build-android.sh) ==="
  export JAVA_HOME="${JAVA_HOME:-/c/Program Files/Java/jdk-22}"
  export PATH="$JAVA_HOME/bin:$PATH"
  ./build-android.sh
  cp ParkBrowser-Android/ParkBrowser.apk "$OUT/ParkBrowser.apk"
  mkdir -p ParkBrowser-Android/release
  cp ParkBrowser-Android/ParkBrowser.apk ParkBrowser-Android/release/ParkBrowser.apk
  echo "Android -> $OUT/ParkBrowser.apk"
}

case "$TARGET" in
  windows) build_windows ;;
  android) build_android ;;
  all) build_windows; build_android ;;
  *) echo "Usage: $0 [windows|android|all]" >&2; exit 2 ;;
esac

echo
echo "=== Release $TAG ==="
ls -lh "$OUT"
echo
echo "SHA-256:"
( cd "$OUT" && sha256sum ParkBrowser.exe ParkBrowser.apk 2>/dev/null || sha256sum ParkBrowser.exe 2>/dev/null || true )
echo
echo "Done: $OUT/"
