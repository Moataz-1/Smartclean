#!/usr/bin/bash
# Install as a trusted executable; use bubblewrap isolation and bounded resources.
set -euo pipefail
[[ $# == 2 && "$1" == */document.pdf && "$2" == */text.txt && "${1%/*}" == "${2%/*}" ]]
dir=${1%/*}
[[ -f "$1" && ! -L "$1" ]]
exec /usr/bin/timeout --kill-after=2s 55s /usr/bin/bwrap --unshare-all --die-with-parent --new-session \
  --ro-bind /usr /usr --ro-bind-try /lib /lib --ro-bind-try /lib64 /lib64 \
  --ro-bind-try /etc/fonts /etc/fonts --ro-bind-try /etc/ld.so.cache /etc/ld.so.cache \
  --proc /proc --dev /dev --tmpfs /tmp --bind "$dir" /work --chdir /work \
  --clearenv --setenv PATH /usr/bin:/bin --setenv HOME /tmp --setenv LANG C.UTF-8 \
  /usr/bin/bash -c '
set -euo pipefail
ulimit -t 45 -v 1048576 -f 65536 -n 64
# Avoid distro-specific /etc/alternatives/awk symlinks inside the sandbox.
# Parse the C-locale page count using bash built-ins, and fail closed on invalid output.
info=$(pdfinfo /work/document.pdf)
pages=
while IFS= read -r line; do
  if [[ "$line" == Pages:* ]]; then
    [[ -z "$pages" && "$line" =~ ^Pages:[[:space:]]+([1-9][0-9]?)[[:space:]]*$ ]]
    pages=${BASH_REMATCH[1]}
  fi
done <<< "$info"
[[ -n "$pages" && "$pages" -le 12 ]]
: > /work/text.txt
# Extract every page independently. OCR pages lacking a text layer, including mixed PDFs.
for ((page=1; page<=pages; page++)); do
  pdftotext -f "$page" -l "$page" -layout /work/document.pdf /work/page.txt
  if ! grep -q "[[:alnum:]]" /work/page.txt; then
    pdftoppm -f "$page" -l "$page" -scale-to 1800 -singlefile -png /work/document.pdf /work/page
    OMP_THREAD_LIMIT=1 tesseract /work/page.png /work/page -l deu+eng >/dev/null 2>&1
    rm -f /work/page.png
  fi
  printf "\n--- Seite %s ---\n" "$page" >> /work/text.txt
  cat /work/page.txt >> /work/text.txt
  [[ $(wc -c </work/text.txt) -le 96000 ]]
done
'
