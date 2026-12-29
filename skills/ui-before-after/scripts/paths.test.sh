#!/usr/bin/env bash
# Tests for lib/paths.sh: defaults come from the checkout, never from a fixed repo or home folder; bash and zsh agree.
set -u

# Temp-dir cleanup (#3262): every mktemp this suite makes is recorded and removed when it exits.
__aw_tmp_reg="$(command mktemp)"
mktemp() { local p; p="$(command mktemp "$@")" || return; printf '%s\n' "$p" >>"$__aw_tmp_reg"; printf '%s\n' "$p"; }
__aw_tmp_clean() { local rc=$? p; while IFS= read -r p; do [ -z "$p" ] || { chmod -R u+rwX "$p" 2>/dev/null || true; rm -rf "$p" || true; }; done <"$__aw_tmp_reg"; rm -f "$__aw_tmp_reg"; exit "$rc"; }
trap __aw_tmp_clean EXIT

HERE="$(cd "$(dirname "$0")" && pwd)"
PATHS="$HERE/lib/paths.sh"
FAILURES=0
fail() { echo "FAIL: $1"; FAILURES=$((FAILURES + 1)); }

# A checkout named by its remote: acme/widgets -> slug acme-widgets.
make_checkout() {
  local dir
  dir=$(mktemp -d) || { kill $$; exit 1; }
  git -C "$dir" init -q
  git -C "$dir" remote add origin https://github.com/acme/widgets.git
  echo "$dir"
}

run_in() { # run_in <shell> <dir> <function>
  (cd "$2" && env -u WEB_APP_ROOT -u UI_BEFORE_AFTER_OUT_ROOT -u UI_BEFORE_AFTER_STATE_DIR -u AW_RESULT_SKILL -u AW_DIR \
    AW_STATE_DIR="$STATE" "$1" -c ". '$PATHS'; $3")
}

test_defaults_follow_the_checkout_slug_in_bash_and_zsh() {
  local dir sh got want
  dir=$(make_checkout)
  STATE=$(mktemp -d) || exit 1
  want="$STATE/acme-widgets/ui-before-after"
  for sh in bash zsh; do
    command -v "$sh" >/dev/null 2>&1 || continue
    got=$(run_in "$sh" "$dir" ui_ba_out_root) || fail "$sh: ui_ba_out_root failed"
    [ "$got" = "$want" ] || fail "$sh: out root '$got', want '$want'"
    got=$(run_in "$sh" "$dir" ui_ba_state_dir)
    [ "$got" = "$want/.stacks" ] || fail "$sh: state dir '$got', want '$want/.stacks'"
    got=$(run_in "$sh" "$dir" ui_ba_web_app_root)
    [ "$(cd "$got" && pwd -P)" = "$(cd "$dir" && pwd -P)" ] || fail "$sh: web-app root '$got', want the checkout '$dir'"
  done
}

test_env_overrides_win() {
  local dir got
  dir=$(make_checkout)
  STATE=$(mktemp -d) || exit 1
  got=$(cd "$dir" && UI_BEFORE_AFTER_OUT_ROOT=/x/out UI_BEFORE_AFTER_STATE_DIR=/x/state WEB_APP_ROOT=/x/app AW_STATE_DIR="$STATE" \
    bash -c ". '$PATHS'; ui_ba_out_root; ui_ba_state_dir; ui_ba_web_app_root" | tr '\n' ' ')
  [ "$got" = "/x/out /x/state /x/app " ] || fail "env overrides: got '$got'"
}

test_no_script_names_a_fixed_repo_or_checkout_path() {
  local hits
  hits=$(grep -n "vitalizecare\|work/web-app" "$HERE"/*.sh "$HERE"/*.mjs "$HERE"/lib/*.sh "$HERE"/lib/*.mjs 2>/dev/null | grep -v "paths.test.sh" || true)
  [ -z "$hits" ] || fail "fixed repo or path in scripts: $hits"
}

test_defaults_follow_the_checkout_slug_in_bash_and_zsh
test_env_overrides_win
test_no_script_names_a_fixed_repo_or_checkout_path

if [ "$FAILURES" -eq 0 ]; then
  echo "3 passed"
else
  echo "$FAILURES failed"
  exit 1
fi
