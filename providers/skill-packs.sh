#!/usr/bin/env bash
# Skill packs: which native skills setup.sh links into each provider's skills dir (#4927).
#
# Every skill dir under skills/ belongs to exactly one native pack (providers/tests/skill-packs.test.sh checks it).
# `core` is always installed; the others are opt-in:
#   core      daily engineering: review, debugging, planning, verification, shipping, scaffolds (+ bootstrap)
#   design    the web and desktop design pipeline           ./setup.sh --with-design (also turns on external)
#   ios       the iOS design pipeline and verify-ios         ./setup.sh --with-ios
#             (also, on macOS only, the xcodebuildmcp MCP server and Claude's swift-lsp plugin, #4940)
#   extra     rarely used skills                             ./setup.sh --with-all
#   external  the fetched packs (impeccable, emil-design-eng, taste-skill, tdd-artifact, ui-sdk)
#             ./setup.sh --with-external, --with-design or --with-all
# --with-all turns on every pack. setup.sh writes the packs it installed to $AW_STATE_DIR/installed-packs, one per line.
#
# Sourced by setup.sh, providers/install-skills.sh and the tests. Bash 3.2 compatible: no associative arrays.

CORE_SKILLS=(simplify split-to-prs attach-diagram-to-pr review postReview addressReview prChampion enhancePrompt rootCause bugHunt shipRelease syncDocs weeklyRetro officeHours productReview archReview withInterview verify-app verify-web verify-desktop autoplan planDesignReview planDevexReview cso landAndDeploy canary specToProvenPR testAudit judge ui-evidence bugFixOrchestrator new-package new-slice new-toolkit meta system-design system-design-video clickable-prototype formal-verify)
DESIGN_SKILLS=(design-analyze design-analyze-web design-language design-evolve design-evolve-web design-mockup design-mockup-web design-implement design-implement-web design-refine design-shotgun design-verify design-verify-web design-verify-desktop)
IOS_SKILLS=(design-analyze-ios design-evolve-ios design-mockup-ios design-implement-ios design-verify-ios verify-ios)
EXTRA_SKILLS=(bugReport ui-before-after)

# Retire Prism skills, then stale standalone copies of impeccable skills from an older setup.sh that
# copied (cp -r) individual skills. Canonical pbakaus/impeccable v3.1.1+ is a
# single umbrella skill, fetched via the External Skill Packs section of setup.sh.
# Removed from every provider skills dir on each run (idempotent).
DEPRECATED_SKILLS=(prismStatus prism-startup reflect correct bolder critique audit polish animate distill colorize typeset arrange quieter harden onboard delight clarify normalize extract adapt optimize overdrive teach-impeccable)

AW_NATIVE_PACKS="core design ios extra"
AW_ALL_PACKS="core design ios extra external"

# Print the skills of one native pack, one per line (external has none: its skills come from the fetched clones).
aw_pack_skills() {
  case "$1" in
    core) printf '%s\n' "${CORE_SKILLS[@]}" ;;
    design) printf '%s\n' "${DESIGN_SKILLS[@]}" ;;
    ios) printf '%s\n' "${IOS_SKILLS[@]}" ;;
    extra) printf '%s\n' "${EXTRA_SKILLS[@]}" ;;
    external) ;;
    *) return 1 ;;
  esac
}

# Is <pack> one of the space-separated packs in AW_PACKS?
aw_pack_on() { case " ${AW_PACKS:-core} " in *" $1 "*) return 0 ;; esac; return 1; }

# Set MANAGED_SKILLS to the native skills of the packs in AW_PACKS (core is always added).
aw_set_managed_skills() {
  local p s
  aw_pack_on core || AW_PACKS="core ${AW_PACKS:-}"
  MANAGED_SKILLS=()
  for p in $AW_NATIVE_PACKS; do
    aw_pack_on "$p" || continue
    for s in $(aw_pack_skills "$p"); do MANAGED_SKILLS+=("$s"); done
  done
}

# Set ALL_NATIVE_SKILLS to every native skill of every pack (bootstrap excluded, like MANAGED_SKILLS).
aw_set_all_native_skills() {
  local p s
  ALL_NATIVE_SKILLS=()
  for p in $AW_NATIVE_PACKS; do
    for s in $(aw_pack_skills "$p"); do ALL_NATIVE_SKILLS+=("$s"); done
  done
}

# Print the packs recorded in $AW_STATE_DIR/installed-packs on one line, or "core" when the file is missing or holds no known pack.
aw_read_installed_packs() {
  local f="${AW_STATE_DIR:-$HOME/.agentic-workflow}/installed-packs" line out=""
  if [ -f "$f" ]; then
    while IFS= read -r line || [ -n "$line" ]; do
      case " $AW_ALL_PACKS " in *" $line "*) out="$out $line" ;; esac
    done < "$f"
  fi
  out="${out# }"
  printf '%s\n' "${out:-core}"
}
