#!/usr/bin/env bash
# Skill packs: which native skills setup.sh links into each provider's skills dir (#4927).
#
# Every skill dir under skills/ belongs to exactly one native pack (providers/tests/skill-packs.test.sh checks it).
# `core` is always installed; the others are opt-in:
#   core      the 21 daily skills: debugging, review, PR loop, shipping, verification, empirical research (+ bootstrap)
#   planning  plan reviews and design docs                  ./setup.sh --with-planning
#   scaffolds the C# generators                             ./setup.sh --with-scaffolds
#   design    the web and desktop design pipeline           ./setup.sh --with-design (also turns on external)
#   ios       the iOS design pipeline                       ./setup.sh --with-ios
#             (also, on macOS only, the xcodebuildmcp MCP server and Claude's swift-lsp plugin, #4940)
#   extra     rarely used skills                             ./setup.sh --with-extra (./setup.sh --with-meta links meta alone)
#   external  the fetched packs (impeccable, emil-design-eng, taste-skill, tdd-artifact, ui-sdk)
#             ./setup.sh --with-external, --with-design or --with-all
# --with-all turns on every pack. setup.sh writes the packs it installed to $AW_STATE_DIR/installed-packs, one per line.
#
# Sourced by setup.sh, providers/install-skills.sh and the tests. Bash 3.2 compatible: no associative arrays.

CORE_SKILLS=(simplify split-to-prs attach-diagram-to-pr rootCause bugHunt officeHours withInterview enhancePrompt review postReview addressReview prChampion specToProvenPR shipRelease landAndDeploy canary harvest-check verify-changed verify-app ui-evidence empirical-research)
PLANNING_SKILLS=(autoplan productReview archReview planDesignReview planDevexReview cso system-design system-design-video formal-verify)
SCAFFOLD_SKILLS=(new-package new-slice new-toolkit)
DESIGN_SKILLS=(design-analyze design-analyze-web design-language design-evolve design-evolve-web design-mockup design-mockup-web design-implement design-implement-web design-refine design-shotgun design-verify clickable-prototype)
IOS_SKILLS=(design-analyze-ios design-evolve-ios design-mockup-ios design-implement-ios)
EXTRA_SKILLS=(bugReport meta judge bugFixOrchestrator testAudit syncDocs weeklyRetro deep-performance harvest-workflow deslop intent-layer-lint prune-prose first-principles-audit)

# Retired skills unlinked from every provider skills dir on each run (idempotent):
# - Prism skills and stale standalone impeccable copies (canonical pbakaus/impeccable v3.1.1+ is an external umbrella skill)
# - Consolidated verification skills (WS4 PR 3 / L4-3):
#     verify-web, verify-ios, verify-desktop               -> verify-app --platform <web|ios|desktop>
#     design-verify-web, design-verify-ios, design-verify-desktop -> design-verify --platform <web|ios|desktop>
#     ui-before-after (private web-app specific)           -> ui-evidence (or repo-local skill)
DEPRECATED_SKILLS=(prismStatus prism-startup reflect correct bolder critique audit polish animate distill colorize typeset arrange quieter harden onboard delight clarify normalize extract adapt optimize overdrive teach-impeccable ui-before-after verify-web verify-ios verify-desktop design-verify-web design-verify-ios design-verify-desktop)

AW_NATIVE_PACKS="core planning scaffolds design ios extra"
AW_ALL_PACKS="core planning scaffolds design ios extra external"

# Print the skills of one native pack, one per line (external has none: its skills come from the fetched clones).
aw_pack_skills() {
  case "$1" in
    core) printf '%s\n' "${CORE_SKILLS[@]}" ;;
    planning) printf '%s\n' "${PLANNING_SKILLS[@]}" ;;
    scaffolds) printf '%s\n' "${SCAFFOLD_SKILLS[@]}" ;;
    design) printf '%s\n' "${DESIGN_SKILLS[@]}" ;;
    ios) printf '%s\n' "${IOS_SKILLS[@]}" ;;
    extra) printf '%s\n' "${EXTRA_SKILLS[@]}" ;;
    external) ;;
    *) return 1 ;;
  esac
}

# Print the native pack that holds <skill>, or return 1 when no pack does (bootstrap, an unknown name).
aw_skill_pack() {
  local p
  for p in $AW_NATIVE_PACKS; do
    aw_pack_skills "$p" | grep -qx -- "$1" && { echo "$p"; return 0; }
  done
  return 1
}

# `meta` in AW_PACKS is not a pack: it is ./setup.sh --with-meta, which links the meta skill without the rest of extra.
AW_PACK_MARKERS="meta"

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
  if aw_pack_on meta && ! aw_pack_on extra; then MANAGED_SKILLS+=(meta); fi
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
      case " $AW_ALL_PACKS $AW_PACK_MARKERS " in *" $line "*) out="$out $line" ;; esac
    done < "$f"
  fi
  out="${out# }"
  printf '%s\n' "${out:-core}"
}
