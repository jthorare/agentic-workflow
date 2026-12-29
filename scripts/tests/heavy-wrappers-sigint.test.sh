#!/usr/bin/env bash
# Prevention tests for heavy.sh AW_HEAVY_STATUS_FD and all sibling heavy-wrapping scripts:
#   1. scripts/heavy.sh sends lock-wait diagnostics to AW_HEAVY_STATUS_FD=3 while command stderr goes
#      to a log file, and safely falls back to fd 2 for invalid/unopened AW_HEAVY_STATUS_FD values.
#   2. scripts/install-cs.sh (pack_sdk), scripts/install-meta.sh, scripts/format-touched.sh, and
#      scripts/slack-fixture.sh each surface live heavy lock-wait notices on stderr and exit 130
#      cleanly on SIGINT without reporting build/format failures or continuing loops.
#   3. Static guard over tracked scripts/*.sh (excluding scripts/heavy.sh): any script redirecting
#      a heavy invocation's stdout+stderr to a log file must set AW_HEAVY_STATUS_FD (proven against
#      both planted bad wrappers and the real tree).
# Everything runs inside a private temp dir; real HOME and ~/.agentic-workflow are never touched.
# Run: bash scripts/tests/heavy-wrappers-sigint.test.sh
set -uo pipefail

DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
ROOT="$(cd "$DIR/.." && pwd -P)"
HEAVY="$DIR/heavy.sh"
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

# Strip inherited heavy/meta env so this suite runs cleanly even inside a heavy job or meta lane.
for v in $(compgen -e | grep -E '^AW_(HEAVY|SESSION_HEAVY|META_)' || true); do
  unset "$v"
done
unset AW_SINDRI_JUDGE AW_PACKETS_BIN AW_UI_EVIDENCE_BIN AW_JUDGE_PROVIDERS AW_STATE_ROOT AW_SKIP_BUILD AW_DRY_RUN

export TMPDIR="$WORK/tmp"
mkdir -p "$TMPDIR"
echo '0::/test.slice' > "$WORK/cgroup"
export AW_HEAVY_TEST_CGROUP="$WORK/cgroup"
export AW_HEAVY_SESSION_PID="$$"
export AW_HEAVY_MIN_FREE_MB=0
export AW_HEAVY_MIN_FREE_HIGH_MB=0

STUB_SYS="$WORK/stub-sys"
mkdir -p "$STUB_SYS"
printf '#!/usr/bin/env bash\nexit 1\n' > "$STUB_SYS/systemd-run"
chmod +x "$STUB_SYS/systemd-run"
export AW_HEAVY_TEST_PATH="$STUB_SYS"

# wait_for_waitfile <locks-dir> <lock-type> <pid>
wait_for_waitfile() {
  local locks="$1" kind="$2" pid="$3" i=0 wf line
  while [ "$i" -lt 100 ]; do
    for wf in "$locks/heavy-wait/"*; do
      [ -f "$wf" ] || continue
      line="$(cat "$wf" 2>/dev/null || true)"
      case "$line" in
        *"\"lock\":\"$kind\""*) return 0 ;;
      esac
    done
    kill -0 "$pid" 2>/dev/null || return 1
    sleep 0.1
    i=$((i + 1))
  done
  return 1
}

# stop_and_wait <pgid-pid>: send SIGINT to process group and store exit code (or "timeout") in STOP_RC.
# Must be called directly (never in $(...)) so `wait` reaps our direct background child.
stop_and_wait() {
  local pid="$1" i=0 exited=no rc=0
  STOP_RC=""
  kill -INT -- "-$pid" 2>/dev/null || true
  while [ "$i" -lt 100 ]; do
    if ! kill -0 "$pid" 2>/dev/null; then
      exited=yes
      break
    fi
    sleep 0.1
    i=$((i + 1))
  done
  if [ "$exited" = yes ]; then
    wait "$pid"
    rc=$?
    STOP_RC="$rc"
  else
    kill -KILL -- "-$pid" "$pid" 2>/dev/null || true
    wait "$pid" 2>/dev/null || true
    STOP_RC="timeout"
  fi
}

# launch_pg <stdout> <stderr> <cmd...>: start in own process group with INT/TERM reset to DEFAULT.
launch_pg() {
  local out_f="$1" err_f="$2"; shift 2
  : > "$out_f"; : > "$err_f"
  perl -MPOSIX -e '
    POSIX::setpgid(0, 0) or die "setpgid: $!\n";
    $SIG{INT} = "DEFAULT";
    $SIG{TERM} = "DEFAULT";
    exec @ARGV or die "exec: $!\n";
  ' "$@" > "$out_f" 2> "$err_f" < /dev/null &
  LAUNCHED_PID=$!
  bgpids+=("$LAUNCHED_PID")
  bggroups+=("$LAUNCHED_PID")
}

# =============================================================================
# Case 1: scripts/heavy.sh AW_HEAVY_STATUS_FD=3 and invalid-FD fallback
# =============================================================================
H_STATE="$WORK/h-state"
H_LOCKS="$H_STATE/locks"
mkdir -p "$H_LOCKS"
sleep 120 &
h_holder=$!
bgpids+=("$h_holder")
mkdir -p "$H_LOCKS/heavy-job.lock"
echo "$h_holder 2026-01-01T00:00:00Z session=1 box-wide $H_LOCKS/heavy-job.lock 1 held" > "$H_LOCKS/heavy-job.lock/owner"

FD3_OUT="$WORK/fd3.out"
CMD_LOG="$WORK/cmd.log"
: > "$FD3_OUT"; : > "$CMD_LOG"
AW_STATE_DIR="$H_STATE" AW_HEAVY_SLOTS=1 AW_HEAVY_STATUS_FD=3 \
  bash "$HEAVY" --expensive bash -c 'echo cmd-stdout; echo cmd-stderr >&2' \
  3> "$FD3_OUT" > "$CMD_LOG" 2>&1 < /dev/null &
