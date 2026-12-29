#!/usr/bin/env bash
# Regression tests for install-cs.sh + heavy.sh lock-wait visibility and SIGINT handling,
# plus setup.sh propagating exit 130 from install-cs.sh without printing a publish FATAL.
# Everything runs inside a private temp dir (AW_STATE_DIR, TMPDIR, stub dotnet/temporal/brew/claude);
# real HOME and ~/.agentic-workflow are never read or written.
# Run: bash scripts/tests/install-cs-heavy-sigint.test.sh
set -uo pipefail

DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
ROOT="$(cd "$DIR/.." && pwd -P)"
fail=0

check() {
  if [ "$2" = "$3" ]; then
    echo "ok - $1"
  else
    echo "not ok - $1"
    echo "  expected: $3"
    echo "  actual:   $2"
    fail=1
  fi
}

has() {
  case "$2" in
    *"$3"*) echo "ok - $1" ;;
    *)
      echo "not ok - $1"
      echo "  missing: $3"
      echo "  in:      $2"
      fail=1
      ;;
  esac
}

lacks() {
  case "$2" in
    *"$3"*)
      echo "not ok - $1"
      echo "  unexpected: $3"
      echo "  in:         $2"
      fail=1
      ;;
    *) echo "ok - $1" ;;
  esac
}

WORK_RAW="$(mktemp -d)" && [ -n "$WORK_RAW" ] || exit 1
WORK="$(cd "$WORK_RAW" && pwd -P)"
bgpids=()
bggroups=()

cleanup() {
  local p g
  for g in ${bggroups[@]+"${bggroups[@]}"}; do
    kill -TERM -- "-$g" "$g" 2>/dev/null || true
  done
  for p in ${bgpids[@]+"${bgpids[@]}"}; do
    kill -TERM "$p" 2>/dev/null || true
  done
  for g in ${bggroups[@]+"${bggroups[@]}"}; do
    if kill -0 -- "-$g" 2>/dev/null || kill -0 "$g" 2>/dev/null; then
      kill -KILL -- "-$g" "$g" 2>/dev/null || true
    fi
  done
  for p in ${bgpids[@]+"${bgpids[@]}"}; do
    if kill -0 "$p" 2>/dev/null; then
      kill -KILL "$p" 2>/dev/null || true
    fi
    wait "$p" 2>/dev/null || true
  done
  rm -rf "$WORK_RAW" 2>/dev/null || true
}
trap cleanup EXIT

# Strip any inherited heavy-wrapper env (this suite itself may run inside heavy).
for v in $(compgen -e | grep -E '^AW_(HEAVY|SESSION_HEAVY)' || true); do
  unset "$v"
done
unset AW_SINDRI_JUDGE AW_PACKETS_BIN AW_UI_EVIDENCE_BIN AW_JUDGE_PROVIDERS AW_STATE_ROOT

# =============================================================================
# Case 1: install-cs.sh --publish blocked on all box-wide heavy-job lock slots,
# then interrupted with SIGINT to its process group.
# =============================================================================
export AW_STATE_DIR="$WORK/state"
export CLAUDE_LOCAL_BIN="$WORK/localbin"
export TMPDIR="$WORK/tmp"
export DOTNET_ROOT="$WORK/dotnet-root"
export AW_SINDRI_HOME="$WORK/sindri-home"
export AW_CS_SKIP_DOWNLOADS=1
export AW_HEAVY_SESSION_PID="$$"
export AW_HEAVY_TEST_PATH="$WORK/fakebin"
export AW_HEAVY_MIN_FREE_MB=0
export AW_HEAVY_MIN_FREE_HIGH_MB=0
echo '0::/test.slice' > "$WORK/cgroup"
export AW_HEAVY_TEST_CGROUP="$WORK/cgroup"

mkdir -p "$TMPDIR" "$CLAUDE_LOCAL_BIN" "$WORK/fakebin" "$DOTNET_ROOT" "$AW_STATE_DIR/bin-r1b" "$AW_STATE_DIR/locks"
FAKE_SDK="10.0.100"
FAKE_LOG="$WORK/publishes.log"
: > "$FAKE_LOG"
export FAKE_SDK FAKE_LOG

# Stub dotnet & temporal (never run real builds or downloads).
cat > "$WORK/fakebin/dotnet" <<'FD'
#!/usr/bin/env bash
case "${1:-}" in
  --list-sdks) echo "$FAKE_SDK [$DOTNET_ROOT/sdk]"; exit 0 ;;
  publish) echo "publish $*" >> "$FAKE_LOG"; exit 0 ;;
  *) exit 0 ;;
esac
FD
chmod +x "$WORK/fakebin/dotnet"

