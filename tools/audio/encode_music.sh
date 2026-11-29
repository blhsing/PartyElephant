#!/bin/bash
# Encodes the masters written by `PeAudio music` (tools/audio/work/masters/*.wav) to OGG Vorbis q6 with libvorbis
# into game/assets/audio/music/. The managed encoder in the tool is NOT used for music: measured against libvorbis it
# leaves large low-frequency errors (see docs/AUDIO.md, "Encoder note").
#   FFMPEG_FULL=/path/to/ffmpeg.exe bash tools/audio/encode_music.sh [name ...]     local ffmpeg that has libvorbis
#   bash tools/audio/encode_music.sh [name ...]                                     no local one: uses ffmpeg on the room b PC
# Afterwards run `PeAudio manifest`: it decodes every OGG and checks it against its master (length, offset, errors).
set -u
root="$(cd "$(dirname "$0")/../.." && pwd)"; src="$root/tools/audio/work/masters"; dst="$root/game/assets/audio/music"
capcut="/c/Program Files/CapCut/Apps/3.7.0.1379/ffmpeg.exe"; mkdir -p "$dst" "$root/tools/audio/work/enc"
names=("$@"); if [ ${#names[@]} -eq 0 ]; then for w in "$src"/*.wav; do names+=("$(basename "$w" .wav)"); done; fi
for n in "${names[@]}"; do
  wav="$src/$n.wav"; [ -f "$wav" ] || { echo "$n: no master"; continue; }
  if [ -n "${FFMPEG_FULL:-}" ]; then
    "$FFMPEG_FULL" -v error -y -i "$wav" -c:a libvorbis -q:a 6 "$dst/$n.ogg"
  else
    local_ps="$root/.local/audio"; [ -f "$local_ps/push.ps1" ] || { echo "no FFMPEG_FULL and no room b helpers (.local/audio)"; exit 1; }
    "$capcut" -v error -y -i "$wav" -c:a flac -compression_level 8 "$src/$n.flac"
    powershell -NoProfile -ExecutionPolicy Bypass -File "$(cygpath -w "$local_ps/push.ps1")" -File "$(cygpath -w "$src/$n.flac")" | tr -d '\r'
    powershell -NoProfile -ExecutionPolicy Bypass -File "$(cygpath -w "$root/.local/roomb.ps1")" -Command "\$null = & ffmpeg -v error -y -i 'D:/temp/pe_audio/up/$n.flac' -c:a libvorbis -q:a 6 'D:/temp/pe_audio/enc_$n.ogg' 2>&1; (Get-Item 'D:/temp/pe_audio/enc_$n.ogg').Length" | tr -d '\r'
    powershell -NoProfile -ExecutionPolicy Bypass -File "$(cygpath -w "$local_ps/fetch.ps1")" -Names "enc_$n.ogg" -Dest "$(cygpath -w "$root/tools/audio/work/enc")" | tr -d '\r'
    cp "$root/tools/audio/work/enc/enc_$n.ogg" "$dst/$n.ogg"
  fi
  echo "$n.ogg $(stat -c %s "$dst/$n.ogg") B"
done