hp=$!
bgpids+=("$hp")

waited=no
if wait_for_waitfile "$H_LOCKS" "box-wide" "$hp"; then waited=yes; fi
check "heavy.sh FD=3: reached box-wide lock wait" "$waited" "yes"
has "heavy.sh FD=3: wait notice written to fd 3 while blocked" \
  "$(cat "$FD3_OUT")" "heavy: waiting for the box-wide lock"
lacks "heavy.sh FD=3: wait notice not written into command log" \
  "$(cat "$CMD_LOG")" "heavy: waiting for the box-wide lock"

# Release slot and let command finish.
rm -rf "$H_LOCKS/heavy-job.lock"
wait "$hp"; hrc=$?
check "heavy.sh FD=3: command exited 0 after slot freed" "$hrc" "0"
has "heavy.sh FD=3: command stdout landed in log" "$(cat "$CMD_LOG")" "cmd-stdout"
has "heavy.sh FD=3: command stderr landed in log" "$(cat "$CMD_LOG")" "cmd-stderr"
lacks "heavy.sh FD=3: command output did not leak to fd 3" "$(cat "$FD3_OUT")" "cmd-stderr"

# Invalid / unopened AW_HEAVY_STATUS_FD falls back safely to fd 2.
mkdir -p "$WORK/fast/scripts"
ln -s "$ROOT/config" "$WORK/fast/config"
FAST_HEAVY="$WORK/fast/scripts/heavy-fast.sh"
sed 's/^TIMEOUT=5400$/TIMEOUT=0/' "$HEAVY" > "$FAST_HEAVY"
mkdir -p "$H_LOCKS/heavy-job.lock"
echo "$h_holder 2026-01-01T00:00:00Z session=1 box-wide $H_LOCKS/heavy-job.lock 1 held" > "$H_LOCKS/heavy-job.lock/owner"

for bad_fd in "abc" "0" "-1" "99"; do
  AW_STATE_DIR="$H_STATE" AW_HEAVY_SLOTS=1 AW_HEAVY_STATUS_FD="$bad_fd" \
    bash "$FAST_HEAVY" --expensive true > "$WORK/bad.out" 2> "$WORK/bad.err" < /dev/null
  brc=$?
  berr="$(cat "$WORK/bad.err")"
  check "heavy.sh invalid AW_HEAVY_STATUS_FD=$bad_fd: exits 75 (timeout, no crash)" "$brc" "75"
  has "heavy.sh invalid AW_HEAVY_STATUS_FD=$bad_fd: wait notice falls back to stderr" \
    "$berr" "heavy: waiting for the box-wide lock"
  lacks "heavy.sh invalid AW_HEAVY_STATUS_FD=$bad_fd: no Bad file descriptor error" \
    "$berr" "Bad file descriptor"
done

# Read-only AW_HEAVY_STATUS_FD (3</dev/null) also falls back safely to fd 2 without Bad file descriptor.
AW_STATE_DIR="$H_STATE" AW_HEAVY_SLOTS=1 AW_HEAVY_STATUS_FD=3 \
  bash "$FAST_HEAVY" --expensive true 3< /dev/null > "$WORK/ro.out" 2> "$WORK/ro.err" < /dev/null
rorc=$?
roerr="$(cat "$WORK/ro.err")"
check "heavy.sh read-only AW_HEAVY_STATUS_FD=3: exits 75 (timeout, no crash)" "$rorc" "75"
has "heavy.sh read-only AW_HEAVY_STATUS_FD=3: wait notice falls back to stderr" \
  "$roerr" "heavy: waiting for the box-wide lock"
lacks "heavy.sh read-only AW_HEAVY_STATUS_FD=3: no Bad file descriptor error" \
  "$roerr" "Bad file descriptor"

rm -rf "$H_LOCKS/heavy-job.lock"
kill -TERM "$h_holder" 2>/dev/null || true
wait "$h_holder" 2>/dev/null || true

# =============================================================================
# Case 1b: AW_HEAVY_STATUS_FD (> 2) must NOT leak to launched job or nested exec
# =============================================================================
FD3_LEAK_OUT="$WORK/fd3-leak.out"
FD3_LEAK_LOG="$WORK/fd3-leak.log"
GRANDCHILD_PID_FILE="$WORK/grandchild.pid"
: > "$FD3_LEAK_OUT"; : > "$FD3_LEAK_LOG"
t_pipe0=$SECONDS
# Simulate a caller with stderr piped (`3>&2 > log 2>&1` inside `2>&1 | cat`):
# a background grandchild with stdout/stderr redirected to /dev/null must NOT keep fd 3 open
# and block the pipe, and writes to >&3 inside the job must NOT reach the pipe.
# The grandchild leaves the job's process group (perl, as heavy.sh does without setsid): what stays in the group is ended
# by heavy before it gives the slot back (#6280), and that would close a leaked fd 3 too. It sleeps 10 s and the pipe has
# 8 s to close: at a load of 80 the wrapper alone took 3 s here, which was the old limit under a sleep of 4 s.
pipe_out="$(
  {
    AW_STATE_DIR="$H_STATE" AW_HEAVY_SLOTS=1 AW_HEAVY_STATUS_FD=3 \
      bash "$HEAVY" --light bash -c '
        echo LEAKED_FD3 >&3 2>/dev/null || true
        (perl -e "setpgrp(0, 0); exec @ARGV" sleep 10 >/dev/null 2>&1 </dev/null & echo $! > "$1")
        echo job-done
      ' _ "$GRANDCHILD_PID_FILE" 3>&2 > "$FD3_LEAK_LOG" 2>&1 < /dev/null
  } 2>&1 | cat
)"
pipe_elapsed=$((SECONDS - t_pipe0))
if [ -s "$GRANDCHILD_PID_FILE" ]; then
  gc_pid="$(cat "$GRANDCHILD_PID_FILE" 2>/dev/null || true)"
  [ -n "$gc_pid" ] && kill -TERM "$gc_pid" 2>/dev/null || true
