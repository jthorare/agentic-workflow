#!/usr/bin/env bash
# The docs an agent loads agree with the tree: no removed part called current, no stale skill count, no rule file that is gone,
# every host in the capability table, and every path the subfolder maps name. Reads this repo only.
# Run: bash scripts/tests/docs-contradictions.test.sh
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$ROOT" || exit 2
# shellcheck source=../../providers/skill-packs.sh
. providers/skill-packs.sh
fail=0
# none NAME OUTPUT: passes when OUTPUT is empty, else prints it.
none() {
  if [ -z "$2" ]; then echo "ok - $1"; else echo "not ok - $1"; printf '%s\n' "$2" | sed 's/^/  /'; fail=1; fi
}
# same NAME ACTUAL EXPECTED
same() {
  if [ "$2" = "$3" ]; then echo "ok - $1"; else echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1; fi
}

# --- removed parts ---
none "no rule, map or overview names Onyx or the Scorer" \
  "$(grep -niE 'onyx|scorer' .agents/rules/*.md AGENTS.md README.md planning/ARCHITECTURE.md planning/PROVIDERS.md skills/_shared/capabilities.md src/Sindri/AGENTS.md src/Sindri/Aw.Sindri.Ui/AGENTS.md src/Context/AGENTS.md skills/AGENTS.md)"
none "no rule names the old TypeScript monorepo layout" "$(grep -nE 'packages/[a-z*]+/src' .agents/rules/*.md docs/hooks/trait-check.md)"

# --- skill counts: providers/skill-packs.sh holds every skill but bootstrap ---
aw_set_all_native_skills
count=$((${#ALL_NATIVE_SKILLS[@]} + 1))
none "ARCHITECTURE.md gives no skill count" "$(grep -niE '([0-9]+|(twen|thir|for|fif|six|seven)ty(-[a-z]+)?) (native|provider-neutral) skills' planning/ARCHITECTURE.md)"
none "ARCHITECTURE.md names the list of skills" "$(grep -q 'providers/skill-packs.sh' planning/ARCHITECTURE.md || echo missing)"
for f in README.md skills/_preamble-extended.md docs/reference/repo-map.md; do
  same "$f counts the skills" "$(grep -oE '[0-9]+ (native|provider-neutral) skills' "$f" | grep -oE '^[0-9]+' | sort -u | tr '\n' ' ')" "$count "
done

# --- rule names ---
# Old specs, test data and text that shows another repo's layout name rule files that don't exist here.
scan=(. ':!docs/superpowers' ':!docs/sindri/convergence' ':!CHANGELOG.md' ':!evals' ':!bootstrap' ':!tests'
  ':(exclude,glob)**/*.test.sh' ':(exclude,glob)skills/**/*.md')
refs="$(git grep -ohE '\.agents/rules/[a-z0-9-]+\.md' -- "${scan[@]}" | sort -u)"
none "the reference scan found something" "$([ -n "$refs" ] || echo "no .agents/rules/ reference found")"
none "every rule file that is named exists" "$(printf '%s\n' "$refs" | while IFS= read -r r; do [ -f "$r" ] || git grep -nF "$r" -- "${scan[@]}" | head -3; done)"
same "ARCHITECTURE.md's tree lists every rule" \
  "$(sed -n '/├── rules\/ .*Generated from/,/settings.json/p' planning/ARCHITECTURE.md | grep -oE '[a-z-]+\.md  ' | tr -d ' ' | sort)" "$(cd .agents/rules && ls -- *.md | sort)"

# --- hosts ---
table="$(sed -n '/^## Capability map/,/^## Notation/p' skills/_shared/capabilities.md | grep '^|')"
same "the capability table names four hosts" "$(printf '%s\n' "$table" | head -1)" "| Capability | Claude Code | Codex | Cursor | Antigravity |"
none "every capability has a cell for each host" "$(printf '%s\n' "$table" | awk -F'|' 'NF != 7 || $6 ~ /^ *$/')"
none "PROVIDERS.md has no unchecked cell" "$(grep -niE 'not checked' planning/PROVIDERS.md)"

# --- subfolder maps ---
maps="$(git ls-files --cached --others --exclude-standard -- '*/AGENTS.md' ':(exclude,glob)**/fixtures/**' | sort)"
same "the root AGENTS.md links every subfolder map" "$(grep -oE '`[A-Za-z0-9_./-]+/AGENTS\.md`' AGENTS.md | tr -d '`' | sort -u)" "$maps"
dead=""
for m in $maps; do
  dir="$(dirname "$m")"
  # A path is a backticked word with a slash and no placeholder, relative to the repo root or to the map's folder.
  for p in $(grep -oE '`[A-Za-z0-9_.][A-Za-z0-9_./-]*/[A-Za-z0-9_./-]*`' "$m" | tr -d '`'); do
    [ -e "$p" ] || [ -e "$dir/$p" ] || [ "$p" = auth/human.token ] || dead="$dead$m: $p"$'\n'
  done
done
none "every path in a subfolder map exists" "$dead"

exit "$fail"
