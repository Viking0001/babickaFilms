#!/bin/bash
set -euo pipefail
device=$(xcrun simctl list devices available | awk -F '[()]' '/iPhone/ && !done {print $2; done=1}')
test -n "$device"
xcrun simctl bootstatus "$device" -b &
boot=$!
rid=iossimulator-x64
if [[ "$(uname -m)" == arm64 ]]; then rid=iossimulator-arm64; fi
dotnet build Apple/Filmy.csproj -c Release -r "$rid"
app=$(find Apple/bin/Release -type d -name 'Filmy.app' -print -quit)
echo "Simulator bundle $app"
test -n "$app"
ls -l "$app/Filmy"
wait "$boot"
xcrun simctl install "$device" "$app"
id=cz.viking0001.babickafilms
pid=$(xcrun simctl launch "$device" "$id" | awk '{print $NF}')
folder=$(xcrun simctl get_app_container "$device" "$id" data)
for attempt in {1..30}; do
  sleep 2
  if ! kill -0 "$pid"; then
    xcrun simctl spawn "$device" log show --last 1m --predicate 'process == "Filmy"' | tail -50
    exit 1
  fi
  if find "$folder" -name library.db | grep library.db; then
    sleep 5
    kill -0 "$pid"
    exit 0
  fi
done
echo "Knihovna se nevytvořila." >&2
exit 1
