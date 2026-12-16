#!/usr/bin/env bash
# skills/_shared/ui-surface.sh: does a change touch a UI surface? The deterministic gate in front of browser and desktop
# UI evidence (platform-detection.md "UI-surface gate", issue 4933). It reads changed paths only, never file contents.
#
# Usage:
#   ui-surface.sh [--no-ui-evidence] [--explain] --base <ref> [--repo <dir>]   # git diff --name-only <ref>...HEAD
#   ui-surface.sh [--no-ui-evidence] [--explain] --files <path>...             # the paths given
#   <paths, one per line> | ui-surface.sh [--no-ui-evidence] [--explain] -     # the paths on stdin
#
# Line 1 is the decision with its reason, the line a skill records:
#   ui: <N> UI file(s) of <M> changed, first <path>
#   skip: no UI file in <M> changed (backend, tooling, tests or docs)
#   skip: owner opted out (--no-ui-evidence)
# --explain adds one `ui <path>` or `non-ui <path>` line per path after line 1.
# Exit 0 a UI surface changed (run the evidence), 1 skip, 2 usage or git error.
set -uo pipefail

usage() { sed -n '4,8p' "$0" | sed 's/^# \{0,1\}//' >&2; exit 2; }

opt_out=0 explain=0 base="" repo="." mode=""
files=()
while [ $# -gt 0 ]; do
  case "$1" in
    --no-ui-evidence) opt_out=1; shift ;;
    --explain) explain=1; shift ;;
    --base) [ $# -ge 2 ] || usage; base="$2"; mode=base; shift 2 ;;
    --repo) [ $# -ge 2 ] || usage; repo="$2"; shift 2 ;;
    --files) mode=files; shift; while [ $# -gt 0 ] && [ "${1#--}" = "$1" ]; do files+=("$1"); shift; done ;;
    -) mode=stdin; shift ;;
    -h|--help) usage ;;
    *) echo "ui-surface: unknown argument: $1" >&2; usage ;;
  esac
done

if [ "$opt_out" = 1 ]; then
  echo "skip: owner opted out (--no-ui-evidence)"
  exit 1
fi

case "$mode" in
  base)
    [ -d "$repo" ] || { echo "ui-surface: no such directory: $repo" >&2; exit 2; }
    if ! list="$(git -C "$repo" diff --name-only "$base...HEAD" 2>/dev/null)"; then
      echo "ui-surface: git diff $base...HEAD failed in $repo" >&2; exit 2
    fi
    while IFS= read -r f; do [ -n "$f" ] && files+=("$f"); done <<<"$list" ;;
  stdin) while IFS= read -r f; do [ -n "$f" ] && files+=("$f"); done ;;
  files) ;;
  *) usage ;;
esac

# is_ui <path>: 0 when the path is a UI surface. Not-UI rules come first, so a test or a doc under components/ stays not-UI.
is_ui() {
  local p="$1" lower base
  lower="$(printf '%s' "$p" | tr '[:upper:]' '[:lower:]')"
  base="${lower##*/}"
  case "/$lower" in
    # Tests, fixtures and snapshots
    */test/*|*/tests/*|*/__tests__/*|*/__snapshots__/*|*/e2e/*|*/fixtures/*|*.tests/*|*.testing/*) return 1 ;;
    *.test.*|*.spec.*|*_test.*|*tests.cs) return 1 ;;
    # Docs, agent tooling, CI and scripts
    */docs/*|*.md|*.mdx|*.txt|*/skills/*|*/scripts/*|*/.github/*|*/evals/*|*/.agents/*) return 1 ;;
    # Database and backend-only trees
    */migrations/*|*/migration/*|*.sql|*/api/*|*/server/*|*/services/*|*/backend/*) return 1 ;;
    # Lock files and build config
    *.lock|*lock.json|*.lock.yaml|*/package.json|*.csproj|*.props|*.targets|*.sln|*.slnx|*.config) return 1 ;;
  esac
  case "$base" in
    # Markup, templates and styles
    *.tsx|*.jsx|*.vue|*.svelte|*.astro|*.html|*.htm|*.erb|*.haml|*.slim|*.hbs|*.ejs|*.njk|*.liquid|*.cshtml|*.razor) return 0 ;;
    *.css|*.scss|*.sass|*.less|*.styl|*.pcss) return 0 ;;
    # Desktop and native views
    *.axaml|*.xaml|*.axaml.cs|*.xaml.cs|*.storyboard|*.xib|*viewmodel.cs|*view.swift) return 0 ;;
  esac
  case "/$lower" in
    # Script files in a UI tree (components, pages, routes, views, layouts, screens, styles, a Next.js app dir)
    */components/*|*/pages/*|*/routes/*|*/views/*|*/viewmodels/*|*/layouts/*|*/screens/*|*/styles/*|*/themes/*|*/src/app/*|*/app/\(*)
      case "$base" in *.ts|*.js|*.mjs|*.cs|*.swift|*.kt) return 0 ;; esac ;;
    # Static assets a page shows
    */public/*|*/assets/*|*/static/*)
      case "$base" in *.png|*.jpg|*.jpeg|*.gif|*.svg|*.webp|*.ico|*.woff|*.woff2|*.ttf|*.otf) return 0 ;; esac ;;
  esac
  return 1
}

total=${#files[@]}
ui=0 first="" lines=()
for f in "${files[@]+"${files[@]}"}"; do
  if is_ui "$f"; then
    ui=$((ui + 1)); [ -n "$first" ] || first="$f"; lines+=("ui $f")
  else
    lines+=("non-ui $f")
  fi
done

if [ "$ui" -gt 0 ]; then
  echo "ui: $ui UI file(s) of $total changed, first $first"; rc=0
else
  echo "skip: no UI file in $total changed (backend, tooling, tests or docs)"; rc=1
fi
if [ "$explain" = 1 ]; then
  for l in "${lines[@]+"${lines[@]}"}"; do echo "$l"; done
fi
exit "$rc"
