#!/usr/bin/env bash
# The one check that says a change is done. Humans, agents and CI all run this script.
# A change is verified only when this exits 0. Logs go to logs/ (gitignored).
set -euo pipefail

usage() {
  cat <<'EOF'
Usage: scripts/verify.sh [options] [stage ...]

Stages (default: build test server):
  secrets   scan the files in the repo for secrets (gitleaks)
  build     compile the game in ExportRelease, once as Client/Server and once as Creator
  test      run the C# unit tests twice: without and with PT_BUILD_TARGET=CREATOR
  server    run the local-server Node tests
  export    export apps through .gsb_build_one.sh (Linux, needs Godot)
  smoke     launch each exported app, check it stays up and its log is clean. Window apps run
            on their own hidden display (Xvfb) with a fresh profile in logs/, never on the
            user's screen or with the user's projects and settings

Options:
  --full          run every stage, in the order above
  --apps LIST     apps for export and smoke, comma separated: Creator,Client,Server
                  (default: Creator)
  -h, --help      show this help

Environment:
  GODOT_BIN           Godot .NET binary for export (default: godot)
  GSB_EXPORT_TIMEOUT  seconds allowed per app export (default: 150)
  SMOKE_SECONDS       seconds each app must stay up (default: 20)
  GSB_SMOKE_DISPLAY   X display for the smoke run instead of a new hidden one (tests use it)
  GSB_SMOKE_SERVER=1  allow a Server smoke run; it can reach the live website, so it is
                      off unless asked for

Exit code: 0 only if every requested stage passed.
EOF
}

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"
LOG_DIR="$ROOT/logs"
export GSB_LOG_DIR="$LOG_DIR"
mkdir -p "$LOG_DIR"

# MSBuild reads environment variables as properties: a PT_BUILD_TARGET left in the shell
# would turn every build and test run below into a Creator build.
unset PT_BUILD_TARGET

APPS="Creator"
STAGES=()
while [ $# -gt 0 ]; do
  case "$1" in
    --full) STAGES=(secrets build test server export smoke) ;;
    --apps) APPS="${2:?--apps needs a list}"; shift ;;
    -h|--help) usage; exit 0 ;;
    secrets|build|test|server|export|smoke) STAGES+=("$1") ;;
    *) echo "Unknown argument: $1" >&2; usage >&2; exit 2 ;;
  esac
  shift
done
[ "${#STAGES[@]}" -gt 0 ] || STAGES=(build test server)

IFS=',' read -r -a APP_LIST <<<"$APPS"
for app in "${APP_LIST[@]}"; do
  case "$app" in Creator|Client|Server) ;; *) echo "Unknown app: $app" >&2; exit 2 ;; esac
done

need() { command -v "$1" >/dev/null || { echo "Missing tool: $1 ($2)" >&2; return 1; }; }

# ---------------------------------------------------------------------------- stages

stage_secrets() {
  need gitleaks "https://github.com/gitleaks/gitleaks/releases"
  gitleaks dir . --config .gitleaks.toml --redact --no-banner 2>&1 | tee "$LOG_DIR/secrets.log" | tail -n 20
}

stage_build() {
  need dotnet ".NET 10 SDK"
  echo "--- ExportRelease, Client/Server"
  dotnet build GoScriptBuild/GoScriptBuild.csproj -c ExportRelease -nologo 2>&1 \
    | tee "$LOG_DIR/verify-build-client.log" | tail -n 5
  echo "--- ExportRelease, Creator"
  dotnet build GoScriptBuild/GoScriptBuild.csproj -c ExportRelease -p:PT_BUILD_TARGET=CREATOR -nologo 2>&1 \
    | tee "$LOG_DIR/verify-build-creator.log" | tail -n 5
}

TEST_PROJ="GoScriptBuild.Tests/GoScriptBuild.Tests.csproj"

