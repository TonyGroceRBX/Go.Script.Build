#!/usr/bin/env bash
# Fail if a build, export or runtime log has an error line that is not on the allowlist.
#
#   scripts/check-log.sh <logfile> [allowlist]
#
# A line counts as an error when it matches ERROR_RE (case-insensitive).
# The allowlist (default: scripts/log-allowlist.txt) holds known, harmless lines.
# Exit 0: clean. Exit 1: unexpected errors (printed). Exit 2: bad arguments.
set -euo pipefail

LOG="${1:-}"
ALLOW="${2:-$(dirname "${BASH_SOURCE[0]}")/log-allowlist.txt}"

if [ -z "$LOG" ] || [ ! -f "$LOG" ]; then
  echo "usage: $0 <logfile> [allowlist]  (log not found: '${LOG}')" >&2
  exit 2
fi
if [ ! -f "$ALLOW" ]; then
  echo "allowlist not found: $ALLOW" >&2
  exit 2
fi

# \berror\b skips names like godot_variant_call_error; exception\b still catches NullReferenceException.
ERROR_RE='(\berror\b|exception\b|\bfatal\b|segmentation fault|\bunhandled\b|\bcrash(ed)?\b|\bassert(ion)? failed\b)'

# Drop comments and blank lines: an empty pattern would match every line and hide all errors.
PATTERNS="$(grep -Ev '^[[:space:]]*(#|$)' "$ALLOW" || true)"

# Match on a copy with file names removed, so assets such as error.svg or crash_sound.ogg do
# not count as errors; print the original lines. "ERROR: ... error.svg" still counts.
FILE_RE="[^[:space:]'\"]*\.(svg|png|jpe?g|webp|import|dpitex|ctex|fontdata|ttf|otf|glb|gltf|obj|ogg|wav|mp3|tres|tscn|res|scn|gd|cs|uid)"
LINE_NUMS="$(sed -E "s#${FILE_RE}##g" "$LOG" | grep -nEi "$ERROR_RE" | cut -d: -f1 || true)"
HITS=""
if [ -n "$LINE_NUMS" ]; then
  HITS="$(awk 'NR == FNR { want[$1] = 1; next } (FNR in want)' <(printf '%s\n' "$LINE_NUMS") "$LOG")"
fi
if [ -n "$HITS" ] && [ -n "$PATTERNS" ]; then
  HITS="$(printf '%s\n' "$HITS" | grep -Ev -f <(printf '%s\n' "$PATTERNS") || true)"
fi

if [ -z "$HITS" ]; then
  echo "check-log: clean ($LOG)"
  exit 0
fi

COUNT="$(printf '%s\n' "$HITS" | wc -l | tr -d ' ')"
echo "check-log: $COUNT unexpected error line(s) in $LOG:" >&2
printf '%s\n' "$HITS" | sort | uniq -c | sort -rn | head -n 40 >&2 || true
echo "Fix the cause. Only add a line to $(basename "$ALLOW") with the user's approval." >&2
exit 1