fi
lacks "heavy.sh FD=3 no-leak: child write to >&3 does not reach caller status pipe" "$pipe_out" "LEAKED_FD3"
has "heavy.sh FD=3 no-leak: child stdout still reaches log" "$(cat "$FD3_LEAK_LOG")" "job-done"
check "heavy.sh FD=3 no-leak: background grandchild does not block status pipe" \
  "$([ "$pipe_elapsed" -lt 8 ] && echo fast || echo slow:${pipe_elapsed}s)" "fast"

# Nested heavy (AW_HEAVY_LOCK_HELD=1) must also close AW_HEAVY_STATUS_FD before exec "$@".
NEST_FD3="$WORK/nest-fd3.out"
NEST_LOG="$WORK/nest.log"
: > "$NEST_FD3"; : > "$NEST_LOG"
AW_STATE_DIR="$H_STATE" AW_HEAVY_LOCK_HELD=1 AW_HEAVY_STATUS_FD=3 \
  bash "$HEAVY" --light bash -c 'echo LEAKED_NESTED >&3 2>/dev/null || true; echo nested-ok' \
  3> "$NEST_FD3" > "$NEST_LOG" 2>&1 < /dev/null
lacks "heavy.sh nested FD=3 no-leak: child write to >&3 does not reach fd 3" "$(cat "$NEST_FD3")" "LEAKED_NESTED"
has "heavy.sh nested FD=3 no-leak: child stdout reaches log" "$(cat "$NEST_LOG")" "nested-ok"

# =============================================================================
# Case 1c: INT/TERM trap must run release() once so a waiting job's new lock survives EXIT
# =============================================================================
DR_STATE="$WORK/dr-state"
DR_LOCKS="$DR_STATE/locks"
DR_STUB="$WORK/dr-stub"
DR_REAL_RMDIR="$(command -v rmdir)"
DR_FLAG="$WORK/dr-reacquired"
DR_JOB_PID="$WORK/dr-job.pid"
mkdir -p "$DR_LOCKS" "$DR_STUB"
rm -f "$DR_FLAG" "$DR_JOB_PID"

# Stub rmdir: the first time heavy-job.lock is removed, immediately simulate a waiting job
# taking heavy-job.lock with a live owner. If heavy.sh's EXIT trap runs release() a second time
# with stale HELD entries, it will unlink owner and rmdir the new holder's live lock.
cat > "$DR_STUB/rmdir" <<STUB
#!/usr/bin/env bash
"$DR_REAL_RMDIR" "\$@"
rc=\$?
if [ "\$rc" -eq 0 ] && [ "\${1:-}" = "$DR_LOCKS/heavy-job.lock" ] && [ ! -e "$DR_FLAG" ]; then
  : > "$DR_FLAG"
  mkdir -p "$DR_LOCKS/heavy-job.lock"
  echo "$$ 2026-01-01T00:00:00Z session=next-holder" > "$DR_LOCKS/heavy-job.lock/owner"
fi
exit \$rc
STUB
chmod +x "$DR_STUB/rmdir"

perl -e '$SIG{INT}="DEFAULT"; $SIG{TERM}="DEFAULT"; exec @ARGV' \
  env AW_STATE_DIR="$DR_STATE" AW_HEAVY_SLOTS=1 AW_HEAVY_TEST_PATH="$DR_STUB" \
  bash "$HEAVY" --expensive bash -c 'echo $$ > "$1"; exec sleep 60' _ "$DR_JOB_PID" \
  > /dev/null 2>&1 < /dev/null &
dr_hp=$!
bgpids+=("$dr_hp")

dr_started=no
for _i in $(seq 1 60); do
  if [ -s "$DR_JOB_PID" ] && [ -f "$DR_LOCKS/heavy-job.lock/owner" ]; then dr_started=yes; break; fi
  sleep 0.05
done
check "heavy.sh double-release: job acquired box-wide lock" "$dr_started" "yes"
kill -INT "$dr_hp" 2>/dev/null || true
wait "$dr_hp"; dr_rc=$?
check "heavy.sh double-release: SIGINT exits 130" "$dr_rc" "130"
check "heavy.sh double-release: stub simulated next holder taking lock" \
  "$([ -f "$DR_FLAG" ] && echo yes || echo no)" "yes"
check "heavy.sh double-release: next holder's lock dir survives EXIT trap" \
  "$([ -d "$DR_LOCKS/heavy-job.lock" ] && echo kept || echo destroyed)" "kept"
has "heavy.sh double-release: next holder's owner file survives EXIT trap" \
  "$(cat "$DR_LOCKS/heavy-job.lock/owner" 2>/dev/null || true)" "session=next-holder"
rm -rf "$DR_LOCKS/heavy-job.lock"

# =============================================================================
# Case 1d: stop_job() waits for SIGTERM-catching child (and kills SIGTERM-ignoring child)
# before releasing locks and exiting 130
# =============================================================================
SJ_STATE="$WORK/sj-state"
SJ_LOCKS="$SJ_STATE/locks"
SJ_PID="$WORK/sj-job.pid"
SJ_DONE="$WORK/sj-job.done"
mkdir -p "$SJ_LOCKS"
rm -f "$SJ_PID" "$SJ_DONE"

perl -e '$SIG{INT}="DEFAULT"; $SIG{TERM}="DEFAULT"; exec @ARGV' \
  env AW_STATE_DIR="$SJ_STATE" AW_HEAVY_SLOTS=1 \
  bash "$HEAVY" --expensive perl -e '
    open my $pf, ">", $ARGV[0] or die $!; print $pf "$$\n"; close $pf;
    $SIG{TERM} = sub {
      select(undef, undef, undef, 0.6);
      open my $df, ">", $ARGV[1] or die $!; print $df "cleaned\n"; close $df;
      exit 0;
    };
    sleep 60;
  ' "$SJ_PID" "$SJ_DONE" > /dev/null 2>&1 < /dev/null &
