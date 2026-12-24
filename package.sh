#!/usr/bin/env bash
set -euo pipefail
mkdir -p artifacts/release
for platform in linux-x64 win-x64; do
    out=$(mktemp -d "artifacts/$platform.XXXXXXXX")
    dotnet publish Filmy -c Release -r "$platform" --self-contained -o "$out"
    cp LICENSE config.example.json README.md "$out/"
    if [[ $platform == win-x64 ]]; then
        test -f "$out/libvlc/win-x64/libvlc.dll"
        rm -rf "$out/libvlc/win-x86" "$out/libvlc/win-arm64"
        (cd "$out" && zip -qr ../release/Filmy-win-x64.zip .)
    else
        tar -czf artifacts/release/Filmy-linux-x64.tar.gz -C "$out" .
    fi
    rm -rf "$out"
done
cd artifacts/release
for pkg in Filmy-linux-x64.tar.gz Filmy-win-x64.zip; do sha256sum "$pkg" > "$pkg.sha256"; done
