#!/usr/bin/env bash
# Tests for skills/_shared/ui-surface.sh (issue 4933): the UI-surface gate in front of browser and desktop UI evidence.
# UI paths (components, pages, styles, .axaml, views) give exit 0 and a `ui:` line; backend, migrations, CLI, scripts,
# docs, tests and skills give exit 1 and a `skip:` line; --no-ui-evidence always skips; --base reads a real git diff;
# usage errors exit 2.
set -euo pipefail

REPO="$(cd "$(dirname "$0")/../.." && pwd)"
GATE="$REPO/skills/_shared/ui-surface.sh"
PASS=0
FAIL=0
TMPROOT="$(mktemp -d "${TMPDIR:-/tmp}/ui-surface-test.XXXXXX")"
trap 'rm -rf "$TMPROOT"' EXIT

ok()   { PASS=$((PASS + 1)); echo "  ok   $1"; }
fail() { FAIL=$((FAIL + 1)); echo "  FAIL $1"; }

# verdict <path>...: "<exit> <line 1>" for those paths on stdin.
verdict() { local out rc=0; out="$(printf '%s\n' "$@" | bash "$GATE" -)" || rc=$?; printf '%s %s' "$rc" "${out%%$'\n'*}"; }
expect_ui()   { local v; v="$(verdict "$1")"; case "$v" in "0 ui: "*) ok "ui: $1" ;; *) fail "want ui for $1, got '$v'" ;; esac; }
expect_skip() { local v; v="$(verdict "$1")"; case "$v" in "1 skip: "*) ok "skip: $1" ;; *) fail "want skip for $1, got '$v'" ;; esac; }

echo "UI surfaces"
for p in src/components/Button.tsx web/src/pages/settings.vue app/views/orders/show.html.erb src/styles/theme.scss \
         src/Sindri/Aw.Sindri.Ui/Views/HomeView.axaml src/Sindri/Aw.Sindri.Ui/Views/HomeView.axaml.cs \
         src/Ui/ViewModels/HomeViewModel.cs src/app/dashboard/page.ts "src/app/(auth)/login/layout.js" \
         ios/App/ProfileView.swift web/public/logo.svg src/routes/+page.svelte src/components/useMenu.ts; do
  expect_ui "$p"
done

echo "not UI surfaces"
for p in src/server/orders.ts src/api/handler.ts db/migrations/0042_add_tax.sql src/Sindri/Aw.Sindri.Host/Commands/Status.cs \
         scripts/check-prose.sh skills/ui-evidence/SKILL.md docs/csharp/evidence.md README.md \
         src/components/Button.test.tsx tests/Aw.Sindri.Ui.Tests/HomeViewTests.cs web/e2e/login.spec.ts \
         src/components/__tests__/Menu.tsx package.json pnpm-lock.yaml .github/workflows/ci.yml \
         src/pages/api/orders.ts src/services/billing.ts src/Latest.cs; do
  expect_skip "$p"
done

echo "mixed and empty lists"
v="$(verdict src/server/orders.ts src/components/Button.tsx docs/x.md)"
[ "$v" = "0 ui: 1 UI file(s) of 3 changed, first src/components/Button.tsx" ] && ok "mixed list names the count and the first UI file" || fail "mixed list: '$v'"
v="$(printf '' | { rc=0; out="$(bash "$GATE" -)" || rc=$?; printf '%s %s' "$rc" "$out"; })"
[ "$v" = "1 skip: no UI file in 0 changed (backend, tooling, tests or docs)" ] && ok "an empty list skips" || fail "empty list: '$v'"

echo "--no-ui-evidence"
rc=0; out="$(printf 'src/components/Button.tsx\n' | bash "$GATE" --no-ui-evidence -)" || rc=$?
[ "$rc" = 1 ] && [ "$out" = "skip: owner opted out (--no-ui-evidence)" ] && ok "opt-out skips a UI diff" || fail "opt-out: rc=$rc out='$out'"

echo "--files and --explain"
rc=0; out="$(bash "$GATE" --explain --files src/server/a.ts src/components/B.tsx)" || rc=$?
want=$'ui: 1 UI file(s) of 2 changed, first src/components/B.tsx\nnon-ui src/server/a.ts\nui src/components/B.tsx'
[ "$rc" = 0 ] && [ "$out" = "$want" ] && ok "--explain prints one line per path" || fail "--explain: rc=$rc out='$out'"

echo "--base on a git repo"
g="$TMPROOT/repo"
git init -q "$g"
git -C "$g" -c user.email=t@t -c user.name=t -c commit.gpgsign=false commit -q --allow-empty -m base
git -C "$g" branch -q base
mkdir -p "$g/src/server" "$g/src/components"
echo x >"$g/src/server/a.ts"
git -C "$g" add -A && git -C "$g" -c user.email=t@t -c user.name=t -c commit.gpgsign=false commit -q -m backend
rc=0; out="$(bash "$GATE" --base base --repo "$g")" || rc=$?
[ "$rc" = 1 ] && [ "$out" = "skip: no UI file in 1 changed (backend, tooling, tests or docs)" ] && ok "a backend-only branch skips" || fail "backend branch: rc=$rc out='$out'"
echo x >"$g/src/components/B.tsx"
git -C "$g" add -A && git -C "$g" -c user.email=t@t -c user.name=t -c commit.gpgsign=false commit -q -m ui
rc=0; out="$(bash "$GATE" --base base --repo "$g")" || rc=$?
[ "$rc" = 0 ] && [ "$out" = "ui: 1 UI file(s) of 2 changed, first src/components/B.tsx" ] && ok "a branch with a component runs" || fail "ui branch: rc=$rc out='$out'"
rc=0; bash "$GATE" --base no-such-ref --repo "$g" >/dev/null 2>&1 || rc=$?
[ "$rc" = 2 ] && ok "an unknown ref exits 2" || fail "unknown ref: rc=$rc"

echo "usage"
for args in "" "--bogus" "--base"; do
  rc=0; bash "$GATE" $args >/dev/null 2>&1 </dev/null || rc=$?
  [ "$rc" = 2 ] && ok "usage '$args' exits 2" || fail "usage '$args': rc=$rc"
done

echo
echo "passed: $PASS, failed: $FAIL"
[ "$FAIL" -eq 0 ]