sj_hp=$!
bgpids+=("$sj_hp")

sj_started=no
for _i in $(seq 1 60); do
  if [ -s "$SJ_PID" ] && [ -d "$SJ_LOCKS/heavy-job.lock" ]; then sj_started=yes; break; fi
  sleep 0.05
done
check "heavy.sh stop_job (TERM-catching): job started and holds box-wide lock" "$sj_started" "yes"
sj_jp="$(cat "$SJ_PID" 2>/dev/null || true)"
kill -INT "$sj_hp" 2>/dev/null || true
sleep 0.2
check "heavy.sh stop_job (TERM-catching): lock stays held while child is still stopping" \
  "$([ -d "$SJ_LOCKS/heavy-job.lock" ] && echo held || echo released-early)" "held"
wait "$sj_hp"; sj_rc=$?
check "heavy.sh stop_job (TERM-catching): exits 130" "$sj_rc" "130"
check "heavy.sh stop_job (TERM-catching): child is already gone when heavy exits" \
  "$(kill -0 "${sj_jp:-0}" 2>/dev/null && echo alive || echo gone)" "gone"
check "heavy.sh stop_job (TERM-catching): child finished its TERM cleanup" \
  "$(cat "$SJ_DONE" 2>/dev/null || true)" "cleaned"
check "heavy.sh stop_job (TERM-catching): locks released after child stopped" \
  "$(find "$SJ_LOCKS" -name '*.lock*' -type d 2>/dev/null | wc -l | tr -d ' ')" "0"

# SIGTERM-ignoring child: stop_job escalates to SIGKILL after grace window and releases locks only after child dies.
SJK_PID="$WORK/sjk-job.pid"
rm -f "$SJK_PID"
perl -e '$SIG{INT}="DEFAULT"; $SIG{TERM}="DEFAULT"; exec @ARGV' \
  env AW_STATE_DIR="$SJ_STATE" AW_HEAVY_SLOTS=1 \
  bash "$HEAVY" --expensive perl -e '
    open my $pf, ">", $ARGV[0] or die $!; print $pf "$$\n"; close $pf;
    $SIG{TERM} = "IGNORE";
    sleep 60;
  ' "$SJK_PID" > /dev/null 2>&1 < /dev/null &
sjk_hp=$!
bgpids+=("$sjk_hp")

sjk_started=no
for _i in $(seq 1 60); do
  if [ -s "$SJK_PID" ] && [ -d "$SJ_LOCKS/heavy-job.lock" ]; then sjk_started=yes; break; fi
  sleep 0.05
done
check "heavy.sh stop_job (TERM-ignoring): job started and holds box-wide lock" "$sjk_started" "yes"
sjk_jp="$(cat "$SJK_PID" 2>/dev/null || true)"
kill -INT "$sjk_hp" 2>/dev/null || true
wait "$sjk_hp"; sjk_rc=$?
check "heavy.sh stop_job (TERM-ignoring): exits 130 after SIGKILL escalation" "$sjk_rc" "130"
check "heavy.sh stop_job (TERM-ignoring): child is gone when heavy exits" \
  "$(kill -0 "${sjk_jp:-0}" 2>/dev/null && echo alive || echo gone)" "gone"
check "heavy.sh stop_job (TERM-ignoring): locks released after SIGKILL" \
  "$(find "$SJ_LOCKS" -name '*.lock*' -type d 2>/dev/null | wc -l | tr -d ' ')" "0"

# =============================================================================
# Case 2: scripts/install-meta.sh live wait notice + clean SIGINT exit 130
# =============================================================================
M_STATE="$WORK/meta-state"
M_HOME="$WORK/meta-home"
M_LOCKS="$M_STATE/locks"
M_REPO="$WORK/meta-repo"
M_LOG="$WORK/meta-dotnet.log"
: > "$M_LOG"
mkdir -p "$M_STATE/bin-r1b" "$M_LOCKS" "$M_HOME/.dotnet" "$M_HOME/.claude" \
  "$M_REPO/scripts" "$M_REPO/config/hooks/adapters" "$M_REPO/config/lib" "$M_REPO/src/Meta" "$M_REPO/schemas" "$M_REPO/config/launcher"
ln -s "$HEAVY" "$M_STATE/bin-r1b/heavy"

cp "$DIR/install-meta.sh" "$DIR/meta-launch.sh" "$DIR/meta-lane.sh" "$DIR/launcher-lib.sh" \
   "$DIR/meta-team-lib.sh" "$DIR/meta-version-lib.sh" "$DIR/meta-oom-lib.sh" \
   "$DIR/meta-start-lock.sh" "$DIR/meta-build-paths.txt" "$M_REPO/scripts/"
cp "$ROOT/config/hooks/adapters/"* "$M_REPO/config/hooks/adapters/"
cp -r "$ROOT/config/lib/." "$M_REPO/config/lib/"
cp "$ROOT/config/hooks/meta-stop-gate.sh" "$ROOT/config/hooks/meta-outbox.sh" "$ROOT/config/hooks/meta-board-line.sh" "$M_REPO/config/hooks/"
cp "$ROOT/schemas/launcher.schema.json" "$M_REPO/schemas/"
cp "$ROOT/config/launcher/"*.json "$M_REPO/config/launcher/"
FAKE_SDK="10.0.100"
printf '{"sdk":{"version":"%s"}}\n' "$FAKE_SDK" > "$M_REPO/global.json"
echo 'class Program {}' > "$M_REPO/src/Meta/a.cs"
git -C "$M_REPO" -c user.name=t -c user.email=t@example.invalid init -q -b main
git -C "$M_REPO" -c user.name=t -c user.email=t@example.invalid add -A
git -C "$M_REPO" -c user.name=t -c user.email=t@example.invalid commit -q -m base

