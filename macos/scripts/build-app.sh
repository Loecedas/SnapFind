#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT_DIR"

APP_NAME="SnapFind"
UI_HELPER="SnapFindUI"
OCR_HELPER="SnapFindOCR"
VERSION="${VERSION:-$(/usr/libexec/PlistBuddy -c "Print :CFBundleShortVersionString" "$ROOT_DIR/Sources/SnapFind/Resources/Info.plist")}"
DIST_DIR="$ROOT_DIR/dist"
APP_BUNDLE="$DIST_DIR/${APP_NAME}.app"
DMG_PATH="$DIST_DIR/${APP_NAME}-macOS-v${VERSION}-arm64.dmg"
SDK_PATH="$(xcrun --show-sdk-path)"

# ONNX Runtime dylib is NOT downloaded or bundled at build time.
# Users download it on-demand inside the app when switching from Apple Vision to ONNX Runtime.
# Only the tiny official C API header (onnxruntime_c_api.h) is bundled in Sources/SnapFindOCR/Engines/.

# Read-only detection of local persistent code-signing certificate ("SnapFind") in Keychain.
# Reuses your existing "SnapFind" cert across version updates so TCC permissions stay intact.
SIGN_TRUST_WARNING=0
SIGN_DUP_COUNT=0
if [ -z "${SIGN_IDENTITY:-}" ]; then
  extract_cert_hashes() {
    awk -v target="\"${APP_NAME}\"" '
      /^[[:space:]]*[0-9]+\)/ {
        if (length($2) == 40 && $2 ~ /^[0-9A-Fa-f]+$/ && index($0, target) > 0 && !seen[$2]++) {
          print $2
        }
      }
    '
  }

  VALID_HASHES="$(security find-identity -v -p codesigning 2>/dev/null | extract_cert_hashes || true)"
  ALL_HASHES="$(security find-identity -p codesigning 2>/dev/null | extract_cert_hashes || true)"

  if [ -n "$ALL_HASHES" ]; then
    SIGN_DUP_COUNT="$(printf '%s\n' "$ALL_HASHES" | awk 'END { print NR }')"
  fi

  if [ -n "$VALID_HASHES" ]; then
    SIGN_IDENTITY="$(printf '%s\n' "$VALID_HASHES" | head -n 1)"
  elif [ -n "$ALL_HASHES" ]; then
    # Cert + private key exist in Keychain, but lack explicit Code Signing trust (-v filtered it out).
    # Sign with its SHA-1 hash so updates keep a stable TCC identity instead of falling back to ad-hoc "-".
    SIGN_IDENTITY="$(printf '%s\n' "$ALL_HASHES" | head -n 1)"
    SIGN_TRUST_WARNING=1
  else
    SIGN_IDENTITY="-"
  fi
fi

echo "==> [0/4] Regenerating pure-white AppIcon.icns..."
ICONSET_TMP="$(mktemp -d)/AppIcon.iconset"
if swift "$ROOT_DIR/scripts/make-icon.swift" "$ICONSET_TMP" && command -v iconutil >/dev/null 2>&1; then
  iconutil -c icns "$ICONSET_TMP" -o "$ROOT_DIR/Sources/SnapFind/Resources/AppIcon.icns"
  rm -rf "$(dirname "$ICONSET_TMP")"
fi

echo "==> [1/4] Compiling size-optimized native macOS binaries via swiftc (privacy path-scrubbed)..."
rm -rf "$APP_BUNDLE" "$DIST_DIR/dmg-staging"
mkdir -p "$APP_BUNDLE/Contents/MacOS" "$APP_BUNDLE/Contents/Resources"

TRAY_FILES=(
  "Sources/SnapFindTray/main.swift"
  "Sources/SnapFindTray/TrayShellDelegate.swift"
  "Sources/SnapFind/Core/TrayIPC.swift"
  "Sources/SnapFind/Core/HotKeyManager.swift"
  "Sources/SnapFind/Core/PermissionHelper.swift"
  "Sources/SnapFind/UI/LucideIcons.swift"
)

UI_FILES=()
while IFS= read -r f; do
  UI_FILES+=("$f")
done < <(find Sources/SnapFind -name '*.swift' | sort)

OCR_FILES=()
while IFS= read -r f; do
  OCR_FILES+=("$f")
done < <(find Sources/SnapFindOCR -name '*.swift' | sort)

SWIFT_PRIVACY_FLAGS=(
  -file-prefix-map "${ROOT_DIR}=SnapFind"
  -debug-prefix-map "${ROOT_DIR}=SnapFind"
)

SWIFT_SIZE_FLAGS=(
  -Osize
  -whole-module-optimization
  -swift-version 5
  -Xlinker -dead_strip
  -Xlinker -S
)

# [1a] Ultra-thin persistent tray shell binary (only AppKit + Carbon + CoreGraphics)
swiftc "${SWIFT_SIZE_FLAGS[@]}" \
  -module-name "$APP_NAME" \
  -sdk "$SDK_PATH" \
  -target arm64-apple-macosx14.0 \
  "${SWIFT_PRIVACY_FLAGS[@]}" \
  "${TRAY_FILES[@]}" \
  -o "$APP_BUNDLE/Contents/MacOS/${APP_NAME}"

# [1b] On-demand UI worker binary (control center, capture overlay, result panel, plugins)
swiftc "${SWIFT_SIZE_FLAGS[@]}" \
  -module-name "$UI_HELPER" \
  -sdk "$SDK_PATH" \
  -target arm64-apple-macosx14.0 \
  "${SWIFT_PRIVACY_FLAGS[@]}" \
  "${UI_FILES[@]}" \
  -o "$APP_BUNDLE/Contents/MacOS/${UI_HELPER}"

