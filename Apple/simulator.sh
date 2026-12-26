#!/bin/bash
set -euo pipefail
device=$(xcrun simctl list devices available | awk -F '[()]' '/iPhone/ && !done {print $2; done=1}')
test -n "$device"
xcrun simctl bootstatus "$device" -b &
boot=$!
dotnet build Apple/Filmy.csproj -c Release -r iossimulator-x64
wait "$boot"
xcrun simctl install "$device" Apple/bin/Debug/net10.0-ios/iossimulator-x64/Filmy.app
id=cz.viking0001.babickafilms
pid=$(xcrun simctl launch "$device" "$id" | awk '{print $NF}')
sleep 10
kill -0 "$pid"
folder=$(xcrun simctl get_app_container "$device" "$id" data)
find "$folder" -name library.db | grep library.db