cat > "$WORK/fakebin/temporal" <<'FT'
#!/usr/bin/env bash
echo "temporal version 0.0.0-stub"
exit 0
FT
chmod +x "$WORK/fakebin/temporal"

# Link the real scripts/heavy.sh at $AW_STATE_DIR/bin-r1b/heavy.
ln -s "$DIR/heavy.sh" "$AW_STATE_DIR/bin-r1b/heavy"

# Miniature git checkout with the real scripts/install-cs.sh and minimal inputs.
REPO="$WORK/repo"
mkdir -p "$REPO/scripts/lib" "$REPO/config/lib" "$REPO/src/Sindri/Aw.Sindri.Host"
cp "$DIR/install-cs.sh" "$REPO/scripts/install-cs.sh"
cp "$DIR/lib/sindri-build-inputs.sh" "$DIR/lib/sindri-open-runs.sh" "$REPO/scripts/lib/"
cp "$DIR/heavy.sh" "$REPO/scripts/heavy.sh"
cp "$ROOT/config/lib/heavy-config.sh" "$REPO/config/lib/heavy-config.sh"
printf '{"sdk":{"version":"%s"}}\n' "$FAKE_SDK" > "$REPO/global.json"
echo '<Project />' > "$REPO/Directory.Build.props"
printf '<Project Sdk="Microsoft.NET.Sdk" />\n' > "$REPO/src/Sindri/Aw.Sindri.Host/Aw.Sindri.Host.csproj"
echo 'class Program {}' > "$REPO/src/Sindri/Aw.Sindri.Host/Program.cs"
git -C "$REPO" -c user.name=t -c user.email=t@example.invalid init -q -b main
git -C "$REPO" -c user.name=t -c user.email=t@example.invalid add -A
git -C "$REPO" -c user.name=t -c user.email=t@example.invalid commit -q -m base

# Hold all 3 box-wide heavy-job lock slots with a live process.
echo 3 > "$AW_STATE_DIR/heavy-slots-cap"
sleep 120 &
holder_pid=$!
bgpids+=("$holder_pid")

LOCKS="$AW_STATE_DIR/locks"
for slot_dir in "$LOCKS/heavy-job.lock" "$LOCKS/heavy-job.lock.2" "$LOCKS/heavy-job.lock.3"; do
  mkdir -p "$slot_dir"
  echo "$holder_pid 2026-01-01T00:00:00Z session=1 box-wide $slot_dir 3 held" > "$slot_dir/owner"
done

# Launch install-cs.sh in its own process group with INT/TERM reset to DEFAULT
# (background jobs in non-interactive shells otherwise inherit SIG_IGN for SIGINT).
OUT_FILE="$WORK/install.out"
ERR_FILE="$WORK/install.err"
: > "$OUT_FILE"; : > "$ERR_FILE"
PATH="$WORK/fakebin:$PATH" perl -MPOSIX -e '
  POSIX::setpgid(0, 0) or die "setpgid: $!\n";
  $SIG{INT} = "DEFAULT";
  $SIG{TERM} = "DEFAULT";
  exec @ARGV or die "exec: $!\n";
' bash "$REPO/scripts/install-cs.sh" --publish > "$OUT_FILE" 2> "$ERR_FILE" < /dev/null &
ipid=$!
bgpids+=("$ipid")
bggroups+=("$ipid")

# Wait until heavy.sh writes its box-wide wait file (written right after heavy emits the wait line).
waited_ok=no
i=0
while [ "$i" -lt 100 ]; do
  for wf in "$LOCKS/heavy-wait/"*; do
    [ -f "$wf" ] || continue
    line="$(cat "$wf" 2>/dev/null || true)"
    case "$line" in
      *'"lock":"box-wide"'*) waited_ok=yes; break 2 ;;
    esac
  done
  kill -0 "$ipid" 2>/dev/null || break
  sleep 0.1
  i=$((i + 1))
done

check "install-cs.sh reached the box-wide heavy-job lock wait" "$waited_ok" "yes"

# Snapshot stderr BEFORE sending SIGINT.
err_before="$(cat "$ERR_FILE")"
before_bytes="$(wc -c < "$ERR_FILE" | tr -d ' ')"

has "before SIGINT: stderr shows live heavy lock-wait message" \
  "$err_before" "heavy: waiting for the box-wide lock"

# Send SIGINT to the install-cs.sh process group (simulating terminal ^C).
kill -INT -- "-$ipid" 2>/dev/null || true

exited=no
i=0
while [ "$i" -lt 100 ]; do
  if ! kill -0 "$ipid" 2>/dev/null; then
    exited=yes
    break
  fi
  sleep 0.1
  i=$((i + 1))
done

