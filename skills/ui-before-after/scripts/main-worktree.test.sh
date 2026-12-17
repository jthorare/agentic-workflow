#!/usr/bin/env bash
# Tests for main-worktree.sh against a throwaway repo with its own "origin": the git path of a repo that is not
# Sindri-profiled (AW_SINDRI_DISABLE=1, so a sindri on this box is never asked), and the Sindri path with a stub
# `sindri` that makes the tracked tree (#5154).
set -u

# Temp-dir cleanup (#3262): every mktemp this suite makes is recorded and removed when it exits.
__aw_tmp_reg="$(command mktemp)"
mktemp() { local p; p="$(command mktemp "$@")" || return; printf '%s\n' "$p" >>"$__aw_tmp_reg"; printf '%s\n' "$p"; }
__aw_tmp_clean() { local rc=$? p; while IFS= read -r p; do [ -z "$p" ] || { chmod -R u+rwX "$p" 2>/dev/null || true; rm -rf "$p" || true; }; done <"$__aw_tmp_reg"; rm -f "$__aw_tmp_reg"; exit "$rc"; }
trap __aw_tmp_clean EXIT

SCRIPT="$(cd "$(dirname "$0")" && pwd)/main-worktree.sh"
LEASE="$(dirname "$SCRIPT")/lease.sh"
FAILURES=0

fail() {
  echo "FAIL: $1"
  FAILURES=$((FAILURES + 1))
}

run_script() {
  STATE="$(dirname "$1")/state"
  AW_SINDRI_DISABLE=1 AW_WORKTREE_ROOT="$(dirname "$1")/wt" UI_BEFORE_AFTER_STATE_DIR="$STATE" bash "$SCRIPT" "$1" "${2:-a}"
}

# A stub sindri for a profiled repo: `repo status` exits 0, and `worktree create proof-main --json` makes (or finds
# again) <root>/sindri-wt/proof-main on the branch proof-main at origin/main, the way Sindri does, and prints its JSON.
# STUB_REFUSE=1 makes the create fail. Every call is appended to <root>/sindri.calls.
# The stub's own add stands in for Sindri's; main-worktree.sh takes its path from sindri-worktree.sh, or from
# skills/_shared/worktree-path.sh in a repo that is not profiled.
make_stub_sindri() {
  local root bin
  root="$(dirname "$1")"
  bin="$root/bin"
  mkdir -p "$bin"
  cat >"$bin/sindri" <<STUB
#!/usr/bin/env bash
printf '%s\n' "\$*" >>"$root/sindri.calls"
case "\$1 \$2" in
  "repo status") exit 0 ;;
  "worktree create")
    [ "\${STUB_REFUSE:-0}" = 1 ] && { echo "SND-WT-005: the worktree quota is used up" >&2; exit 2; }
    wt="$root/sindri-wt/\$3"
    [ -d "\$wt" ] || git -C "\$PWD" worktree add -q -b "\$3" "\$wt" origin/main || exit 2
    printf '{"worktreeId":"wt_0123456789ab","path":"%s","branch":"%s","tracked":true}\n' "\$wt" "\$3"
    ;;
esac
STUB
  chmod +x "$bin/sindri"
  echo "$bin"
}

run_profiled() {
  local bin
  bin="$(make_stub_sindri "$1")"
  STATE="$(dirname "$1")/state"
  PATH="$bin:$PATH" AW_SINDRI_DISABLE=0 AW_WORKTREE_ROOT="$(dirname "$1")/wt" UI_BEFORE_AFTER_STATE_DIR="$STATE" bash "$SCRIPT" "$1" "${2:-a}"
}

take_lease() {
  UI_BEFORE_AFTER_STATE_DIR="$STATE" bash "$LEASE" take "$1"
}

make_repo() {
  local root origin repo
  root=$(mktemp -d)
  origin="$root/origin.git"
  repo="$root/repo"
  git init -q --bare -b main "$origin"
  git init -q -b main "$repo"
  git -C "$repo" commit -q --allow-empty -m first
  git -C "$repo" remote add origin "$origin"
  git -C "$repo" push -q origin main
  echo "$repo"
}

