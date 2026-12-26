#!/bin/bash
set -euo pipefail
dst="$PWD/artifacts/apple"
mkdir -p "$dst"
cd Apple
dotnet build Filmy.csproj -c Release -r ios-arm64 -p:EnableCodeSigning=false -p:CodesignRequireProvisioningProfile=false
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir "$work/Payload"
ditto bin/Release/net10.0-ios/ios-arm64/Filmy.app "$work/Payload/Filmy.app"
cd "$work"
test -x Payload/Filmy.app/Filmy
plutil -lint Payload/Filmy.app/Info.plist
zip -qry "$dst/Filmy-iOS-unsigned.ipa" Payload
