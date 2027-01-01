#!/usr/bin/env bash
# scripts/roi/ws2-metrics.sh — the five numbers that say whether the guardrails work (design af-ws2-guardrails-build) paid off.
#
#   scripts/roi/ws2-metrics.sh --append [FILE]   counts them in this checkout and appends one JSON line each
#   scripts/roi/ws2-metrics.sh --report [FILE]   prints them: baseline, now, target, and one value a week over the last 90 days
#
# FILE defaults to $AW_DIR/roi/af-ws2-guardrails-build/metrics.jsonl ($AW_DIR from skills/_shared/repo-slug.sh). It is never committed.
# A line is {"metric":"<name>","value":<n>,"at":"YYYY-MM-DD","source":"git-log|file-scan"}. Run --append after each merge and once a
# week. It reads git and tracked files only: no build, no network.
#
#   publicapi_churn_30d         commits in 30 days that touch a PublicAPI.Unshipped*.txt under src/
#   registry_files_over_160     registry files with a line over 160 characters (comments and lines with a URL don't count)
#   guardrail_blind_spots       routes GoldenContractTests skips by listing them twice, scenarios it lists twice, and workflow
#                               helper files ARCH-WF-001 doesn't follow (it does once its rule reads [WorkflowSchedulerCode])
#   di_json_commits_60d         commits in 60 days that touch a *ServiceCollectionExtensions*.cs or *JsonContext*.cs under src/
#   duplicate_wire_skia         CodeIndex's copies of the Ollama wire files, and SkiaSharp packages in Aw.Sindri.Host.csproj
#
# The baselines are what these same counts give at 6b2a264c19, the commit the design was written against.
# Exit: 0 ok, 2 usage, or an input is missing or can't be read (its path is named, and nothing is appended).
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd -P)"
GOLDEN=tests/Aw.Sindri.Ui.Tests/Api/GoldenContractTests.cs
WF_RULE=tests/Aw.Architecture.Tests/Rules/WorkflowSchedulerRules.cs
WF_DIR=src/Sindri/Aw.Sindri.Workflows
WIRE_DIR=src/CodeIndex/Aw.CodeIndex.Infrastructure/Embedding
HOST=src/Sindri/Aw.Sindri.Host

die() { echo "ws2-metrics: $*" >&2; exit 2; }
usage() { echo "usage: scripts/roi/ws2-metrics.sh --append|--report [FILE]" >&2; exit 2; }

[ $# -ge 1 ] && [ $# -le 2 ] || usage
MODE="$1"
case "$MODE" in --append | --report) ;; *) usage ;; esac
command -v jq > /dev/null || die "jq is missing"
[ -e "$ROOT/.git" ] || die "missing git repository: $ROOT/.git"
FILE="${2:-}"
if [ -z "$FILE" ]; then
  dir="${AW_DIR:-$(cd "$ROOT" && . skills/_shared/repo-slug.sh && echo "$AW_DIR")}"
  [ -n "$dir" ] || die "no AW_DIR, and skills/_shared/repo-slug.sh gave none"
  FILE="$dir/roi/af-ws2-guardrails-build/metrics.jsonl"
fi

commits() { git -C "$ROOT" log --since="$1" --oneline -- "${@:2}" | wc -l | tr -d ' '; }

