#!/usr/bin/env bash
# Tests for providers/skill-packs.sh and the pack-aware skill install in providers/lib.sh (#4927).
# Run: bash providers/tests/skill-packs.test.sh
# Everything runs under a temp HOME and state dir; the real ones are never read or written.
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$DIR/../.." && pwd)"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
export HOME="$WORK/home"; mkdir -p "$HOME"
export AW_STATE_DIR="$WORK/state"; mkdir -p "$AW_STATE_DIR"
unset AW_STATE_ROOT AW_DRY_RUN AW_EXTERNAL_SKILL_DIRS AW_UNLINK_EXTERNAL AW_PACKS
export TOOLKIT_DIR="$ROOT"
# shellcheck source=../lib.sh
source "$ROOT/providers/lib.sh"
# shellcheck source=../skill-packs.sh
source "$ROOT/providers/skill-packs.sh"

# --- 1. every skill dir is in exactly one native pack, and every pack entry is a skill dir ---
on_disk="$(cd "$ROOT/skills" && for d in */; do d="${d%/}"; if [ "${d#_}" = "$d" ] && [ -f "$d/SKILL.md" ]; then echo "$d"; fi; done | sort)"
in_packs="$(for p in $AW_NATIVE_PACKS; do aw_pack_skills "$p"; done | sort)"
check "no skill is in two packs" "$(printf '%s\n' "$in_packs" | uniq -d)" ""
check "every skill dir is in a pack" "$(comm -23 <(printf '%s\n' "$on_disk") <(printf '%s\n' "$in_packs" | sort -u))" ""
check "every pack entry is a skill dir" "$(comm -13 <(printf '%s\n' "$on_disk") <(printf '%s\n' "$in_packs" | sort -u))" ""
check "bootstrap is in no pack (it is always linked)" "$(printf '%s\n' "$in_packs" | grep -cx bootstrap)" "0"
check "no deprecated skill is in a pack" "$(comm -12 <(printf '%s\n' "$in_packs" | sort -u) <(printf '%s\n' "${DEPRECATED_SKILLS[@]}" | sort -u))" ""
check "aw_pack_skills refuses an unknown pack" "$(aw_pack_skills nope; echo $?)" "1"

# --- 2. which skills a pack set links ---
AW_PACKS="design"; aw_set_managed_skills
check "core is always added" "$AW_PACKS" "core design"
check "core + design links both lists" "${#MANAGED_SKILLS[@]}" "$(( ${#CORE_SKILLS[@]} + ${#DESIGN_SKILLS[@]} ))"
AW_PACKS="core"; aw_set_managed_skills
check "core alone links only core" "${#MANAGED_SKILLS[@]}" "${#CORE_SKILLS[@]}"
AW_PACKS="core design ios extra external"; aw_set_managed_skills; aw_set_all_native_skills
check "every pack links every native skill" "${#MANAGED_SKILLS[@]}" "${#ALL_NATIVE_SKILLS[@]}"
check "ALL_NATIVE_SKILLS is every skill dir" "$(printf '%s\n' "${ALL_NATIVE_SKILLS[@]}" | sort)" "$on_disk"

# --- 3. installed-packs ---
check "no installed-packs file reads as core" "$(aw_read_installed_packs)" "core"
printf 'core\ndesign\nbogus\nios' > "$AW_STATE_DIR/installed-packs"
check "installed-packs keeps known packs, drops the rest, reads a last line with no newline" "$(aw_read_installed_packs)" "core design ios"
printf 'bogus\n' > "$AW_STATE_DIR/installed-packs"
check "installed-packs with no known pack reads as core" "$(aw_read_installed_packs)" "core"
rm -f "$AW_STATE_DIR/installed-packs"

# --- 4. turning a pack off unlinks only the toolkit's links ---
D="$WORK/skills-dir"
AW_PACKS="core design"; aw_set_managed_skills; aw_set_all_native_skills
aw_install_skills_into "$D" </dev/null >/dev/null 2>&1
check "design on: design-language is linked" "$(readlink "$D/design-language")" "$ROOT/skills/design-language"
check "design on: verify-ios (ios pack) is not linked" "$([ -e "$D/verify-ios" ] && echo yes || echo no)" "no"

# The user's own things, under names of skills in packs that are off, and the external pack's links.
mkdir -p "$D/verify-ios" "$WORK/mine/design-shotgun" "$AW_STATE_DIR/external-skills/impeccable/skills/impeccable" "$WORK/mine/other"
echo "mine" > "$D/verify-ios/SKILL.md"
rm -f "$D/design-shotgun"; ln -s "$WORK/mine/design-shotgun" "$D/design-shotgun"
ln -s "$AW_STATE_DIR/external-skills/impeccable/skills/impeccable" "$D/impeccable"
ln -s "$WORK/mine/other" "$D/my-skill"
ln -s "/old/checkout/agentic-workflow/skills/bugReport" "$D/bugReport"

AW_PACKS="core"; aw_set_managed_skills
AW_UNLINK_EXTERNAL=0 aw_install_skills_into "$D" </dev/null >/dev/null 2>&1
check "design off: the toolkit's design-language link is removed" "$([ -L "$D/design-language" ] && echo yes || echo no)" "no"
check "design off: a toolkit link from an older checkout is removed too" "$([ -L "$D/bugReport" ] && echo yes || echo no)" "no"
check "design off: a user's link under a design name stays" "$(readlink "$D/design-shotgun")" "$WORK/mine/design-shotgun"
check "ios off: a real dir under an ios name stays" "$(cat "$D/verify-ios/SKILL.md")" "mine"
check "a link to anywhere else stays" "$(readlink "$D/my-skill")" "$WORK/mine/other"
check "external on: the external pack's link stays" "$(readlink "$D/impeccable")" "$AW_STATE_DIR/external-skills/impeccable/skills/impeccable"
check "core links stay" "$(readlink "$D/review")" "$ROOT/skills/review"
check "bootstrap stays" "$(readlink "$D/bootstrap")" "$ROOT/bootstrap"

AW_UNLINK_EXTERNAL=1 aw_install_skills_into "$D" </dev/null >/dev/null 2>&1
check "external off: the external pack's link is removed" "$([ -L "$D/impeccable" ] && echo yes || echo no)" "no"
check "external off: a user's link stays" "$(readlink "$D/my-skill")" "$WORK/mine/other"
check "external off: a user's link under a design name stays" "$(readlink "$D/design-shotgun")" "$WORK/mine/design-shotgun"

# A dry run prints the unlink and removes nothing.
AW_PACKS="core design"; aw_set_managed_skills
aw_install_skills_into "$D" </dev/null >/dev/null 2>&1
AW_PACKS="core"; aw_set_managed_skills
out="$(AW_DRY_RUN=1 aw_install_skills_into "$D" </dev/null 2>&1)"
check "dry run: the unlink is printed" "$(printf '%s\n' "$out" | grep -c 'design-language: unlinked (its pack is off)')" "1"
check "dry run: the link is still there" "$(readlink "$D/design-language")" "$ROOT/skills/design-language"

# --- 5. providers/install-skills.sh follows installed-packs ---
T="$WORK/agent-home"
bash "$ROOT/providers/install-skills.sh" --target-dir "$T" </dev/null >/dev/null 2>&1
check "install-skills, no installed-packs: core is linked" "$(readlink "$T/skills/review")" "$ROOT/skills/review"
check "install-skills, no installed-packs: design is not" "$([ -e "$T/skills/design-language" ] && echo yes || echo no)" "no"
printf 'core\nios\n' > "$AW_STATE_DIR/installed-packs"
bash "$ROOT/providers/install-skills.sh" --target-dir "$T" </dev/null >/dev/null 2>&1
check "install-skills, core + ios: verify-ios is linked" "$(readlink "$T/skills/verify-ios")" "$ROOT/skills/verify-ios"
printf 'core\n' > "$AW_STATE_DIR/installed-packs"
bash "$ROOT/providers/install-skills.sh" --target-dir "$T" </dev/null >/dev/null 2>&1
check "install-skills, back to core: verify-ios is unlinked" "$([ -L "$T/skills/verify-ios" ] && echo yes || echo no)" "no"

# --- 6. setup.sh wiring (static: a dry run of setup.sh is too slow for a unit suite) ---
for flag in --with-design --with-ios --with-external --with-all; do
  check "setup.sh parses $flag" "$(grep -c -- "^    $flag) AW_PACKS=" "$ROOT/setup.sh")" "1"
  check "setup.sh usage names $flag" "$(sed -n '2,36p' "$ROOT/setup.sh" | grep -c -- "$flag ")" "1"
done
check "setup.sh parses --prune-plugins" "$(grep -c -- '^    --prune-plugins) AW_PRUNE_PLUGINS=1' "$ROOT/setup.sh")" "1"
check "setup.sh usage names --prune-plugins" "$(sed -n '2,36p' "$ROOT/setup.sh" | grep -c -- '--prune-plugins ')" "1"
check "setup.sh takes the MCP catalog from the packs (#4940)" "$(grep -c '^aw_set_mcp_catalog "\$XCODEBUILDMCP_VERSION"$' "$ROOT/setup.sh")" "1"
check "setup.sh sources the pack lists" "$(grep -c 'source "$SCRIPT_DIR/providers/skill-packs.sh"' "$ROOT/setup.sh")" "1"
check "setup.sh has no skill list of its own" "$(grep -c '^MANAGED_SKILLS=(' "$ROOT/setup.sh")" "0"
check "setup.sh records installed-packs" "$(grep -c 'installed-packs"$' "$ROOT/setup.sh")" "1"

exit "$fail"
