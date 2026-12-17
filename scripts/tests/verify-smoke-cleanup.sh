#!/usr/bin/env bash
# Test: interrupting `scripts/verify.sh smoke` must stop the app it launched.
#
#   scripts/tests/verify-smoke-cleanup.sh [path/to/verify.sh]
#
# Runs verify.sh against a fake Creator app (a shell script that starts a child and waits) in
# a throwaway copy of the scripts, interrupts it the way Ctrl-C (SIGINT) and `timeout`/`kill`
# (SIGTERM) do, and fails if the fake app or its child is still running afterwards.
# Needs no Godot, no display and no build. Exit 0: pass. Exit 1: fail.
set -euo pipefail

REPO="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
VERIFY="${1:-$REPO/scripts/verify.sh}"
[ -f "$VERIFY" ] || { echo "verify.sh not found: $VERIFY" >&2; exit 2; }

# Temporary files go next to the repo, not in /tmp (AGENTS.md section 4).
mkdir -p "$REPO/../.gsb_stage"
WORK="$(mktemp -d "$REPO/../.gsb_stage/verify-smoke-test.XXXXXX")"

SURVIVORS=()
cleanup() {
  # Stop only what this test started, by the PIDs it saved.
  local p
  for p in ${SURVIVORS[@]+"${SURVIVORS[@]}"}; do kill -KILL "$p" 2>/dev/null || true; done
  rm -rf "$WORK"
}
trap cleanup EXIT

run_case() { # <signal>
  local sig="$1" root="$WORK/$1" app_dir vpid i app_pid child_pid ok=1
  app_dir="$root/builds/linux/Creator"
  mkdir -p "$root/scripts" "$app_dir"
  cp "$VERIFY" "$root/scripts/verify.sh"
  cp "$REPO/scripts/check-log.sh" "$REPO/scripts/log-allowlist.txt" "$root/scripts/"

  # The fake app records its PID and its child's PID, then waits like a running game.
  cat >"$app_dir/GoScriptBuildCreator" <<'EOF'
#!/usr/bin/env bash
dir="$(dirname "$0")"
sleep 600 &
echo "$!" >"$dir/child.pid"
echo "$$" >"$dir/app.pid"
wait
EOF
  chmod +x "$app_dir/GoScriptBuildCreator"

  # Own process group, so the signal reaches verify.sh and its stage subshell, as Ctrl-C does.
  # A command started with & from a script inherits SIGINT as ignored, and bash cannot trap
  # a signal that was ignored at startup; env --default-signal gives it a terminal's handling.
  GSB_SMOKE_DISPLAY=:gsb-test SMOKE_SECONDS=60 setsid env --default-signal=INT,QUIT \
    bash "$root/scripts/verify.sh" smoke >"$root/verify.out" 2>&1 &
  vpid=$!

  for ((i = 0; i < 100; i++)); do [ -s "$app_dir/app.pid" ] && break; sleep 0.1; done
  if [ ! -s "$app_dir/app.pid" ]; then
    echo "FAIL [$sig]: the fake app never started. verify.sh output:" >&2
    cat "$root/verify.out" >&2
    kill -KILL -- "-$vpid" 2>/dev/null || true
    return 1
  fi
  app_pid="$(cat "$app_dir/app.pid")"
  child_pid="$(cat "$app_dir/child.pid")"
  SURVIVORS+=("$app_pid" "$child_pid")
  sleep 1 # let the smoke stage reach its wait loop

  kill "-$sig" -- "-$vpid"
  for ((i = 0; i < 150; i++)); do kill -0 "$vpid" 2>/dev/null || break; sleep 0.1; done
  if kill -0 "$vpid" 2>/dev/null; then
    echo "FAIL [$sig]: verify.sh still running 15s after SIG$sig" >&2
    kill -KILL -- "-$vpid" 2>/dev/null || true
    ok=0
  fi
  wait "$vpid" 2>/dev/null || true

  # Give the cleanup a moment to finish stopping the group.
  for ((i = 0; i < 50; i++)); do
    kill -0 "$app_pid" 2>/dev/null || kill -0 "$child_pid" 2>/dev/null || break
    sleep 0.1
  done
  if kill -0 "$app_pid" 2>/dev/null; then echo "FAIL [$sig]: the app is still running" >&2; ok=0; fi
  if kill -0 "$child_pid" 2>/dev/null; then echo "FAIL [$sig]: the app's child is still running" >&2; ok=0; fi
  [ "$ok" -eq 1 ] && echo "PASS [$sig]: app and child stopped"
  [ "$ok" -eq 1 ]
}

rc=0
run_case INT || rc=1
run_case TERM || rc=1
exit "$rc"