echo "    Compiling SnapFindOCR (Apple Vision default + on-demand ONNX Runtime loader, 0 MB bundled dylib)..."
ORT_OBJ_TMP="$(mktemp -d)/ort_bridge.o"
clang -O2 -arch arm64 \
  -isysroot "$SDK_PATH" \
  -mmacosx-version-min=14.0 \
  -ffile-prefix-map="${ROOT_DIR}=SnapFind" \
  -I"$ROOT_DIR/Sources/SnapFindOCR/Engines" \
  -c "$ROOT_DIR/Sources/SnapFindOCR/Engines/ort_bridge.c" \
  -o "$ORT_OBJ_TMP"

swiftc "${SWIFT_SIZE_FLAGS[@]}" \
  -module-name "$OCR_HELPER" \
  -sdk "$SDK_PATH" \
  -target arm64-apple-macosx14.0 \
  -DSNAPFIND_HAS_ONNX \
  -import-objc-header "$ROOT_DIR/Sources/SnapFindOCR/Engines/ort_bridge.h" \
  "${SWIFT_PRIVACY_FLAGS[@]}" \
  "${OCR_FILES[@]}" \
  "$ORT_OBJ_TMP" \
  -o "$APP_BUNDLE/Contents/MacOS/${OCR_HELPER}"

rm -rf "$(dirname "$ORT_OBJ_TMP")"

# Full executable strip before signing (preserves dynamic/ObjC symbols required by AppKit)
strip "$APP_BUNDLE/Contents/MacOS/${APP_NAME}" "$APP_BUNDLE/Contents/MacOS/${UI_HELPER}" "$APP_BUNDLE/Contents/MacOS/${OCR_HELPER}"

# Automatic privacy self-check: verify no /Users/ or local username leaked into compiled binaries
LEAKED=0
for BIN in "$APP_BUNDLE/Contents/MacOS/${APP_NAME}" "$APP_BUNDLE/Contents/MacOS/${UI_HELPER}" "$APP_BUNDLE/Contents/MacOS/${OCR_HELPER}"; do
  if strings "$BIN" | grep -Fq "/Users/${USER:-__none__}"; then
    echo "WARNING: Detected local user path in $(basename "$BIN")"
    LEAKED=1
  fi
done
if [ "$LEAKED" -eq 0 ]; then
  echo "    Privacy check passed: 0 local user paths in compiled binaries."
fi

echo "==> [2/4] Bundling Info.plist & minified resources..."
cp "$ROOT_DIR/Sources/SnapFind/Resources/Info.plist" "$APP_BUNDLE/Contents/Info.plist"
python3 -c 'import json,sys; json.dump(json.load(open(sys.argv[1])), open(sys.argv[2],"w"), separators=(",",":"), ensure_ascii=False)' \
  "$ROOT_DIR/Sources/SnapFind/Resources/modelpacks.json" \
  "$APP_BUNDLE/Contents/Resources/modelpacks.json"
cp "$ROOT_DIR/Sources/SnapFind/Resources/AppIcon.icns" "$APP_BUNDLE/Contents/Resources/AppIcon.icns"

echo "==> [3/4] Signing app bundle with persistent identity (${SIGN_IDENTITY})..."
xattr -cr "$APP_BUNDLE" 2>/dev/null || true
codesign --force --sign "$SIGN_IDENTITY" "$APP_BUNDLE/Contents/MacOS/${OCR_HELPER}"
codesign --force --sign "$SIGN_IDENTITY" "$APP_BUNDLE/Contents/MacOS/${UI_HELPER}"
codesign --force --sign "$SIGN_IDENTITY" "$APP_BUNDLE/Contents/MacOS/${APP_NAME}"
codesign --force --sign "$SIGN_IDENTITY" "$APP_BUNDLE"
if [ "$SIGN_TRUST_WARNING" -eq 1 ]; then
  echo "    Note: Signed with existing '${APP_NAME}' cert (${SIGN_IDENTITY}), preserving TCC permissions."
fi
if [ "$SIGN_DUP_COUNT" -gt 1 ]; then
  echo "    Warning: Found ${SIGN_DUP_COUNT} '${APP_NAME}' code-signing certificates in Keychain (using ${SIGN_IDENTITY})."
fi

echo "==> [4/4] Creating compact DMG installer..."
mkdir -p "$DIST_DIR/dmg-staging"
cp -R "$APP_BUNDLE" "$DIST_DIR/dmg-staging/"
ln -s /Applications "$DIST_DIR/dmg-staging/Applications"
rm -f "$DMG_PATH"
MACOS_MAJOR="$(sw_vers -productVersion 2>/dev/null | cut -d. -f1 || echo 14)"
if [ "${MACOS_MAJOR:-14}" -ge 26 ] && diskutil image create from "$DIST_DIR/dmg-staging" "$DMG_PATH" --volumeName "$APP_NAME" --format ULMO >/dev/null 2>&1; then
  :
elif ! hdiutil create -volname "$APP_NAME" -srcfolder "$DIST_DIR/dmg-staging" -ov -format ULMO "$DMG_PATH" >/dev/null 2>&1; then
  hdiutil create -volname "$APP_NAME" -srcfolder "$DIST_DIR/dmg-staging" -ov -format UDZO -imagekey zlib-level=9 "$DMG_PATH" >/dev/null
fi
rm -rf "$DIST_DIR/dmg-staging"

echo "Done!"
echo "App: $APP_BUNDLE"
echo "DMG: $DMG_PATH"