long_registries() {
  git -C "$ROOT" ls-files -z -- 'src/*JsonContext*.cs' 'src/*ServiceCollectionExtensions*.cs' 'src/*Errors.cs' 'src/*Labels.cs' \
    'src/*Catalog.cs' 'src/*CommandTable.cs' 'src/*/Usage.cs' 'src/*/SandboxCopy.cs' 'src/*/RecordSql.cs' \
    | (cd "$ROOT" && xargs -0 perl -CSD -ne '
        chomp; s/\s+$//;
        $long{$ARGV} = 1 if length > 160 && !m{^\s*//} && !m{https?://};
        BEGIN { $SIG{__WARN__} = sub { print STDERR @_; $bad = 1 } } # perl only warns about a file it can not open
        END { exit 1 if $bad; print scalar(keys %long), "\n" }')
}

# Slugs in both _read and _notRead (items is there on purpose), plus keys that _readByScenario sets twice.
golden_skips() {
  perl -ne '
    if (/ _read = new/) { $in = "read" } elsif (/ _readByScenario = new/) { $in = "scenario" } elsif (/ _notRead = new/) { $in = "not" }
    elsif (/^    \};/) { $in = "" }
    next unless $in;
    if ($in eq "read") { $read{$1} = 1 if /^\s*\["([^"]+)"\]/ }
    elsif ($in eq "scenario") { $twice++ if /^\s*\[\("([^"]+)", "([^"]+)"\)\]/ && $seen{"$1/$2"}++ }
    else { s{//.*}{}; $not{$1} = 1 while /"([^"]+)"/g }
    END {
      exit 1 unless %read && %not && %seen;
      print scalar(grep { $not{$_} && $_ ne "items" } keys %read) + ($twice // 0), "\n";
    }' "$ROOT/$GOLDEN"
}

helpers_not_followed() {
  if grep -q WorkflowSchedulerCode "$ROOT/$WF_RULE"; then echo 0; return; fi
  git -C "$ROOT" ls-files -- "$WF_DIR" \
    | grep -cE '/(GraphAgentLoop|AgentAskPoll|NodeAgentRecorder|GraphTokenBudget|GraphWalkRules|CommandGateCut|RunWorkflowWait)(\.[A-Za-z]+)?\.cs$'
}

duplicates() {
  local wire skia
  wire="$(git -C "$ROOT" ls-files -- "$WIRE_DIR" | grep -cE '/(EmbedRequest|EmbedResponse|InstalledModel|OllamaJson|OllamaWire|TagsResponse)\.cs$')"
  skia="$(grep -c '<PackageReference Include="SkiaSharp' "$ROOT/$HOST/Aw.Sindri.Host.csproj")"
  echo $((wire + skia))
}

append() {
  local path at name value lines=""
  for path in "$GOLDEN" "$WF_RULE" "$WF_DIR" "$WIRE_DIR" "$HOST/Aw.Sindri.Host.csproj" "$HOST/packages.lock.json"; do
    [ -e "$ROOT/$path" ] || die "missing input: $ROOT/$path"
  done
  [ "$(git -C "$ROOT" rev-parse --is-shallow-repository)" = false ] || die "not a full clone, its history can't be counted: $ROOT"
  at="$(date +%Y-%m-%d)"
  add() { # metric, source, value
    [[ "$3" =~ ^[0-9]+$ ]] || die "could not count $1 in $ROOT"
    lines="$lines$(jq -cn --arg m "$1" --argjson v "$3" --arg at "$at" --arg s "$2" '{metric: $m, value: $v, at: $at, source: $s}')"$'\n'
  }
  add publicapi_churn_30d git-log "$(commits '30 days ago' 'src/**/PublicAPI.Unshipped*.txt')"
  value="$(long_registries)" || die "can't read every registry file under $ROOT/src"
  add registry_files_over_160 file-scan "$value"
  value="$(golden_skips)" || die "can't read the route tables of $ROOT/$GOLDEN"
  add guardrail_blind_spots file-scan "$((value + $(helpers_not_followed)))"
  add di_json_commits_60d git-log "$(commits '60 days ago' 'src/**/*ServiceCollectionExtensions*.cs' 'src/**/*JsonContext*.cs')"
  add duplicate_wire_skia file-scan "$(duplicates)"
  mkdir -p "$(dirname "$FILE")" && printf '%s' "$lines" >> "$FILE" || die "can't write $FILE"
  echo "ws2-metrics: 5 values for $at in $FILE"
}

# A week's value is its last one. Two weeks make a trend.
report() {
  local input=/dev/null
  [ ! -e "$FILE" ] || input="$FILE"
  jq -rRn --arg file "$FILE" '
    def cards: [
      ["publicapi_churn_30d", "PublicAPI churn (commits, 30 days)", 747, "0"],
      ["registry_files_over_160", "Registry files with lines over 160 characters", 129, "0"],
      ["guardrail_blind_spots", "Silent guardrail blind spots", 20, "0"],
      ["di_json_commits_60d", "DI and JSON registry commits (60 days)", 1569, "over 70% fewer hand-written DI lines in the pilot"],
      ["duplicate_wire_skia", "Duplicate wire files and SkiaSharp workarounds", 9, "0"]];
    def day: strptime("%Y-%m-%d") | mktime;
    [inputs | select(test("\\S")) | . as $line
      | (try (fromjson | select((.metric | type) == "string" and (.value | type) == "number") | .day = (.at | day)) catch null)
      // error("not a metric line: " + $line)]
    | map(select(.day >= now - 90 * 86400)) as $points
    | ($points | map(.day | strftime("%G-W%V")) | unique | length) as $weeks
    | "WS2 guardrails ROI, last 90 days (\($file))",
      (if $weeks < 2 then "collecting trend — need at least 2 weekly points" else empty end),
      (cards[] | . as [$id, $title, $baseline, $target]
        | ($points | map(select(.metric == $id)) | group_by(.day | strftime("%G-W%V")) | map(max_by(.day) as $m | map(select(.day == $m.day)) | last | .value)) as $trend
        | "", $title,
          "  now \($trend | last // "no value yet")   baseline \($baseline)   target \($target)",
          (if $weeks < 2 then empty else "  by week: \($trend | map(tostring) | join(" → "))" end))
  ' "$input" || die "can't read $FILE"
}

if [ "$MODE" = --append ]; then append; else report; fi
