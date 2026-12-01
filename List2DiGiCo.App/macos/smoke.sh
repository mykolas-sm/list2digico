#!/bin/sh
# Smoke test for a bundled Mac app: starts it bare and with a list to import, and fails when it quits early,
# logs no start line or writes a crash report. The Intel build runs under Rosetta on Apple Silicon.
#   Usage: macos/smoke.sh [osx-arm64|osx-x64]
set -u
RID="${1:-osx-arm64}"
HERE="$(cd "$(dirname "$0")/.." && pwd)"
APP="$HERE/bin/app/$RID/List2DiGiCo.app/Contents/MacOS/List2DiGiCo"
LOGS="$HOME/Library/Logs/List2DiGiCo/logs"
TMP="$(mktemp -d)"
LIST="$TMP/smoke: list.csv"   # a name macOS allows and Windows doesn't
printf 'Ch,Name,Mic\n1,Kick In,Beta91\n2,\305\240ar\305\253nas Vox,SM58\n3,,\n' > "$LIST"
WANT=arm64; RUN=""
if [ "$RID" = "osx-x64" ]; then
  WANT=x64
  if [ "$(uname -m)" = "arm64" ]; then
    if ! arch -x86_64 /usr/bin/true 2>/dev/null; then echo "skip: Rosetta is not installed, the Intel build can't run here"; exit 0; fi
    RUN="arch -x86_64"
  fi
fi
rm -f "$LOGS"/crash-* 2>/dev/null
START="$(date +%H:%M:%S)"
fail=0

run() {
  $RUN "$APP" "$@" > "$TMP/out.txt" 2>&1 &
  pid=$!
  sleep 25
  if kill -0 "$pid" 2>/dev/null; then echo "ok: $RID still running after 25 s ($*)"; kill "$pid"; wait "$pid" 2>/dev/null
  else echo "FAIL: $RID quit early ($*)"; cat "$TMP/out.txt"; fail=1; fi
}

run
run "$LIST"
# today's start lines from this run, on the expected CPU
n="$(awk -v s="$START" '$1 >= s' "$LOGS"/app-*.log 2>/dev/null | grep -c -- "---- start List2DiGiCo.* | $WANT")"
[ "$n" -ge 2 ] && echo "ok: $n start lines on $WANT" || { echo "FAIL: expected 2 start lines on $WANT, found $n"; fail=1; }
if ls "$LOGS"/crash-* >/dev/null 2>&1; then echo "FAIL: crash report"; cat "$LOGS"/crash-*.txt; fail=1; fi
awk -v s="$START" '$1 >= s' "$LOGS"/app-*.log | grep " ERROR " && echo "(errors above were logged)"
exit $fail
