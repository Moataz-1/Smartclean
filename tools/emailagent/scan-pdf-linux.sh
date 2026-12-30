#!/usr/bin/bash
# Fail closed on missing signatures, stale signatures, scanner errors or missing isolation.
set -euo pipefail
[[ $# == 1 && "$1" == */document.pdf && -f "$1" && ! -L "$1" ]]
dir=${1%/*}
# Signature freshness must be maintained by a separate host update service.
[[ -d /var/lib/clamav ]]
find /var/lib/clamav -maxdepth 1 -type f \( -name 'daily.cvd' -o -name 'daily.cld' \) -mtime -3 -print -quit | grep -q .
exec /usr/bin/timeout --kill-after=2s 25s /usr/bin/bwrap --unshare-all --die-with-parent --new-session \
  --ro-bind /usr /usr --ro-bind-try /lib /lib --ro-bind-try /lib64 /lib64 \
  --ro-bind-try /etc/ld.so.cache /etc/ld.so.cache --ro-bind /var/lib/clamav /var/lib/clamav \
  --proc /proc --dev /dev --tmpfs /tmp --ro-bind "$dir" /work --chdir /work \
  --clearenv --setenv PATH /usr/bin:/bin --setenv HOME /tmp \
  /usr/bin/clamscan --no-summary --infected --max-filesize=5M --max-scansize=12M --alert-exceeds-max=yes /work/document.pdf
