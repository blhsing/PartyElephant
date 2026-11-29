#!/bin/bash
# Downloads CC0 audio packs from kenney.nl into tools/audio/_downloads/kenney/<pack>/ (untrusted data: only .ogg/.wav/.txt are read).
# Usage: bash tools/audio/fetch_kenney.sh [pack ...]
set -u
here="$(cd "$(dirname "$0")" && pwd)"
dest="$here/_downloads/kenney"
packs=("$@"); [ ${#packs[@]} -eq 0 ] && packs=(interface-sounds impact-sounds ui-audio rpg-audio voiceover-pack music-jingles digital-audio casino-audio)
ua="Mozilla/5.0 (Windows NT 10.0; Win64; x64)"
for p in "${packs[@]}"; do
  d="$dest/$p"; [ -d "$d" ] && { echo "$p: already present"; continue; }
  jar="$(mktemp)"; page="$(curl -sL -m 60 -A "$ua" -c "$jar" "https://kenney.nl/assets/$p")"
  id="$(printf '%s' "$page" | grep -oE "data-download-id=['\"][^'\"]+" | head -1 | sed -E "s/.*=['\"]//")"
  [ -z "$id" ] && { echo "$p: no download id"; rm -f "$jar"; continue; }
  url="$(curl -sL -m 60 -A "$ua" -b "$jar" -e "https://kenney.nl/assets/$p" "https://kenney.nl/download-link/$id" | grep -oE '"url":"[^"]+"' | sed -E 's/"url":"//; s/"$//; s/[\\]//g')"
  rm -f "$jar"
  [ -z "$url" ] && { echo "$p: no signed url"; continue; }
  mkdir -p "$d"
  if curl -sL -m 300 -A "$ua" -e "https://kenney.nl/assets/$p" -o "$d/pack.zip" "$url" && { unzip -q -o "$d/pack.zip" -d "$d" -x '*.url' '*.exe' '*.bat' '*.cmd' '*.lnk' '*.js' '*.vbs' '*.ps1'; [ $? -le 1 ]; }; then
    rm -f "$d/pack.zip"; echo "$p: $(find "$d" -type f \( -name '*.ogg' -o -name '*.wav' \) | wc -l) audio files"
  else echo "$p: download or unzip failed"; fi
done