if [ "$exited" = yes ]; then
  wait "$ipid"
  rc=$?
else
  kill -KILL -- "-$ipid" "$ipid" 2>/dev/null || true
  wait "$ipid" 2>/dev/null || true
  rc=timeout
fi

err_full="$(cat "$ERR_FILE")"
err_after="$(tail -c "+$((before_bytes + 1))" "$ERR_FILE" 2>/dev/null || true)"

check "after SIGINT: install-cs.sh exits 130" "$rc" "130"
lacks "after SIGINT: stderr does not report publishing sindri failed" \
  "$err_full" "publishing sindri failed"
lacks "after SIGINT: stderr does not dump publish.log wait line as a failure" \
  "$err_after" "heavy: waiting for the box-wide lock"
check "after SIGINT: install-cs publish lock is cleaned up" \
  "$([ -e "$AW_STATE_DIR/bin/cs/.lock" ] && echo present || echo absent)" "absent"
check "dotnet publish never started while box-wide locks were held" \
  "$(wc -l < "$FAKE_LOG" | tr -d ' ')" "0"
check "after SIGINT: heavy wait file is removed" \
  "$(find "$LOCKS/heavy-wait" -type f 2>/dev/null | wc -l | tr -d ' ')" "0"

# Release holder process now that Case 1 is done.
kill -TERM "$holder_pid" 2>/dev/null || true
wait "$holder_pid" 2>/dev/null || true

# =============================================================================
# Case 2: setup.sh invokes scripts/install-cs.sh; when install-cs.sh exits 130,
# setup.sh must exit 130 and must NOT print "FATAL: the C# publish failed".
# =============================================================================
SETUP_ROOT="$WORK/setup-root"
SETUP_HOME="$WORK/setup-home"
SETUP_STATE="$WORK/setup-state"
SETUP_BIN="$WORK/setupbin"
mkdir -p "$SETUP_ROOT/scripts" "$SETUP_HOME" "$SETUP_STATE" "$SETUP_BIN"

cp "$ROOT/setup.sh" "$SETUP_ROOT/setup.sh"
ln -s "$ROOT/config" "$SETUP_ROOT/config"
ln -s "$ROOT/providers" "$SETUP_ROOT/providers"
ln -s "$ROOT/skills" "$SETUP_ROOT/skills"

cat > "$SETUP_ROOT/scripts/install-deps.sh" <<'EOF'
#!/usr/bin/env bash
exit 0
EOF
chmod +x "$SETUP_ROOT/scripts/install-deps.sh"

cat > "$SETUP_ROOT/scripts/install-cs.sh" <<EOF
#!/usr/bin/env bash
echo "\$*" > "$WORK/setup-install-cs.args"
exit 130
EOF
chmod +x "$SETUP_ROOT/scripts/install-cs.sh"

cat > "$SETUP_ROOT/scripts/cutover-clean-ts.sh" <<'EOF'
#!/usr/bin/env bash
echo "cutover-clean-ts should not run" >&2
exit 99
EOF
chmod +x "$SETUP_ROOT/scripts/cutover-clean-ts.sh"

cat > "$SETUP_BIN/brew" <<'EOF'
#!/usr/bin/env bash
exit 0
EOF
cat > "$SETUP_BIN/claude" <<'EOF'
#!/usr/bin/env bash
exit 0
EOF
chmod +x "$SETUP_BIN/brew" "$SETUP_BIN/claude"
if ! command -v jq >/dev/null 2>&1; then
  printf '#!/usr/bin/env bash\nexit 0\n' > "$SETUP_BIN/jq"
  chmod +x "$SETUP_BIN/jq"
fi

setup_out="$(
  HOME="$SETUP_HOME" \
  AW_STATE_DIR="$SETUP_STATE" \
  AW_NO_SYSTEM_INSTALL=1 \
  PATH="$SETUP_BIN:$PATH" \
  bash "$SETUP_ROOT/setup.sh" --providers claude 2>&1 < /dev/null
)"
setup_rc=$?

check "setup.sh invoked install-cs.sh --publish" \
  "$(cat "$WORK/setup-install-cs.args" 2>/dev/null || true)" "--publish"
check "setup.sh exits 130 when install-cs.sh exits 130" "$setup_rc" "130"
lacks "setup.sh does not print FATAL: the C# publish failed on exit 130" \
  "$setup_out" "FATAL: the C# publish failed"
lacks "setup.sh does not continue to cutover-clean-ts on exit 130" \
  "$setup_out" "cutover-clean-ts should not run"

if [ "$fail" = 0 ]; then
  echo "all install-cs-heavy-sigint tests passed"
else
  echo "install-cs-heavy-sigint tests FAILED"
  exit 1
fi
