#!/usr/bin/env bash
set -euo pipefail
work=$(mktemp -d)
target="$work/content"
trap 'rm -rf "$work"' EXIT
python3 -m zipfile -e "$1" "$target"
for file in ExileAssist-F9.exe OCR/tesseract55.dll OCR/leptonica-1.87.0.dll; do
  test -s "$target/$file"
done
chmod -R a+rX "$target"
docker run --rm --network none --cap-drop ALL --security-opt no-new-privileges \
  --mount "type=bind,source=$target,target=/scan,readonly" \
  --entrypoint clamscan clamav/clamav:stable --recursive --max-filesize=400M \
  --max-scansize=1000M --fail-if-cvd-older-than=7 /scan | tee "$work/result"
for file in ExileAssist-F9.exe OCR/tesseract55.dll OCR/leptonica-1.87.0.dll; do
  grep -Fxq "/scan/$file: OK" "$work/result"
done
