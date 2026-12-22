#!/usr/bin/env bash
set -euo pipefail

VERSION="${1:-1.0.0}"
PUBLISH_DIR="${2:-publish/osx-arm64}"
OUT_DMG="${3:-FM27PatchGuard-osx-arm64.dmg}"

STAGE_DIR="$(mktemp -d)"
trap 'rm -rf "$STAGE_DIR"' EXIT

APP_DIR="$STAGE_DIR/FM27 PatchGuard.app"
mkdir -p "$APP_DIR/Contents/MacOS" "$APP_DIR/Contents/Resources"

cp -R "$PUBLISH_DIR"/* "$APP_DIR/Contents/MacOS/"
chmod +x "$APP_DIR/Contents/MacOS/FM27PatchGuard.App"

cat > "$APP_DIR/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key>
  <string>FM27 PatchGuard</string>
  <key>CFBundleDisplayName</key>
  <string>FM27 PatchGuard</string>
  <key>CFBundleIdentifier</key>
  <string>com.booyaka101.fm27patchguard</string>
  <key>CFBundleVersion</key>
  <string>${VERSION}</string>
  <key>CFBundleShortVersionString</key>
  <string>${VERSION}</string>
  <key>CFBundleExecutable</key>
  <string>FM27PatchGuard.App</string>
  <key>CFBundlePackageType</key>
  <string>APPL</string>
  <key>NSHighResolutionCapable</key>
  <true/>
</dict>
</plist>
EOF

ln -s /Applications "$STAGE_DIR/Applications"
STAGE_MB=$(du -sm "$STAGE_DIR" | awk '{print $1}')
DMG_SIZE_MB=$((STAGE_MB + 128))
echo "Staging size: ${STAGE_MB} MB, allocating ${DMG_SIZE_MB} MB HFS+ DMG"
for attempt in 1 2 3; do
  if hdiutil create -volname "FM27 PatchGuard" -srcfolder "$STAGE_DIR" -fs HFS+ -size "${DMG_SIZE_MB}m" -ov -format UDZO "$OUT_DMG"; then
    break
  fi
  if [ "$attempt" -eq 3 ]; then
    exit 1
  fi
  echo "hdiutil create attempt $attempt failed; retrying in 5s..."
  sleep 5
done
echo "Created $OUT_DMG"
