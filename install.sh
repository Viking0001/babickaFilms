#!/usr/bin/env bash
set -euo pipefail
umask 077
[[ $(uname -sm) == 'Linux x86_64' ]] || { echo 'Je potřeba Linux x64.'; exit 1; }
if pgrep -u "$(id -u)" -x Filmy >/dev/null; then echo 'Nejdřív zavřete Filmy.'; exit 1; fi
if ! command -v vlc >/dev/null || ! command -v curl >/dev/null || ! command -v xdg-user-dir >/dev/null; then
    command -v apt-get >/dev/null || { echo 'Doinstalujte VLC 3, curl a xdg-user-dirs.'; exit 1; }
    sudo apt-get update
    sudo apt-get install -y vlc curl xdg-user-dirs
fi
root="${XDG_DATA_HOME:-$HOME/.local/share}/babicka-films"
data="${XDG_CONFIG_HOME:-$HOME/.config}/BabickaFilms"
mkdir -p "$root" "$data"
tmp=$(mktemp -d "$root/install.XXXXXXXX")
trap 'if [[ ! -d "$tmp/previous" || -d "$root/app" ]]; then rm -rf -- "$tmp"; fi' EXIT
cd "$tmp"
repo=https://github.com/Viking0001/babickaFilms/releases/latest/download
pkg=Filmy-linux-x64.tar.gz
curl -fsSL --retry 3 "$repo/$pkg" -o "$pkg"
curl -fsSL --retry 3 "$repo/$pkg.sha256" -o sum
sha256sum -c sum
mkdir next
tar -xzf "$pkg" -C next
curl -fsSL --retry 3 https://github.com/Jackett/Jackett/releases/download/v0.25.267/Jackett.Binaries.LinuxAMDx64.tar.gz -o jackett.tar.gz
echo '9d3c1a368f7daf9e05da19cfd21d0a4bdcc2367c25bb279e21eca9e7ff040c73  jackett.tar.gz' | sha256sum -c -
tar -xzf jackett.tar.gz -C next
chmod +x next/Filmy next/Jackett/jackett
if [[ ! -e "$data/config.json" ]]; then cp next/config.example.json "$data/config.json"; fi
if [[ -d "$root/app" ]]; then mv "$root/app" previous; fi
mv next "$root/app" || { mv previous "$root/app"; exit 1; }
desktop=$(xdg-user-dir DESKTOP)
mkdir -p "$desktop"
cat > "$desktop/Filmy.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=Filmy
Exec="$root/app/Filmy"
Icon=applications-multimedia
Terminal=false
Categories=AudioVideo;
EOF
chmod +x "$desktop/Filmy.desktop"
gio set "$desktop/Filmy.desktop" metadata::trusted true 2>/dev/null || true
echo 'Hotovo. Na ploše najdete ikonu Filmy.'