push_commit() {
  local upstream
  upstream=$(mktemp -d)/clone
  git clone -q "$(git -C "$1" remote get-url origin)" "$upstream"
  git -C "$upstream" commit -q --allow-empty -m second
  git -C "$upstream" push -q origin main
}

test_creates_a_locked_worktree_at_origin_main() {
  local repo path out
  repo=$(make_repo)
  path="$(dirname "$repo")/wt/proof-main"
  out=$(run_script "$repo" 2>/dev/null) || fail "create: exited non-zero: $out"
  [ "$(git -C "$path" rev-parse HEAD)" = "$(git -C "$repo" rev-parse origin/main)" ] || fail "create: not at origin/main"
  git -C "$repo" worktree list --porcelain | grep -A4 "worktree $(cd "$path" && pwd -P)" | grep -q "^locked" || fail "create: worktree is not locked"
  [ "$out" = "$path" ] || fail "create: should print the worktree path, printed: $out"
}

test_refreshes_an_existing_worktree_to_the_new_origin_main() {
  local repo path
  repo=$(make_repo)
  path="$(dirname "$repo")/wt/proof-main"
  run_script "$repo" >/dev/null 2>&1
  push_commit "$repo"
  run_script "$repo" >/dev/null 2>&1 || fail "refresh: exited non-zero"
  [ "$(git -C "$path" log -1 --format=%s)" = "second" ] || fail "refresh: still at the old main"
}

test_recreates_a_worktree_whose_folder_was_deleted() {
  local repo path
  repo=$(make_repo)
  path="$(dirname "$repo")/wt/proof-main"
  run_script "$repo" >/dev/null 2>&1
  git -C "$repo" worktree unlock "$path"
  rm -rf "$path"
  run_script "$repo" >/dev/null 2>&1 || fail "recreate: exited non-zero"
  [ -d "$path" ] || fail "recreate: folder still missing"
}

test_keeps_the_build_while_another_run_holds_a_lease() {
  local repo path out
  repo=$(make_repo)
  path="$(dirname "$repo")/wt/proof-main"
  run_script "$repo" a >/dev/null 2>&1
  take_lease b
  push_commit "$repo"
  out=$(run_script "$repo" a 2>&1 >/dev/null) || fail "shared: exited non-zero: $out"
  [ "$(git -C "$path" log -1 --format=%s)" = "first" ] || fail "shared: moved under another run"
  [[ "$out" == *"kept at"*"1 other"* ]] || fail "shared: no kept line: $out"
}

test_refreshes_when_the_only_other_lease_expired() {
  local repo path out
  repo=$(make_repo)
  path="$(dirname "$repo")/wt/proof-main"
  run_script "$repo" a >/dev/null 2>&1
  take_lease b
  echo 1 >"$STATE/proof-main.leases/b"
  push_commit "$repo"
  out=$(run_script "$repo" a 2>&1 >/dev/null) || fail "expired: exited non-zero: $out"
  [ "$(git -C "$path" log -1 --format=%s)" = "second" ] || fail "expired: not refreshed"
  [[ "$out" == *"refreshed"* ]] || fail "expired: no refreshed line: $out"
}

test_refreshes_over_a_lockfile_the_install_rewrote() {
  local repo path upstream
  repo=$(make_repo)
  path="$(dirname "$repo")/wt/proof-main"
  upstream=$(mktemp -d)/clone
  git clone -q "$(git -C "$repo" remote get-url origin)" "$upstream"
  echo one >"$upstream/bun.lock"
  git -C "$upstream" add bun.lock
  git -C "$upstream" commit -q -m lockfile
  git -C "$upstream" push -q origin main
  run_script "$repo" >/dev/null 2>&1
  # `scripts/worktree.sh prepare` runs a plain `bun install`, which can rewrite the lockfile.
  echo rewritten >"$path/bun.lock"
  echo two >"$upstream/bun.lock"
  git -C "$upstream" commit -q -am "lockfile two"
  git -C "$upstream" push -q origin main
  run_script "$repo" >/dev/null 2>&1 || fail "rewritten lockfile: exited non-zero"
  [ "$(git -C "$path" log -1 --format=%s)" = "lockfile two" ] || fail "rewritten lockfile: still at the old main"
  [ -z "$(git -C "$path" status --porcelain)" ] || fail "rewritten lockfile: worktree not clean"
}

