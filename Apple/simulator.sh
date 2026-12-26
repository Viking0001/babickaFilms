#!/bin/bash
set -euo pipefail
device=$(xcrun simctl list devices available | awk -F '[()]' '/iPhone/ && !done {print $2; done=1}')
test -n "$device"
xcrun simctl bootstatus "$device" -b &
boot=$!
rid=iossimulator-x64
if [[ "$(uname -m)" == arm64 ]]; then rid=iossimulator-arm64; fi
out=$(mktemp -d)
dotnet build Apple/Filmy.csproj -c Release -r "$rid" -o "$out"
test -x "$out/Filmy.app/Filmy"
wait "$boot"
xcrun simctl install "$device" "$out/Filmy.app"
id=cz.viking0001.babickafilms
pid=$(xcrun simctl launch "$device" "$id" | awk '{print $NF}')
folder=$(xcrun simctl get_app_container "$device" "$id" data)
for attempt in {1..30}; do
  sleep 2
  kill -0 "$pid"
  if find "$folder" -name library.db | grep library.db; then
    sleep 5
    kill -0 "$pid"
    exit 0
  fi
done
echo "Knihovna se nevytvořila." >&2
exit 1
