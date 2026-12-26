#!/bin/bash
set -euo pipefail
mkdir -p artifacts/apple
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cd "$work"
mkdir Filmy.iconset
for px in 16 32 128 256 512; do
  sips -z "$px" "$px" "$OLDPWD/Filmy/Filmy.png" --out "Filmy.iconset/icon_${px}x${px}.png" >/dev/null
  sips -z "$((px*2))" "$((px*2))" "$OLDPWD/Filmy/Filmy.png" --out "Filmy.iconset/icon_${px}x${px}@2x.png" >/dev/null
done
iconutil -c icns Filmy.iconset
cd - >/dev/null
for rid in osx-arm64 osx-x64; do
  app="$work/$rid/Filmy.app"
  mkdir -p "$app/Contents/Resources"
  cp "$work/Filmy.icns" "$app/Contents/Resources/"
  cp Apple/Mac.plist "$app/Contents/Info.plist"
  dotnet publish Filmy -c Release -r "$rid" --self-contained -o "$app/Contents/MacOS"
  bin="$app/Contents/MacOS"
  chmod +x "$bin/Filmy" "$bin"/.playwright/node/*/node
  # Keep Playwright data out of the directory reserved for executable code.
  mv "$bin/.playwright" "$app/Contents/Resources/"
  ln -s ../Resources/.playwright "$bin/.playwright"
  for file in "$bin"/*.dll "$bin"/*.json "$bin"/*.pdb "$bin"/*.png "$bin"/*.ps1; do
    [[ -f "$file" ]] || continue
    name=$(basename "$file")
    mv "$file" "$app/Contents/Resources/$name"
    ln -s "../Resources/$name" "$file"
  done
  codesign --force --deep --sign - "$app"
  codesign --verify --deep "$app"
  if [[ "$rid" == osx-arm64 && "$(uname -m)" == arm64 ]] || [[ "$rid" == osx-x64 && "$(uname -m)" == x86_64 ]]; then
    "$bin/Filmy" &
    pid=$!
    sleep 6
    kill -0 "$pid"
    kill "$pid"
  fi
  ditto -c -k --keepParent "$app" "artifacts/apple/Filmy-$rid.zip"
done
