#!/bin/bash
# Encodes tools/audio/work/phone/*.wav to web/play/audio/*.mp3 (96 kbps mono, libmp3lame).
# CapCut's bundled ffmpeg has no usable MP3 encoder, so this uses either a local ffmpeg with libmp3lame
# (FFMPEG_LAME=/path/to/ffmpeg.exe) or, when .local/roomb.ps1 exists, the ffmpeg on the room b PC.
set -u
root="$(cd "$(dirname "$0")/../.." && pwd)"; src="$root/tools/audio/work/phone"; dst="$root/web/play/audio"
for wav in "$src"/*.wav; do
  id="$(basename "$wav" .wav)"
  if [ -n "${FFMPEG_LAME:-}" ]; then
    "$FFMPEG_LAME" -v error -y -i "$wav" -c:a libmp3lame -b:a 96k -ac 1 "$dst/$id.mp3"
  else
    tmp="$(mktemp --suffix=.ps1)"
    { echo "\$b = [Convert]::FromBase64String('$(base64 -w0 "$wav")')"
      echo "\$id = '$id'"
      cat <<'PS'
$d = 'D:/temp/pe_audio/phone'; New-Item -ItemType Directory -Force -Path $d | Out-Null
[IO.File]::WriteAllBytes("$d/$id.wav", $b)
$null = & ffmpeg -v error -y -i "$d/$id.wav" -c:a libmp3lame -b:a 96k -ac 1 "$d/$id.mp3" 2>&1
[Convert]::ToBase64String([IO.File]::ReadAllBytes("$d/$id.mp3"))
PS
    } > "$tmp"
    powershell -NoProfile -ExecutionPolicy Bypass -Command "& '$(cygpath -w "$root/.local/roomb.ps1")' -Command (Get-Content -LiteralPath '$(cygpath -w "$tmp")' -Raw)" | tr -d '\r\n' | base64 -d > "$dst/$id.mp3"
    rm -f "$tmp"
  fi
  echo "$id.mp3 $(stat -c %s "$dst/$id.mp3") B"
done