run_tests() { # <label> [msbuild args...]
  # Explicit returns: this runs under `||` in stage_test, where `set -e` is off, and a failed
  # build must never fall through to testing the previous binaries.
  local label="$1"; shift
  echo "--- tests: $label"
  rm -f "$LOG_DIR/test-$label.log"
  dotnet build "$TEST_PROJ" -c Debug -nologo "$@" 2>&1 \
    | tee "$LOG_DIR/test-$label-build.log" | tail -n 3 || return 1
  dotnet test --project "$TEST_PROJ" -c Debug --no-build \
    --results-directory "$LOG_DIR/test-results-$label" 2>&1 \
    | tee "$LOG_DIR/test-$label.log" | tail -n 15 || return 1
}

stage_test() {
  need dotnet ".NET 10 SDK"
  local rc=0
  run_tests default || rc=1
  # The Creator sources (and ScriptToolsTest) only compile with this flag.
  run_tests creator -p:PT_BUILD_TARGET=CREATOR || rc=1
  return "$rc"
}

stage_server() {
  need node "Node.js 20+"
  npm test --prefix local-server 2>&1 | tee "$LOG_DIR/test-local-server.log" | tail -n 15
}

app_target() { echo "$1" | tr '[:lower:]' '[:upper:]'; }

stage_export() {
  # EOS native libraries are required for Creator export (and Client/Server too).
  # On a fresh clone they are missing because bin/ is gitignored.
  # Run scripts/setup-linux.sh with EOS_LIB_URL_BASE set to install them.
  local app
  for app in "${APP_LIST[@]}"; do
    if [ "$app" = "Creator" ] || [ "$app" = "Client" ] || [ "$app" = "Server" ]; then
      local eos_dir="$ROOT/GoScriptBuild/addons/epic-online-services-godot/bin/linux"
      if [ ! -s "$eos_dir/libEOSSDK-Linux-Shipping.so" ] || [ ! -s "$eos_dir/libeosg.linux.template_release.x86_64.so" ]; then
        echo "ERROR: EOS native libraries missing in $eos_dir" >&2
        echo "Run: EOS_LIB_URL_BASE=<your-private-url> scripts/setup-linux.sh" >&2
        echo "Or manually place libEOSSDK-Linux-Shipping.so and libeosg.linux.template_release.x86_64.so in that directory." >&2
        return 1
      fi
    fi
  done
  for app in "${APP_LIST[@]}"; do
    echo "--- export $app"
    timeout -k 5 "${GSB_EXPORT_TIMEOUT:-150}s" "$ROOT/.gsb_build_one.sh" "$(app_target "$app")"
  done
}

# Process groups the smoke stage started, one per line. Stages run in a subshell, so a shell
# array set there is lost to this script's traps; a file is seen by both. One file per run, so
# ids left by an earlier run (whose numbers may now belong to other programs) are never used.
# Do-Not-Break: interrupting a smoke run must stop the app (scripts/tests/verify-smoke-cleanup.sh).
SMOKE_PGID_FILE="$(mktemp "$LOG_DIR/.smoke-pgids.XXXXXX")"

stop_group() { # <pgid> <seconds before SIGKILL>
  local pg="$1" i
  kill -TERM -- "-$pg" 2>/dev/null || return 0
  for ((i = 0; i < $2 * 10; i++)); do
    kill -0 -- "-$pg" 2>/dev/null || return 0
    sleep 0.1
  done
  kill -KILL -- "-$pg" 2>/dev/null || true
}

cleanup_smoke() {
  [ -s "$SMOKE_PGID_FILE" ] || return 0
  local pg
  while read -r pg; do
    if [[ "$pg" =~ ^[0-9]+$ ]]; then stop_group "$pg" 5; fi
  done <"$SMOKE_PGID_FILE"
  : >"$SMOKE_PGID_FILE"
}
trap 'cleanup_smoke; rm -f "$SMOKE_PGID_FILE"' EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

