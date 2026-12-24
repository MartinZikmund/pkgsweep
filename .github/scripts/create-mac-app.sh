#!/usr/bin/env bash
# Puts the published app into an app bundle. Uno's own bundles don't start with .NET 11, and don't pass arguments on.
# Usage: create-mac-app.sh <published folder> <bundle.app> <version>
set -euo pipefail
app=$2
logo="$(dirname "$0")/../../assets/logo-1024.png"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp -R "$1/." "$app/Contents/Resources/"

# Only code may be next to the program. Uno looks for the app's files there too, so link them.
mv "$app/Contents/Resources/pkgsweep-app" "$app/Contents/Resources/"*.dylib "$app/Contents/MacOS/"
ln -s ../Resources "$app/Contents/MacOS/Resources"
for item in "$app/Contents/Resources/"*; do
  ln -s "../Resources/$(basename "$item")" "$app/Contents/MacOS/"
done

# The libraries contain code for both kinds of Macs
arch=$(lipo -archs "$app/Contents/MacOS/pkgsweep-app")
for library in "$app/Contents/MacOS/"*.dylib; do
  if [ "$(lipo -archs "$library")" != "$arch" ]; then lipo "$library" -thin "$arch" -output "$library"; fi
done

iconset=$(mktemp -d)/icon.iconset
mkdir "$iconset"
for size in 16 32 128 256 512; do
  sips -z $size $size "$logo" --out "$iconset/icon_${size}x$size.png" > /dev/null
  sips -z $((size * 2)) $((size * 2)) "$logo" --out "$iconset/icon_${size}x$size@2x.png" > /dev/null
done
iconutil -c icns "$iconset" -o "$app/Contents/Resources/icon.icns"

cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleIdentifier</key><string>io.github.martinzikmund.pkgsweep.app</string>
  <key>CFBundleName</key><string>pkgsweep</string>
  <key>CFBundleExecutable</key><string>pkgsweep-app</string>
  <key>CFBundleIconFile</key><string>icon</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>${3%%-*}</string>
  <key>CFBundleVersion</key><string>${3%%-*}</string>
  <key>LSMinimumSystemVersion</key><string>14.0</string>
  <key>LSApplicationCategoryType</key><string>public.app-category.developer-tools</string>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PLIST

# Without a certificate, but Apple silicon starts nothing unsigned
codesign --force --sign - "$app/Contents/MacOS/"*.dylib
codesign --force --sign - "$app"
codesign --verify --strict "$app"