cat > "$M_HOME/.dotnet/dotnet" <<STUB
#!/usr/bin/env bash
case "\${1:-}" in
  --list-sdks) echo "$FAKE_SDK [$M_HOME/.dotnet/sdk]" ;;
  --info) echo "  RID:         osx-arm64" ;;
  publish) echo "publish \$*" >> "$M_LOG"; exit 0 ;;
  *) exit 0 ;;
esac
STUB
chmod +x "$M_HOME/.dotnet/dotnet"

sleep 120 &
m_holder=$!
bgpids+=("$m_holder")
mkdir -p "$M_LOCKS/heavy-job.lock"
echo "$m_holder 2026-01-01T00:00:00Z session=1 box-wide $M_LOCKS/heavy-job.lock 1 held" > "$M_LOCKS/heavy-job.lock/owner"

M_OUT="$WORK/meta.out"
M_ERR="$WORK/meta.err"
launch_pg "$M_OUT" "$M_ERR" \
  env HOME="$M_HOME" AW_STATE_DIR="$M_STATE" AW_HEAVY_SLOTS=1 AW_META_NO_OOM_CHECK=1 \
  CLAUDE_LOCAL_BIN="$WORK/meta-bin" \
  bash "$M_REPO/scripts/install-meta.sh" --provider claude --allow-worktree
mpid="$LAUNCHED_PID"

waited=no
if wait_for_waitfile "$M_LOCKS" "box-wide" "$mpid"; then waited=yes; fi
check "install-meta.sh: reached box-wide lock wait" "$waited" "yes"
m_err_before="$(cat "$M_ERR")"
m_before_bytes="$(wc -c < "$M_ERR" | tr -d ' ')"
has "install-meta.sh before SIGINT: stderr shows live heavy lock-wait message" \
  "$m_err_before" "heavy: waiting for the box-wide lock"

stop_and_wait "$mpid"; mrc="$STOP_RC"
m_err_full="$(cat "$M_ERR")"
m_err_after="$(tail -c "+$((m_before_bytes + 1))" "$M_ERR" 2>/dev/null || true)"
check "install-meta.sh after SIGINT: exits 130" "$mrc" "130"
has "install-meta.sh after SIGINT: prints clean interrupt message" "$m_err_full" "install-meta: interrupted"
lacks "install-meta.sh after SIGINT: does not dump wait line from publish.log" \
  "$m_err_after" "heavy: waiting for the box-wide lock"
lacks "install-meta.sh after SIGINT: does not report produced no aw-meta" \
  "$m_err_full" "produced no aw-meta"
check "install-meta.sh after SIGINT: dotnet publish never ran" "$(wc -l < "$M_LOG" | tr -d ' ')" "0"
check "install-meta.sh after SIGINT: scratch tree cleaned up" \
  "$(find "$M_STATE/cache/meta-build" -maxdepth 1 -name 'tree.*' 2>/dev/null | wc -l | tr -d ' ')" "0"
check "install-meta.sh after SIGINT: heavy wait file removed" \
  "$(find "$M_LOCKS/heavy-wait" -type f 2>/dev/null | wc -l | tr -d ' ')" "0"

rm -rf "$M_LOCKS/heavy-job.lock"
kill -TERM "$m_holder" 2>/dev/null || true
wait "$m_holder" 2>/dev/null || true

# =============================================================================
# Case 3: scripts/format-touched.sh live wait notice + clean SIGINT exit 130 (no loop continuation)
# =============================================================================
F_STATE="$WORK/fmt-state"
F_LOCKS="$F_STATE/locks"
F_REPO="$WORK/fmt-repo"
F_BIN="$WORK/fmt-bin"
F_LOG="$WORK/fmt-dotnet.log"
: > "$F_LOG"
mkdir -p "$F_LOCKS" "$F_REPO/A" "$F_REPO/B" "$F_BIN"
echo '<Project Sdk="Microsoft.NET.Sdk" />' > "$F_REPO/A/A.csproj"
echo 'class A {}' > "$F_REPO/A/A.cs"
echo '<Project Sdk="Microsoft.NET.Sdk" />' > "$F_REPO/B/B.csproj"
echo 'class B {}' > "$F_REPO/B/B.cs"
git -C "$F_REPO" -c user.name=t -c user.email=t@example.invalid init -q -b main

cat > "$F_BIN/dotnet" <<STUB
#!/usr/bin/env bash
echo "dotnet \$*" >> "$F_LOG"
exit 0
STUB
chmod +x "$F_BIN/dotnet"

sleep 120 &
f_holder=$!
bgpids+=("$f_holder")
mkdir -p "$F_LOCKS/heavy-light.lock"
echo "$f_holder 2026-01-01T00:00:00Z session=1 light $F_LOCKS/heavy-light.lock 1 held" > "$F_LOCKS/heavy-light.lock/owner"

F_OUT="$WORK/fmt.out"
F_ERR="$WORK/fmt.err"
launch_pg "$F_OUT" "$F_ERR" \
  env PATH="$F_BIN:$PATH" AW_STATE_DIR="$F_STATE" AW_HEAVY="$HEAVY" AW_HEAVY_LIGHT_SLOTS=1 \
  bash "$DIR/format-touched.sh" "$F_REPO/A/A.cs" "$F_REPO/B/B.cs"
fpid="$LAUNCHED_PID"

waited=no
if wait_for_waitfile "$F_LOCKS" "light" "$fpid"; then waited=yes; fi
check "format-touched.sh: reached light lock wait" "$waited" "yes"
f_err_before="$(cat "$F_ERR")"
f_before_bytes="$(wc -c < "$F_ERR" | tr -d ' ')"
has "format-touched.sh before SIGINT: stderr shows live heavy lock-wait message" \
  "$f_err_before" "heavy: waiting for the light lock"