test_takes_the_lease_for_the_run() {
  local repo
  repo=$(make_repo)
  run_script "$repo" a >/dev/null 2>&1
  [ -f "$STATE/proof-main.leases/a" ] || fail "lease: not taken"
}

test_profiled_repo_gets_proof_main_from_sindri_and_never_runs_git_worktree_add_itself() {
  local repo root path out
  repo=$(make_repo)
  root="$(dirname "$repo")"
  path="$root/sindri-wt/proof-main"
  out=$(run_profiled "$repo" 2>/dev/null) || fail "profiled create: exited non-zero: $out"
  [ "$out" = "$path" ] || fail "profiled create: should print sindri's path, printed: $out"
  grep -qx "worktree create proof-main --json" "$root/sindri.calls" || fail "profiled create: sindri worktree create was not asked: $(cat "$root/sindri.calls" 2>/dev/null)"
  [ ! -e "$root/wt/proof-main" ] || fail "profiled create: the script added its own tree beside sindri's"
  [ "$(git -C "$path" rev-parse HEAD)" = "$(git -C "$repo" rev-parse origin/main)" ] || fail "profiled create: not at origin/main"
  git -C "$repo" worktree list --porcelain | grep -A4 "worktree $(cd "$path" && pwd -P)" | grep -q "^locked" || fail "profiled create: worktree is not locked"
}

test_profiled_repo_refreshes_the_sindri_tree_to_the_new_origin_main() {
  local repo root path
  repo=$(make_repo)
  root="$(dirname "$repo")"
  path="$root/sindri-wt/proof-main"
  run_profiled "$repo" >/dev/null 2>&1
  push_commit "$repo"
  run_profiled "$repo" >/dev/null 2>&1 || fail "profiled refresh: exited non-zero"
  [ "$(git -C "$path" log -1 --format=%s)" = "second" ] || fail "profiled refresh: still at the old main"
  [ "$(grep -cx "worktree create proof-main --json" "$root/sindri.calls")" = 2 ] || fail "profiled refresh: sindri should be asked on each run"
}

test_profiled_repo_stops_when_sindri_refuses_and_adds_no_tree() {
  local repo root out
  repo=$(make_repo)
  root="$(dirname "$repo")"
  out=$(STUB_REFUSE=1 run_profiled "$repo" 2>&1) && fail "profiled refusal: should exit non-zero"
  [[ "$out" == *"SND-WT-005"* ]] || fail "profiled refusal: sindri's message is not shown: $out"
  [ ! -e "$root/wt/proof-main" ] && [ ! -e "$root/sindri-wt/proof-main" ] || fail "profiled refusal: a tree was added anyway"
  [ "$(git -C "$repo" worktree list --porcelain | grep -c '^worktree ')" = 1 ] || fail "profiled refusal: git lists a new worktree"
}

test_creates_a_locked_worktree_at_origin_main
test_profiled_repo_gets_proof_main_from_sindri_and_never_runs_git_worktree_add_itself
test_profiled_repo_refreshes_the_sindri_tree_to_the_new_origin_main
test_profiled_repo_stops_when_sindri_refuses_and_adds_no_tree
test_refreshes_an_existing_worktree_to_the_new_origin_main
test_recreates_a_worktree_whose_folder_was_deleted
test_keeps_the_build_while_another_run_holds_a_lease
test_refreshes_when_the_only_other_lease_expired
test_refreshes_over_a_lockfile_the_install_rewrote
test_takes_the_lease_for_the_run

if [ "$FAILURES" -eq 0 ]; then
  echo "10 passed"
else
  echo "$FAILURES failed"
  exit 1
fi
