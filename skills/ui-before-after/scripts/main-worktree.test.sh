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

# A stub sindri for a profiled repo: `repo status` exits 0, and `worktree create proof-main --json` answers as Sindri does.
#   - a tree it has a record of: the same tree again, whatever its HEAD; SND-AUTH-002 when another owner made it
#   - a folder it has no record of: adopted only on the branch proof-main at origin/main, else SND-WT-002 (a detached tree)
#   - no folder: it makes the tree on the branch proof-main at origin/main and records the owner
# STUB_OWNER is the caller (default session:a), STUB_ROOT Sindri's worktree root (default <root>/sindri-wt, another
# folder than the skills' root, as with a profile's worktrees.root). STUB_REFUSE=1 makes the create fail. Every call is
# appended to <root>/sindri.calls.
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
    wt="\${STUB_ROOT:-$root/sindri-wt}/\$3"
    record="$root/sindri.record"
    owner="\${STUB_OWNER:-session:a}"
    if [ -d "\$wt" ] && [ -f "\$record" ]; then
      [ "\$(cat "\$record")" = "\$owner" ] || { echo "SND-AUTH-002 wt_0123456789ab was made by \$(cat "\$record")" >&2; exit 2; }
    elif [ -d "\$wt" ]; then
      [ "\$(git -C "\$wt" symbolic-ref -q --short HEAD)" = "\$3" ] && [ "\$(git -C "\$wt" rev-parse HEAD)" = "\$(git -C "\$wt" rev-parse origin/main)" ] ||
        { echo "SND-WT-002 \$wt is already a worktree of a detached HEAD, not of \$3" >&2; exit 2; }
      echo "\$owner" >"\$record"
    else
      git -C "\$PWD" worktree add -q -b "\$3" "\$wt" origin/main || exit 2
      echo "\$owner" >"\$record"
    fi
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
  PATH="$bin:$PATH" AW_SINDRI_DISABLE=0 AW_WORKTREE_ROOT="${SKILL_ROOT:-$(dirname "$1")/wt}" UI_BEFORE_AFTER_STATE_DIR="$STATE" bash "$SCRIPT" "$1" "${2:-a}"
}

# Whether git lists <path> as a locked worktree of <repo>. Each step's output is captured first: a quiet grep at the end
# of a pipe closes it early, and the writer then fails (#5309).
is_locked() {
  local listed entry
  listed="$(git -C "$1" worktree list --porcelain)"
  entry="$(grep -A4 "worktree $(cd "$2" && pwd -P)" <<<"$listed")"
  grep -q "^locked" <<<"$entry"
}

take_lease() {
  UI_BEFORE_AFTER_STATE_DIR="$STATE" bash "$LEASE" take "$1"
}

make_repo() {
  local root origin repo
  root=$(mktemp -d) || { kill $$; exit 1; }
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
  upstream=$(mktemp -d) || exit 1
  upstream=$upstream/clone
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
  is_locked "$repo" "$path" || fail "create: worktree is not locked"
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
  upstream=$(mktemp -d) || exit 1
  upstream=$upstream/clone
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
  is_locked "$repo" "$path" || fail "profiled create: worktree is not locked"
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

test_profiled_repo_keeps_using_the_detached_proof_main_an_older_version_left() {
  local repo root path out try
  repo=$(make_repo)
  root="$(dirname "$repo")"
  path="$root/wt/proof-main"
  run_script "$repo" >/dev/null 2>&1
  push_commit "$repo"
  for try in first second; do
    out=$(STUB_ROOT="$root/wt" run_profiled "$repo" 2>"$root/err") || fail "old tree, $try run: exited non-zero: $(cat "$root/err")"
    [ "$out" = "$path" ] || fail "old tree, $try run: should print the path, printed: $out"
  done
  [ "$(git -C "$path" log -1 --format=%s)" = "second" ] || fail "old tree: not refreshed to the new origin/main"
  ! grep -q "^worktree create" "$root/sindri.calls" 2>/dev/null || fail "old tree: Sindri was asked for a tree git already lists"
}

test_profiled_repo_finds_the_listed_tree_through_a_linked_root() {
  local repo root out
  repo=$(make_repo)
  root="$(dirname "$repo")"
  run_script "$repo" >/dev/null 2>&1
  ln -s "$root/wt" "$root/wt-link"
  out=$(SKILL_ROOT="$root/wt-link" STUB_ROOT="$root/wt" run_profiled "$repo" 2>"$root/err") || fail "linked root: exited non-zero: $(cat "$root/err")"
  [ "$out" = "$root/wt-link/proof-main" ] || fail "linked root: printed: $out"
}

test_profiled_repo_shares_proof_main_with_another_session() {
  local repo root out where
  for where in wt sindri-wt; do # Sindri's root is the skills' root, then another folder
    repo=$(make_repo)
    root="$(dirname "$repo")"
    STUB_OWNER=session:a STUB_ROOT="$root/$where" run_profiled "$repo" a >/dev/null 2>&1 || fail "shared tree in $where: the first session failed"
    push_commit "$repo"
    out=$(STUB_OWNER=session:b STUB_ROOT="$root/$where" run_profiled "$repo" a 2>"$root/err") || fail "shared tree in $where: the second session failed: $(cat "$root/err")"
    [ "$(cd "$out" 2>/dev/null && pwd -P)" = "$(cd "$root/$where/proof-main" && pwd -P)" ] || fail "shared tree in $where: printed: $out"
    [ "$(git -C "$root/$where/proof-main" log -1 --format=%s)" = "second" ] || fail "shared tree in $where: not refreshed"
  done
}

test_never_discards_uncommitted_work_in_a_tree_it_did_not_lock() {
  local repo root path out
  repo=$(make_repo)
  root="$(dirname "$repo")"
  path="$root/wt/proof-main"
  echo one >"$repo/app.txt"
  git -C "$repo" add app.txt
  git -C "$repo" commit -q -m "app"
  git -C "$repo" push -q origin main
  git -C "$repo" worktree add -q -b proof-main "$path" origin/main
  echo "by hand" >"$path/app.txt"
  out=$(run_script "$repo" 2>&1) && fail "uncommitted work: should exit non-zero"
  [ "$(cat "$path/app.txt")" = "by hand" ] || fail "uncommitted work: it was discarded"
  [[ "$out" == *"uncommitted work"*"$path"* ]] || fail "uncommitted work: the message doesn't name the tree: $out"
  [ ! -e "$root/state/proof-main.leases/a" ] && [ ! -e "$root/state/proof-main.leases.lock" ] || fail "uncommitted work: the lease or its lock was left behind"
  git -C "$path" commit -q -am "by hand"
  run_script "$repo" >/dev/null 2>&1 || fail "uncommitted work: a clean tree should be used"
  [ "$(git -C "$repo" log -1 --format=%s proof-main)" = "by hand" ] || fail "uncommitted work: the branch lost its commit"
}

test_creates_a_locked_worktree_at_origin_main
test_profiled_repo_keeps_using_the_detached_proof_main_an_older_version_left
test_profiled_repo_finds_the_listed_tree_through_a_linked_root
test_profiled_repo_shares_proof_main_with_another_session
test_never_discards_uncommitted_work_in_a_tree_it_did_not_lock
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
  echo "14 passed"
else
  echo "$FAILURES failed"
  exit 1
fi