stop_and_wait "$fpid"; frc="$STOP_RC"
f_out_full="$(cat "$F_OUT")"
f_err_full="$(cat "$F_ERR")"
f_err_after="$(tail -c "+$((f_before_bytes + 1))" "$F_ERR" 2>/dev/null || true)"
check "format-touched.sh after SIGINT: exits 130" "$frc" "130"
has "format-touched.sh after SIGINT: prints clean interrupt message" "$f_err_full" "format-touched: interrupted"
lacks "format-touched.sh after SIGINT: does not report format summary for project A" \
  "$f_out_full" "format A/A.csproj:"
lacks "format-touched.sh after SIGINT: does not continue loop to project B" \
  "$f_out_full" "format B/B.csproj:"
lacks "format-touched.sh after SIGINT: does not dump wait line after interrupt" \
  "$f_err_after" "heavy: waiting for the light lock"
check "format-touched.sh after SIGINT: dotnet format never ran" "$(wc -l < "$F_LOG" | tr -d ' ')" "0"
check "format-touched.sh after SIGINT: heavy wait file removed" \
  "$(find "$F_LOCKS/heavy-wait" -type f 2>/dev/null | wc -l | tr -d ' ')" "0"

rm -rf "$F_LOCKS/heavy-light.lock"
kill -TERM "$f_holder" 2>/dev/null || true
wait "$f_holder" 2>/dev/null || true

# =============================================================================
# Case 4: scripts/slack-fixture.sh live wait notice + clean SIGINT exit 130
# =============================================================================
S_STATE="$WORK/slack-state"
S_LOCKS="$S_STATE/locks"
S_HOME="$TMPDIR/slack-fixture-test"
S_BIN="$WORK/slack-bin"
S_LOG="$WORK/slack-dotnet.log"
: > "$S_LOG"
mkdir -p "$S_LOCKS" "$S_BIN"

cat > "$S_BIN/dotnet" <<STUB
#!/usr/bin/env bash
echo "dotnet \$*" >> "$S_LOG"
exit 0
STUB
chmod +x "$S_BIN/dotnet"

sleep 120 &
s_holder=$!
bgpids+=("$s_holder")
mkdir -p "$S_LOCKS/heavy-light.lock"
echo "$s_holder 2026-01-01T00:00:00Z session=1 light $S_LOCKS/heavy-light.lock 1 held" > "$S_LOCKS/heavy-light.lock/owner"

S_OUT="$WORK/slack.out"
S_ERR="$WORK/slack.err"
launch_pg "$S_OUT" "$S_ERR" \
  env PATH="$S_BIN:$PATH" AW_STATE_DIR="$S_STATE" AW_HEAVY="$HEAVY" AW_HEAVY_LIGHT_SLOTS=1 \
  SLACK_FIXTURE_HOME="$S_HOME" AW_SLACK_FAKE="" \
  bash "$DIR/slack-fixture.sh" up
spid="$LAUNCHED_PID"

waited=no
if wait_for_waitfile "$S_LOCKS" "light" "$spid"; then waited=yes; fi
check "slack-fixture.sh: reached light lock wait" "$waited" "yes"
s_err_before="$(cat "$S_ERR")"
has "slack-fixture.sh before SIGINT: stderr shows live heavy lock-wait message" \
  "$s_err_before" "heavy: waiting for the light lock"

stop_and_wait "$spid"; src="$STOP_RC"
s_err_full="$(cat "$S_ERR")"
check "slack-fixture.sh after SIGINT: exits 130" "$src" "130"
has "slack-fixture.sh after SIGINT: prints clean interrupt message" "$s_err_full" "slack-fixture: interrupted"
lacks "slack-fixture.sh after SIGINT: does not report dotnet build failed" \
  "$s_err_full" "dotnet build of the fake Slack host failed"
check "slack-fixture.sh after SIGINT: dotnet build never ran" "$(wc -l < "$S_LOG" | tr -d ' ')" "0"
check "slack-fixture.sh after SIGINT: heavy wait file removed" \
  "$(find "$S_LOCKS/heavy-wait" -type f 2>/dev/null | wc -l | tr -d ' ')" "0"

rm -rf "$S_LOCKS/heavy-light.lock"
kill -TERM "$s_holder" 2>/dev/null || true
wait "$s_holder" 2>/dev/null || true

# =============================================================================
# Case 5: scripts/install-cs.sh pack_sdk() live wait notice + clean SIGINT exit 130
# =============================================================================
P_STATE="$WORK/pack-state"
P_LOCKS="$P_STATE/locks"
P_REPO="$WORK/pack-repo"
P_BIN="$WORK/pack-bin"
P_LOG="$WORK/pack-dotnet.log"
: > "$P_LOG"
mkdir -p "$P_STATE/bin-r1b" "$P_LOCKS" "$P_BIN" \
  "$P_REPO/scripts/lib" "$P_REPO/config/lib" "$P_REPO/src/Sindri/Aw.Sindri.Host" \
  "$P_REPO/src/Toolkit/Aw.Sindri.Toolkit" "$P_REPO/src/Aw.Analyzers"
ln -s "$HEAVY" "$P_STATE/bin-r1b/heavy"

