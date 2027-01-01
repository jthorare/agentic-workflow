#!/usr/bin/env bash
# The Sindri host smoke's normalizer (src/Sindri/aot-smoke/normalize.sh): a captured transcript normalizes to what
# expected.txt pins, whether or not the heartbeat has ticked before 'sindri status' runs.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
N="$ROOT/src/Sindri/aot-smoke/normalize.sh"
fail=0
check() { # name input expected
  local got; got="$(printf '%s\n' "$2" | bash "$N" /tmp/smoke-work /tmp/smoke-root)"
  if [ "$got" = "$3" ]; then echo "ok - $1"; else echo "not ok - $1"; printf '  expected: %s\n  got:      %s\n' "$3" "$got"; fail=1; fi
}
check "status before the first heartbeat" "  services  heartbeat every 5s" "  services  heartbeat every 5s"
check "status after the first heartbeat (the (last …) suffix is dropped)" "  services  heartbeat every 5s (last 12:34:56Z)" "  services  heartbeat every 5s"
check "a (last …) suffix in the middle of the services line is dropped" "  services  heartbeat every 5s · setup every 1m (last 12:34:56Z) · todo-note every 24h" "  services  heartbeat every 5s · setup every 1m · todo-note every 24h"
check "two (last …) suffixes on the services line are both dropped" "  services  heartbeat every 5s (last 12:34:56Z) · setup every 1m (last 12:35:01Z) · todo-note every 24h" "  services  heartbeat every 5s · setup every 1m · todo-note every 24h"
check "the home path is WORK" "  profile   /tmp/smoke-work/home/profile/profile.yaml (approved, hash 90f90d)" "  profile   WORK/home/profile/profile.yaml (approved, hash HASH6)"
check "the pid is a fixed word" "  lease     held by pid 4242, epoch 1" "  lease     held by pid PID, epoch 1"
check "the port is a fixed word" "  api       127.0.0.1:60237" "  api       127.0.0.1:PORT"
check "doctor's claude-code line is dropped" "$(printf 'ok    claude-code re-probed: the markers are set, version 2.1.296\nwarn  cursor-agent pending: owner probe')" "warn  cursor-agent pending: owner probe"
check "doctor's launcher line is dropped (this box's viewer, config path and probe facts)" "$(printf 'ok    launcher          viewer print from /home/x/launcher.json; probed 3 min ago; 0 request(s) past their deadline; last failure none\nwarn  cursor-agent pending: owner probe')" "warn  cursor-agent pending: owner probe"
check "doctor's launcher:agents line is dropped (this box's CLI paths)" "$(printf 'warn  launcher:agents  claude-code (builtin): /usr/bin/claude; codex (builtin): not on the login PATH\nwarn  cursor-agent pending: owner probe')" "warn  cursor-agent pending: owner probe"
check "doctor's code-index:ollama line is dropped (a live probe of this box's Ollama and model)" "$(printf 'warn  code-index:ollama embeddings unavailable (SND-CODEIDX-009): the embedding model is not installed\nok    code-index:lock   context/code-index.lock parses and matches the pins this build carries')" "ok    code-index:lock   context/code-index.lock parses and matches the pins this build carries"
check "doctor's setup:banners row is dropped (macOS only: whether this box has terminal-notifier)" "$(printf 'ok    setup:banners     desktop banners go through /opt/homebrew/bin/terminal-notifier\nwarn  setup:banners     desktop banners are off\nok    model:pick        model choice is off')" "ok    model:pick        model choice is off"
check "doctor's remote:daemon and remote:sleep rows are dropped (macOS only, and this box's power), remote is kept" "$(printf 'warn  remote            remote access is on, but 127.0.0.1:PORT does not answer\nok    remote:sleep      this computer may sleep when idle, because it is on battery\nok    remote:daemon     serve starts when the Sindri app opens, not at login\nwarn  cursor-agent pending: owner probe')" "$(printf 'warn  remote            remote access is on, but 127.0.0.1:PORT does not answer\nwarn  cursor-agent pending: owner probe')"
check "doctor's remote:push row is dropped (it names the scratch home)" "$(printf 'ok    remote:push       off: no Apple key at /tmp/smoke-work/home/apns/key.p8\nwarn  cursor-agent pending: owner probe')" "warn  cursor-agent pending: owner probe"
check "doctor's context:models routes are dropped (this box's agent CLIs)" "$(printf 'ok    context:models    labeling, rerank: claude-code haiku, then codex gpt-6-luna\nok    model:pick        model choice is off')" "ok    model:pick        model choice is off"
check "doctor's context:models not-configured line is kept" "ok    context:models    not configured (no profile is approved)" "ok    context:models    not configured (no profile is approved)"
check "doctor's sandbox row is dropped (whether this box can confine a Step)" "$(printf 'fail  sandbox          The sandbox needs your user session manager, which isn'"'"'t running. Run `loginctl enable-linger $USER`, then press Check again. (fix: loginctl enable-linger $USER)\nwarn  cursor-agent pending: owner probe')" "warn  cursor-agent pending: owner probe"
check "doctor's sandbox:login row is dropped (this box's agent logins)" "$(printf 'fail  sandbox:login    Claude Code (or Codex) isn'"'"'t signed in for Steps. Sign in as yourself, then press Check again.\nok    sandbox          sandbox ready: bubblewrap 0.9.0, 4 checks passed in 180 ms\nwarn  cursor-agent pending: owner probe')" "warn  cursor-agent pending: owner probe"
check "doctor's sandbox:limits, sandbox:hooks and sandbox:inner rows are dropped (this box's memory and settings)" "$(printf 'ok    sandbox:limits   3 sessions × 12 GiB = 36 GiB of 62 GiB\nok    sandbox:hooks    not checked yet\nok    sandbox:inner    off (not needed; Sindri'"'"'s covers it)\nwarn  cursor-agent pending: owner probe')" "warn  cursor-agent pending: owner probe"
check "doctor's launcher:adoption line is kept (it is pinned)" "ok    launcher:adoption no opens in the last 30 days" "ok    launcher:adoption no opens in the last 30 days"
check "this host's name is HOST" "  lease     held by $(hostname -s)/4242 since 2026-10-14T12:00:00Z (epoch 1)" "  lease     held by HOST/PID since TIME (epoch 1)"
check "a full hash is HASH before its 6-digit form" "hash $(printf 'a%.0s' $(seq 64)) (approve profile abcdef)" "hash HASH (approve profile HASH6)"
check "the repo root is ROOT" "## sindri profile validate /tmp/smoke-root/profile/profile.yaml" "## sindri profile validate ROOT/profile/profile.yaml"
check "status's views line keeps its words and drops the numbers" "  views     cursor 7 of 9 (rebuilding: cursor 3 of 9)" "  views     cursor N of M (rebuilding: cursor N of M)"
check "doctor's views line keeps 'head'" "ok    views             cursor 12 of head 12" "ok    views             cursor N of head M"
check "the time at the end of a doctor line is dropped, in ms and in s" "$(printf 'ok    lease             free (never held) [3 ms]\nwarn  ledger            no ledger yet (fix: sindri) [12.3 s]')" "$(printf 'ok    lease             free (never held)\nwarn  ledger            no ledger yet (fix: sindri)')"
check "a line that is not doctor's keeps its brackets" "code-node: [3 ms]" "code-node: [3 ms]"
check "a rebuild's sequence is SEQ" "views rebuild requested (sequence 31)" "views rebuild requested (sequence SEQ)"
check "an item id is ITM-ID, its time and sequence fixed words" "ITM-0000000000000000000000000000000e  Smoke item  new  since 2026-10-15T09:00:01Z" "ITM-ID  Smoke item  new  since TIME"
check "an item add's sequence is SEQ" "ITM-00000000000000000000000000000014 created (sequence 12)" "ITM-ID created (sequence SEQ)"
check "a request and its decision id are REQ-ID and DEC-ID" "REQ-0192a1b2c3d4e5f6a7b8c9d0e1f2a301 filed; DEC-0192a1b2c3d4e5f6a7b8c9d0e1f2a302 waits for a human (sequence 14)" "REQ-ID filed; DEC-ID waits for a human (sequence SEQ)"
check "a decision's command line names DEC-ID" "  sindri decide DEC-0192a1b2c3d4e5f6a7b8c9d0e1f2a302 accept" "  sindri decide DEC-ID accept"
check "a job id is JOB-ID" "job JOB-0123456789abcdef0123456789abcdef started" "job JOB-ID started"
# why (#6388): the scheduler holds these for its first minutes. A fast run lists them before their first slot (next: -), a slow one after it (a time).
for name in code-index-embed code-index-main-move context-concept-scan context-map-refresh context-purge context-sync-gaps context-upkeep index-decisions index-embed index-sync; do
  check "$name's next run reads the same before and after its first scheduled slot" "$(printf '%s  every 1m  last: ok  next: -\n%s  every 1m  last: ok  next: 2026-12-24T12:00:00Z' "$name" "$name")" "$(printf '%s  every 1m  last: ok  next: HELD\n%s  every 1m  last: ok  next: HELD' "$name" "$name")"
done
check "a held service's other next values are kept" "index-sync  every 5m  last: ok  next: paused" "index-sync  every 5m  last: ok  next: paused"
check "a service that is not held keeps its next run" "$(printf 'setup  every 1m  last: ok  next: -\nsetup  every 1m  last: ok  next: 2026-12-24T12:00:00Z')" "$(printf 'setup  every 1m  last: ok  next: -\nsetup  every 1m  last: ok  next: TIME')"
[ "$fail" -eq 0 ] && echo "PASS: sindri-smoke-normalize tests" || { echo "FAIL: sindri-smoke-normalize tests"; exit 1; }
