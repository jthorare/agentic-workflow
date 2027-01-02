#!/usr/bin/env bash
# What only the published NativeAOT 'sindri' can get wrong, without a running control plane (run.sh calls this; its own journeys
# cover the calls to a running one): the usage text, the not-running answer, the secret scan in all four modes, a verb handed to
# 'sindri-server', the answer when that program is missing, and the start times.
# Usage: cli-checks.sh <published sindri> <work dir>.  Exit 0 when every check passed, 1 with one line per failed check.
set -euo pipefail
bin="$1"; work="$2/cli"
mkdir -p "$work/home/.local/bin" "$work/state"
fail=0
g() { git -C "$repo" -c core.hooksPath=/dev/null -c user.name=smoke -c user.email=smoke@localhost -c commit.gpgsign=false "$@"; }
# expect <exit code> <text in the output> <name> <command...>: runs the command in the repo, with a home and state dir of its own
expect() {
  local want="$1" text="$2" name="$3" out rc=0; shift 3
  out="$(cd "$repo" && HOME="$work/home" AW_STATE_DIR="$work/state" AW_SINDRI_HOME="$work/state/sindri-app" "$@" 2>&1)" || rc=$?
  if [ "$rc" = "$want" ] && [[ "$out" == *"$text"* ]]; then return 0; fi
  echo "aot-sindri-smoke: $name: expected exit $want with '$text', got exit $rc: $out" >&2
  fail=1
}
repo="$work/repo"; mkdir -p "$repo"; git -C "$repo" init -q -b main
echo clean > "$repo/a.txt"; g add a.txt; g commit -q -m base
secret="gh""p_$(printf 'a1B2%.0s' 1 2 3 4 5 6 7 8 9)"   # put together here, so this file holds no token-shaped text

expect 0 "usage:" "help" "$bin" --help
expect 1 "SND-API-001" "status with nothing running" "$bin" status
printf 'token %s\n' "$secret" > "$work/in.txt"
expect 0 "token " "scrub of standard input" bash -c '"$0" scrub < "$1"' "$bin" "$work/in.txt"
if "$bin" scrub < "$work/in.txt" | grep -qF "$secret"; then echo "aot-sindri-smoke: scrub printed the token" >&2; fail=1; fi
expect 0 "" "scrub --staged, nothing staged" "$bin" scrub --staged
echo "$secret" > "$repo/b.txt"; g add b.txt
expect 1 "SND-SCRUB-002" "scrub --staged with a token" "$bin" scrub --staged
g commit -q -m token
expect 1 "SND-SCRUB-007" "scrub --pushed with a token" "$bin" scrub --pushed "$(git -C "$repo" rev-parse HEAD)"
expect 2 "SND-SCRUB-008" "scrub --pushed of an unknown commit" "$bin" scrub --pushed "$(printf 'f%.0s' {1..40})"
echo "#!/bin/sh" > "$repo/.git/hooks/pre-commit"
expect 2 "SND-SCRUB-003" "scrub --install-pre-commit over someone else's hook" "$bin" scrub --install-pre-commit
rm "$repo/.git/hooks/pre-commit"
expect 0 "" "scrub --install-pre-commit" "$bin" scrub --install-pre-commit
grep -qF "$bin" "$repo/.git/hooks/pre-commit" || { echo "aot-sindri-smoke: the installed hook doesn't name $bin" >&2; fail=1; }
expect 0 "register" "a verb that runs in sindri-server" "$bin" mcp register --help
mkdir -p "$work/alone"; cp "$bin" "$work/alone/sindri"
expect 2 "SND-CLI-004" "the server is missing" "$work/alone/sindri" --headless

# Median wall times of 21 runs. The scan runs git twice (where MERGE_HEAD is, then the diff), so its own time is what it takes beyond those two.
g reset -q --hard HEAD~1; echo more >> "$repo/a.txt"; g add a.txt
times="$(cd "$repo" && HOME="$work/home" AW_STATE_DIR="$work/state" AW_SINDRI_HOME="$work/state/sindri-app" python3 -I - "$bin" <<'PY'
import statistics, subprocess, sys, time
def median(*command):
    runs = []
    for _ in range(21):
        start = time.perf_counter()
        subprocess.run(command, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, check=False)
        runs.append((time.perf_counter() - start) * 1000)
    return statistics.median(runs)
sindri = sys.argv[1]
git = median("git", "rev-parse", "--git-path", "MERGE_HEAD") + median("git", "diff", "--cached")
print(f"{median(sindri, '--help'):.0f} {median(sindri, 'status'):.0f} {median(sindri, 'scrub', '--staged') - git:.0f}")
PY
)"
read -r help status scrub <<< "$times"
echo "aot-sindri-smoke: start times (median of 21): help $help ms, status $status ms, scrub --staged $scrub ms beyond git" >&2
# The targets on an idle computer: 50 ms for a call, 15 ms for the scan. The limits here are far above them, because a shared runner is
# loaded: they fail only when the native start is lost (the framework-dependent build took over 300 ms).
if [ "$help" -gt 200 ] || [ "$status" -gt 200 ] || [ "$scrub" -gt 200 ]; then echo "aot-sindri-smoke: a start is over 200 ms" >&2; fail=1; fi
exit "$fail"