cp "$DIR/install-cs.sh" "$P_REPO/scripts/install-cs.sh"
cp "$DIR/lib/sindri-build-inputs.sh" "$DIR/lib/sindri-open-runs.sh" "$P_REPO/scripts/lib/"
cp "$HEAVY" "$P_REPO/scripts/heavy.sh"
cp "$ROOT/config/lib/heavy-config.sh" "$P_REPO/config/lib/heavy-config.sh"
printf '{"sdk":{"version":"%s"}}\n' "$FAKE_SDK" > "$P_REPO/global.json"
echo '<Project />' > "$P_REPO/Directory.Build.props"
printf '<Project Sdk="Microsoft.NET.Sdk" />\n' > "$P_REPO/src/Sindri/Aw.Sindri.Host/Aw.Sindri.Host.csproj"
echo 'class Program {}' > "$P_REPO/src/Sindri/Aw.Sindri.Host/Program.cs"
printf '<Project Sdk="Microsoft.NET.Sdk" />\n' > "$P_REPO/src/Toolkit/Aw.Sindri.Toolkit/Aw.Sindri.Toolkit.csproj"
echo 'class Sdk {}' > "$P_REPO/src/Toolkit/Aw.Sindri.Toolkit/Sdk.cs"
git -C "$P_REPO" -c user.name=t -c user.email=t@example.invalid init -q -b main
git -C "$P_REPO" -c user.name=t -c user.email=t@example.invalid add -A
git -C "$P_REPO" -c user.name=t -c user.email=t@example.invalid commit -q -m base

cat > "$P_BIN/dotnet" <<STUB
#!/usr/bin/env bash
case "\${1:-}" in
  --list-sdks) echo "$FAKE_SDK [$WORK/pack-dotnet/sdk]" ;;
  pack) echo "pack \$*" >> "$P_LOG"; exit 0 ;;
  *) exit 0 ;;
esac
STUB
chmod +x "$P_BIN/dotnet"

# Learn the stamp via --dry-run and pre-mark build-info so publish() returns early and pack_sdk() runs.
p_dry="$(PATH="$P_BIN:$PATH" AW_STATE_DIR="$P_STATE" DOTNET_ROOT="$WORK/pack-dotnet" AW_CS_SKIP_DOWNLOADS=1 \
  bash "$P_REPO/scripts/install-cs.sh" --publish --dry-run 2>&1)"
p_stamp="$(printf '%s\n' "$p_dry" | sed -n 's|.*into .*/bin/cs/\([0-9a-f]\{16\}\).*|\1|p' | head -1)"
check "install-cs pack_sdk setup: resolved stamp from dry-run" "$([ -n "$p_stamp" ] && echo yes || echo no)" "yes"
mkdir -p "$P_STATE/bin/cs/$p_stamp"
echo "commit=stub" > "$P_STATE/bin/cs/$p_stamp/build-info"

sleep 120 &
p_holder=$!
bgpids+=("$p_holder")
mkdir -p "$P_LOCKS/heavy-job.lock"
echo "$p_holder 2026-01-01T00:00:00Z session=1 box-wide $P_LOCKS/heavy-job.lock 1 held" > "$P_LOCKS/heavy-job.lock/owner"

P_OUT="$WORK/pack.out"
P_ERR="$WORK/pack.err"
launch_pg "$P_OUT" "$P_ERR" \
  env PATH="$P_BIN:$PATH" AW_STATE_DIR="$P_STATE" AW_HEAVY_SLOTS=1 \
  DOTNET_ROOT="$WORK/pack-dotnet" AW_SINDRI_HOME="$WORK/pack-sindri" AW_CS_SKIP_DOWNLOADS=1 \
  bash "$P_REPO/scripts/install-cs.sh" --publish
ppid="$LAUNCHED_PID"

waited=no
if wait_for_waitfile "$P_LOCKS" "box-wide" "$ppid"; then waited=yes; fi
check "install-cs pack_sdk: reached box-wide lock wait" "$waited" "yes"
p_err_before="$(cat "$P_ERR")"
p_before_bytes="$(wc -c < "$P_ERR" | tr -d ' ')"
has "install-cs pack_sdk before SIGINT: stderr shows live heavy lock-wait message" \
  "$p_err_before" "heavy: waiting for the box-wide lock"

stop_and_wait "$ppid"; prc="$STOP_RC"
p_err_full="$(cat "$P_ERR")"
p_err_after="$(tail -c "+$((p_before_bytes + 1))" "$P_ERR" 2>/dev/null || true)"
check "install-cs pack_sdk after SIGINT: exits 130" "$prc" "130"
has "install-cs pack_sdk after SIGINT: prints clean interrupt message" "$p_err_full" "install-cs: interrupted"
lacks "install-cs pack_sdk after SIGINT: does not warn packing the toolkit SDK failed" \
  "$p_err_full" "packing the toolkit SDK failed"
lacks "install-cs pack_sdk after SIGINT: does not dump wait line from pack-sdk.log" \
  "$p_err_after" "heavy: waiting for the box-wide lock"
check "install-cs pack_sdk after SIGINT: publish lock cleaned up" \
  "$([ -e "$P_STATE/bin/cs/.lock" ] && echo present || echo absent)" "absent"
check "install-cs pack_sdk after SIGINT: sdk-tree cleaned up" \
  "$(find "$P_STATE/cache/install-cs" -maxdepth 1 -name 'sdk-tree.*' 2>/dev/null | wc -l | tr -d ' ')" "0"
check "install-cs pack_sdk after SIGINT: dotnet pack never ran" "$(wc -l < "$P_LOG" | tr -d ' ')" "0"

rm -rf "$P_LOCKS/heavy-job.lock"
kill -TERM "$p_holder" 2>/dev/null || true
wait "$p_holder" 2>/dev/null || true