stage_smoke() {
  need setsid "util-linux; smoke runs are Linux only"
  # This runs in the stage subshell, which does not inherit the traps above.
  trap cleanup_smoke EXIT
  trap 'exit 130' INT
  trap 'exit 143' TERM
  local app exe log secs pid i launcher profile display xvfb=""
  secs="${SMOKE_SECONDS:-20}"
  for app in "${APP_LIST[@]}"; do
    exe="$ROOT/builds/linux/$app/GoScriptBuild$app"
    log="$LOG_DIR/smoke-$app.log"
    if [ "$app" = "Server" ] && [ "${GSB_SMOKE_SERVER:-0}" != "1" ]; then
      echo "Server smoke is off: it can send heartbeats to the live website. Set GSB_SMOKE_SERVER=1 to run it." >&2
      return 1
    fi
    [ -x "$exe" ] || { echo "Not exported: $exe (run the export stage first)" >&2; return 1; }

    # A fresh profile each run, so the app never opens the user's last project or settings.
    profile="$LOG_DIR/smoke-profile"
    rm -rf "$profile" && mkdir -p "$profile/config" "$profile/data" "$profile/cache"
    launcher=(env -u WAYLAND_DISPLAY XDG_CONFIG_HOME="$profile/config" XDG_DATA_HOME="$profile/data"
      XDG_CACHE_HOME="$profile/cache")
    display=""
    if [ "$app" = "Server" ]; then
      launcher+=("$exe" --headless)
    else
      display="${GSB_SMOKE_DISPLAY:-}"
      if [ -z "$display" ]; then
        # Our own hidden display, never the user's screen. -displayfd picks a free number.
        need Xvfb "install xvfb to run the window apps headless"
        rm -f "$profile/display"
        setsid Xvfb -displayfd 3 -screen 0 1600x900x24 -nolisten tcp 3>"$profile/display" >/dev/null 2>&1 &
        echo "$!" >>"$SMOKE_PGID_FILE"
        xvfb=$!
        for ((i = 0; i < 100; i++)); do [ -s "$profile/display" ] && break; sleep 0.1; done
        [ -s "$profile/display" ] || { echo "Xvfb did not start" >&2; return 1; }
        display=":$(tr -d '[:space:]' <"$profile/display")"
      fi
      launcher+=(DISPLAY="$display" "$exe" --rendering-driver opengl3)
    fi

    echo "--- smoke $app (${secs}s, log: $log)"
    # Own process group, so stopping it stops the app and anything it started, and nothing else.
    setsid "${launcher[@]}" >"$log" 2>&1 &
    pid=$!
    echo "$pid" >>"$SMOKE_PGID_FILE"

    for ((i = 0; i < secs; i++)); do
      if ! kill -0 "$pid" 2>/dev/null; then
        echo "$app exited after ${i}s. Last lines of $log:" >&2
        tail -n 30 "$log" >&2
        return 1
      fi
      sleep 1
    done

    # Only the hidden display is captured, never the user's screen.
    if [ -n "$display" ] && [ -z "${GSB_SMOKE_DISPLAY:-}" ] && command -v import >/dev/null; then
      import -display "$display" -window root "$LOG_DIR/smoke-$app.png" 2>/dev/null && echo "screenshot: $LOG_DIR/smoke-$app.png" || true
    fi

    stop_group "$pid" 10
    wait "$pid" 2>/dev/null || true
    if [ -n "$xvfb" ]; then stop_group "$xvfb" 5; wait "$xvfb" 2>/dev/null || true; xvfb=""; fi
    : >"$SMOKE_PGID_FILE"

    "$ROOT/scripts/check-log.sh" "$log"
  done
}

# ---------------------------------------------------------------------------- runner

RESULTS=()
FAILED=0
for s in "${STAGES[@]}"; do
  echo
  echo "===== $s"
  start=$(date +%s)
  # A subshell outside any `if` keeps `set -e` working inside the stage.
  set +e
  ( set -e; "stage_$s" )
  rc=$?
  set -e
  took=$(( $(date +%s) - start ))
  if [ "$rc" -eq 0 ]; then
    RESULTS+=("PASS  $s (${took}s)")
  else
    RESULTS+=("FAIL  $s (${took}s, exit $rc)")
    FAILED=1
  fi
done

{
  echo
  echo "===== verify summary ($(date '+%Y-%m-%d %H:%M:%S %Z'), commit $(git rev-parse --short HEAD 2>/dev/null || echo none))"
  printf '%s\n' "${RESULTS[@]}"
  echo "logs: $LOG_DIR"
} | tee "$LOG_DIR/verify-summary.txt"

exit "$FAILED"