# =============================================================================
# Case 6: Static guard over tracked scripts/*.sh (excluding scripts/heavy.sh)
# Any script that invokes heavy with stdout+stderr redirected to a log file
# (> / >> + 2>&1, or &>) MUST set AW_HEAVY_STATUS_FD.
# =============================================================================
scan_heavy_wrappers() {
  awk '
    function check_line(file, lno, line,    v, invokes, log_redir, tmp) {
      if (line ~ /^[[:space:]]*#/ || line ~ /^[[:space:]]*$/) return
      # Track wrapper array/variable assignments that capture heavy (e.g. pre=("$heavy" ...), run=("$HEAVY" ...)).
      if (line ~ /(bin-r1b\/heavy|\$heavy|\$\{heavy|\$HEAVY|\$\{HEAVY)/) {
        tmp = line
        while (match(tmp, /[A-Za-z_][A-Za-z0-9_]*\+?=/) > 0) {
          v = substr(tmp, RSTART, RLENGTH)
          sub(/\+?=$/, "", v)
          if (v != "AW_HEAVY" && v != "AW_HEAVY_STATUS_FD") vars[v] = 1
          tmp = substr(tmp, RSTART + RLENGTH)
        }
      }
      invokes = 0
      if (line ~ /(bin-r1b\/heavy|\$heavy|\$\{heavy|\$HEAVY|\$\{HEAVY)/ && line !~ /^[[:space:]]*(local[[:space:]]+)?[A-Za-z_][A-Za-z0-9_]*\+?=/ && line !~ /&&[[:space:]]*[A-Za-z_][A-Za-z0-9_]*\+?=\(/) {
        invokes = 1
      }
      if (!invokes) {
        for (v in vars) {
          if (index(line, "$" v) > 0 || index(line, "${" v) > 0) {
            if (line !~ ("^[[:space:]]*(local[[:space:]]+)?" v "\\+?=")) {
              invokes = 1
              break
            }
          }
        }
      }
      if (!invokes) return

      # Does the line redirect stdout+stderr to a non-/dev/null log file?
      log_redir = 0
      if ((line ~ />>?[[:space:]]*[^[:space:]&]/ && line !~ />>?[[:space:]]*\/dev\/null/ && line ~ /2>&1/) ||
          (line ~ /&>[[:space:]]*[^[:space:]]/ && line !~ /&>[[:space:]]*\/dev\/null/)) {
        log_redir = 1
      }
      if (log_redir && line !~ /AW_HEAVY_STATUS_FD=/) {
        printf "%s:%d: logged heavy invocation missing AW_HEAVY_STATUS_FD\n", file, lno
        bad = 1
      }
    }
    FNR == 1 {
      if (buf != "") check_line(prev_file, buf_line, buf)
      delete vars
      buf = ""; buf_line = 0; prev_file = FILENAME
    }
    {
      raw = $0
      if (buf == "") buf_line = FNR
      if (raw ~ /\\$/) {
        sub(/\\$/, "", raw)
        buf = buf raw " "
      } else {
        buf = buf raw
        check_line(FILENAME, buf_line, buf)
        buf = ""; buf_line = 0
      }
    }
    END {
      if (buf != "") check_line(prev_file, buf_line, buf)
      exit bad ? 1 : 0
    }
  ' "$@"
}

# Verify the guard rejects planted bad wrappers (both direct and via runner array) and accepts a fixed one.
PLANT_DIR="$WORK/planted"
mkdir -p "$PLANT_DIR"
cat > "$PLANT_DIR/bad-direct.sh" <<'EOF'
#!/usr/bin/env bash
heavy="$AW_STATE_DIR/bin-r1b/heavy"
"$heavy" --expensive dotnet build > "$log" 2>&1
EOF
cat > "$PLANT_DIR/bad-array.sh" <<'EOF'
#!/usr/bin/env bash
heavy="$AW_STATE_DIR/bin-r1b/heavy"
pre=("$heavy" --expensive)
(cd "$tree" && "${pre[@]}" dotnet publish) >> "$log" 2>&1
EOF
cat > "$PLANT_DIR/good-array.sh" <<'EOF'
#!/usr/bin/env bash
heavy="$AW_STATE_DIR/bin-r1b/heavy"
pre=("$heavy" --expensive)
(cd "$tree" && AW_HEAVY_STATUS_FD=3 "${pre[@]}" dotnet publish) 3>&2 >> "$log" 2>&1
EOF

bad1_out="$(scan_heavy_wrappers "$PLANT_DIR/bad-direct.sh")"; bad1_rc=$?
check "static guard: rejects planted direct logged heavy wrapper without AW_HEAVY_STATUS_FD" "$bad1_rc" "1"
has "static guard: reports line for bad-direct.sh" "$bad1_out" "bad-direct.sh:3:"

bad2_out="$(scan_heavy_wrappers "$PLANT_DIR/bad-array.sh")"; bad2_rc=$?
check "static guard: rejects planted array logged heavy wrapper without AW_HEAVY_STATUS_FD" "$bad2_rc" "1"
has "static guard: reports line for bad-array.sh" "$bad2_out" "bad-array.sh:4:"

good_out="$(scan_heavy_wrappers "$PLANT_DIR/good-array.sh")"; good_rc=$?
check "static guard: accepts logged heavy wrapper with AW_HEAVY_STATUS_FD" "$good_rc" "0"

# Scan every tracked top-level scripts/*.sh in the real repo (excluding scripts/heavy.sh).
tracked_scripts=()
while IFS= read -r rel; do
  [ -n "$rel" ] || continue
  [ "$rel" = "scripts/heavy.sh" ] && continue
  [ -f "$ROOT/$rel" ] || continue
  tracked_scripts+=("$ROOT/$rel")
done <<EOF
$(git -C "$ROOT" ls-files 'scripts/*.sh' | grep -v '^scripts/[^/]*/')
EOF
check "static guard: found tracked scripts/*.sh to scan" \
  "$([ "${#tracked_scripts[@]}" -gt 0 ] && echo yes || echo no)" "yes"
real_out="$(scan_heavy_wrappers "${tracked_scripts[@]}")"; real_rc=$?
check "static guard: real tree scripts/*.sh passes" "$real_rc" "0"
if [ "$real_rc" != 0 ]; then
  echo "  findings: $real_out"
fi

if [ "$fail" = 0 ]; then
  echo "all heavy-wrappers-sigint tests passed"
else
  echo "heavy-wrappers-sigint tests FAILED"
  exit 1
fi
