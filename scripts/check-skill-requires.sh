#!/usr/bin/env bash
# scripts/check-skill-requires.sh — every skill declares its dependencies in a sidecar and ends with a Result block
# (skill-revamp spec §2.5, §2.6).
# Exit 0 when clean, 1 on findings (one `file: reason` per hit), 2 on a usage or setup error.
#
# Checks, per skills/*/SKILL.md and bootstrap/SKILL.md:
#   - requires.yaml sits next to it, parses, and has only the keys bins, agents, mcp, skills (lists of names; `{}` for none)
#   - every agents name is a file in config/agents/<name>.md
#   - every mcp name is a server in the table of .agents/rules/mcp-servers.md or a directory evals/mocks/<name>/
#   - every bins name is on PATH or in evals/stubs/bin/ (--skip-bins skips this one: a box without ffmpeg or bun)
#   - the SKILL.md has exactly one `## Result block` section, holding the exact gate line from skills/_shared/output-contract.md
#   - a Result block line that puts the `aw-result` block before `## Next steps` also says "final reply" (the block goes in the reply after the last tool call; #1941)
#   - the opening (everything before the first `## ` heading) has a line that links `(#result-block)` and says "gate now" and
#     "opens with": the gate runs before the first step, so a run that stops early still ends with the Result block, and the final
#     reply opens with the aw-result block, so the result file never stands in for it (#2002). Skills listed in
#     scripts/check-skill-requires.unswept (one skill directory per line, `#` comments) are skipped until they are swept; a listed
#     skill that already has the opening, or that does not exist, is a finding, so the list only shrinks
#   - a skill with a block.yaml (a Sindri block) has `AW_RESULT_FILE` and `waiting` in its Result block: under AW_RESULT_SKILL it
#     writes the result there and hands a question back as `waiting`, never a picker (skill-flows spec §3.3)
#   - every script the SKILL.md runs from its own toolkit directory is named on a line that calls
#     skills/_shared/require-scripts.sh (one line in a fenced bash block, run as `bash <path>/require-scripts.sh`, no `\` continuation), so a toolkit checkout older than the skill stops the
#     run with one message before the first script (#4993). A script counts when it ends in .sh|.py|.mjs|.js|.ts and is written
#     `$S/<path>`, `$NAME/<path>` for any NAME the file sets to the skill's toolkit directory or a folder under it, or by its
#     full path under ${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/<name>/ (#5002). The call names the path as the
#     skill writes it, or its last parts (`rounds.sh` or `scripts/rounds.sh` for a full path). The skill's references/*.md
#     files are read too, and a variable set through one other variable is followed (#5053)
#   - SKILL.md byte ratchet: every SKILL.md is <= 25600 bytes (25 KB), skills/review and skills/bugFixOrchestrator are <= 18432
#     bytes (18 KB), and legacy >25 KB skills listed in scripts/skill-size-ratchet.txt stay at or below their no-growth byte caps
#   - every concrete references/<file>.md path named in SKILL.md exists on disk
#   - zero files under skills/ or evals/ contain private internal domains (vitalizecare, vitalize.care)
# A skills/ directory without a SKILL.md (_shared, the preamble files) is not a skill.
# Usage: scripts/check-skill-requires.sh [--root DIR] [--skip-bins]
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SKIP_BINS=0
while [ $# -gt 0 ]; do
  case "$1" in
    --root) ROOT="${2:?--root needs a directory}"; shift 2 ;;
    --skip-bins) SKIP_BINS=1; shift ;;
    *) echo "usage: $0 [--root DIR] [--skip-bins]" >&2; exit 2 ;;
  esac
done
cd "$ROOT" || { echo "SKILL-REQUIRES: cannot cd to $ROOT" >&2; exit 2; }
[ -d skills ] || { echo "SKILL-REQUIRES: no skills/ directory in $ROOT" >&2; exit 2; }

GATE='[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"'
UNSWEPT_FILE="scripts/check-skill-requires.unswept"
RATCHET_FILE="scripts/skill-size-ratchet.txt"
DEFAULT_MAX_BYTES=25600
SLIM_MAX_BYTES=18432
FINDINGS=0
finding() { printf '%s: %s\n' "$1" "$2"; FINDINGS=$((FINDINGS + 1)); }

# MCP server names: the first backticked cell of each row of the first table in mcp-servers.md, plus evals/mocks/*/.
MCP_KNOWN=" "
if [ -f .agents/rules/mcp-servers.md ]; then
  MCP_KNOWN+="$(sed -n 's/^| `\([a-z0-9_-]*\)` |.*/\1/p' .agents/rules/mcp-servers.md | tr '\n' ' ') "
fi
if [ -d evals/mocks ]; then
  for m in evals/mocks/*/; do [ -d "$m" ] && MCP_KNOWN+="$(basename "$m") "; done
fi

# requires_lines FILE: prints "key<TAB>name" per list item, "BAD<TAB>reason" for anything it cannot read.
# Accepted shape: `{}` alone, or lines `key: [a, b]` (flow list) or `key: []`. Comments and blank lines are ignored.
requires_lines() {
  perl -ne '
    s/\r?\n$//; s/\s+#.*$//; next if /^\s*$/ || /^\s*#/;
    $seen = 1;
    if (/^\{\s*\}$/) { $empty = 1; next }
    if (/^([A-Za-z_]+):\s*\[(.*)\]$/) {
      my ($k, $v) = ($1, $2);
      if ($k !~ /^(bins|agents|mcp|skills)$/) { print "BAD\tunknown key $k\n"; next }
      for my $n (split /\s*,\s*/, $v) { $n =~ s/^\s+|\s+$//g; next if $n eq ""; print "$k\t$n\n" }
      next;
    }
    print "BAD\tunparseable line $.: $_\n";
    END { print "BAD\tempty file (write {} for no dependencies)\n" unless $seen }
  ' "$1"
}

# has_opening FILE: exit 0 when a line before the first `## ` heading links the Result block and says "gate now" and "opens with".
has_opening() {
  awk '/^## / { exit } index($0, "(#result-block)") && index($0, "gate now") && index($0, "opens with") { found = 1; exit } END { exit !found }' "$1"
}

# own_scripts DIR FILE...: prints "file<TAB>how<TAB>rel" for every script the FILEs (the SKILL.md, then its references/*.md)
# run from the skill's own toolkit directory DIR (skills/<name> or bootstrap); file is the first FILE that runs it. Variables
# are read from all FILEs together: a reference file uses what the SKILL.md set. Three spellings count (#4993, #5002):
#   - `$S/<rel>`: S is the usual name, and counts with or without an assignment in the files
#   - `$NAME/<rel>` or `${NAME}/<rel>`, for any NAME the files set to ${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/DIR or a
#     folder under it (`SCRIPTS=".../skills/<name>/scripts"`): how is `$NAME`
#   - the full path ${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/DIR/<rel>: how is DIR, rel is the path under DIR
# A variable set through ONE other variable is followed (#5053): with `TK="${AW_TOOLKIT:-...}"`, `X="$TK/DIR/scripts"` makes X
# a NAME, and `$TK/DIR/<rel>` is a full path. `/<part>/..` is folded first, so `"$SHARED_DIR/../<name>"` works too. Limit: one
# level only. A variable set through a variable that is itself set through a variable is not seen. A name keeps every
# value it is ever set to, so a later `OUT="$AW_DIR/out"` does not clear an earlier `OUT="$S/tmp"` (no real skill does
# this). A variable that holds a folder under the skill (`W="$S/whiteboard"`) is a NAME like any other, so the call
# must name the script under W (`require-scripts.sh "$W" render.ts`), not `whiteboard/render.ts`.
# The quote may close before the slash: `"$S"/<rel>`. <rel> ends in .sh, .py, .mjs, .js or .ts.
own_scripts() {
  perl -e '
    my ($dir, @files) = @ARGV;
    my %text;
    for my $f (@files) { open(my $fh, "<", $f) or next; local $/; $text{$f} = <$fh>; }
    my $all = join("\n", map { $text{$_} // "" } @files);
    my $tkraw = q(${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit});
    my $tk = quotemeta($tkraw);
    my $path = qr{[A-Za-z0-9_./-]+};
    my $rel = qr{([A-Za-z0-9_./-]+\.(?:sh|py|mjs|js|ts))(?![A-Za-z0-9_-])};
    my $id = qr{[A-Za-z_][A-Za-z0-9_]*};
    my $fold = sub { my $p = shift; 1 while $p =~ s{/[^/.][^/]*/\.\.(?=/|$)}{}; $p };
    my $own = sub { my $p = shift; $p eq "$tkraw/$dir" || index($p, "$tkraw/$dir/") == 0 };
    # val: every value of every NAME set straight to a toolkit path; then one level of NAME="$OTHER/<path>". A NAME keeps
    # all its values: it counts when any of them is under DIR, so a second assignment elsewhere never hides a run.
    # NAME="$NAME/<path>" adds to its values, as it does in bash.
    my (%val, %via);
    push @{$val{$1}}, $fold->($tkraw . ($2 // "")) while $all =~ m{(?<![A-Za-z0-9_])($id)="?$tk(/$path)?(?![A-Za-z0-9_./-])}g;
    while ($all =~ m{(?<![A-Za-z0-9_])($id)="?\$\{?($id)\}?"?(/$path)(?![A-Za-z0-9_./-])}g) {
      my ($n, $o, $tail) = ($1, $2, $3);
      push @{$via{$n}}, map { $fold->("$_$tail") } @{$val{$o}} if exists $val{$o};
    }
    my %vals;
    for my $h (\%val, \%via) { push @{$vals{$_}}, @{$h->{$_}} for keys %$h; }
    my %vars = (S => 1);
    for my $n (keys %vals) { $vars{$n} = 1 if grep { $own->($_) } @{$vals{$n}}; }
    my (%seen, @order);
    my $add = sub { my ($f, $k) = @_; return if $seen{$k}; $seen{$k} = $f; push @order, $k; };
    for my $f (@files) {
      my $text = $text{$f} // next;
      for my $name (sort keys %vars) {
        $add->($f, "\$$name\t$1") while $text =~ m{\$\{?$name\}?"?/$rel}g;
      }
      $add->($f, "$dir\t$1") while $text =~ m{$tk/\Q$dir\E/$rel}g;
      # the full path through a variable that holds a folder above DIR
      for my $name (sort grep { !$vars{$_} } keys %vals) {
        while ($text =~ m{\$\{?$name\}?"?/$rel}g) {
          my $r = $1;
          for my $v (@{$vals{$name}}) {
            my $p = $fold->("$v/$r");
            $add->($f, "$dir\t" . substr($p, length("$tkraw/$dir/"))) if index($p, "$tkraw/$dir/") == 0;
          }
        }
      }
    }
    print "$seen{$_}\t$_\n" for sort @order;
  ' "$@"
}

UNSWEPT=" "
if [ -f "$UNSWEPT_FILE" ]; then
  while IFS= read -r entry; do
    entry="${entry%%#*}"; entry="${entry%"${entry##*[![:space:]]}"}"; entry="${entry#"${entry%%[![:space:]]*}"}"
    [ -n "$entry" ] || continue
    case "$entry" in
      */) finding "$UNSWEPT_FILE" "$entry ends in / (write the skill directory without it)"; continue ;;
    esac
    if [ ! -f "$entry/SKILL.md" ]; then
      finding "$UNSWEPT_FILE" "$entry has no SKILL.md (drop it from the list)"
    elif has_opening "$entry/SKILL.md"; then
      finding "$UNSWEPT_FILE" "$entry already runs the gate in its opening (drop it from the list)"
    fi
    UNSWEPT+="$entry "
  done < "$UNSWEPT_FILE"
fi

# Byte ratchet: Bash 3.2 compatible lookup (newline-delimited "dir<TAB>cap").
RATCHET_MAP=""
if [ -f "$RATCHET_FILE" ]; then
  while IFS= read -r line || [ -n "$line" ]; do
    line="${line%%#*}"; line="${line%"${line##*[![:space:]]}"}"; line="${line#"${line%%[![:space:]]*}"}"
    [ -n "$line" ] || continue
    rdir="${line%%[[:space:]]*}"
    rcap="${line#"$rdir"}"; rcap="${rcap#"${rcap%%[![:space:]]*}"}"
    case "$rdir" in
      */) finding "$RATCHET_FILE" "$rdir ends in / (write the skill directory without it)"; continue ;;
    esac
    if ! grep -Eq '^[0-9]+$' <<<"$rcap" || [ "$rcap" -le 0 ]; then
      finding "$RATCHET_FILE" "$rdir has invalid byte cap '$rcap'"
      continue
    fi
    if [ ! -f "$rdir/SKILL.md" ]; then
      finding "$RATCHET_FILE" "$rdir has no SKILL.md (drop it from the ratchet)"
      continue
    fi
    if ! rsize="$(wc -c < "$rdir/SKILL.md" 2>/dev/null | tr -d ' ')" || [ -z "$rsize" ]; then
      echo "SKILL-REQUIRES: cannot read $rdir/SKILL.md" >&2
      exit 2
    fi
    if [ "$rcap" -gt "$DEFAULT_MAX_BYTES" ] && [ "$rsize" -le "$DEFAULT_MAX_BYTES" ]; then
      finding "$RATCHET_FILE" "$rdir/SKILL.md is $rsize bytes (<= $DEFAULT_MAX_BYTES); drop its legacy ratchet entry"
    fi
    RATCHET_MAP+="${rdir}"$'\t'"${rcap}"$'\n'
  done < "$RATCHET_FILE"
fi

cap_for_dir() {
  local d="$1" found=""
  if [ -n "$RATCHET_MAP" ]; then
    found="$(awk -F'\t' -v d="$d" '$1 == d { print $2; exit }' <<<"$RATCHET_MAP")"
  fi
  if [ -n "$found" ]; then
    printf '%s\n' "$found"
  elif [ "$d" = "skills/review" ] || [ "$d" = "skills/bugFixOrchestrator" ]; then
    printf '%s\n' "$SLIM_MAX_BYTES"
  else
    printf '%s\n' "$DEFAULT_MAX_BYTES"
  fi
}

for skill_md in skills/*/SKILL.md bootstrap/SKILL.md; do
  [ -f "$skill_md" ] || continue
  dir="$(dirname "$skill_md")"
  req="$dir/requires.yaml"

  if [ ! -f "$req" ]; then
    finding "$req" "missing (every skill has a requires.yaml; {} for none)"
  else
    while IFS=$'\t' read -r key name; do
      case "$key" in
        BAD) finding "$req" "$name" ;;
        agents) [ -f "config/agents/$name.md" ] || finding "$req" "unknown agent $name (no config/agents/$name.md)" ;;
        mcp) case "$MCP_KNOWN" in *" $name "*) ;; *) finding "$req" "unknown mcp server $name (not in .agents/rules/mcp-servers.md or evals/mocks/)" ;; esac ;;
        bins)
          if [ "$SKIP_BINS" = 0 ] && ! command -v "$name" >/dev/null 2>&1 && [ ! -x "evals/stubs/bin/$name" ]; then
            finding "$req" "bin $name is not on PATH or in evals/stubs/bin/"
          fi ;;
      esac
    done < <(requires_lines "$req")
  fi

  n_blocks="$(grep -c '^## Result block[[:space:]]*$' "$skill_md" || true)"
  [ "$n_blocks" -le 1 ] || finding "$skill_md" "$n_blocks '## Result block' sections (keep one)"
  if ! awk '/^## Result block[[:space:]]*$/ { in_block = 1; next } in_block && /^## / { in_block = 0 } in_block { print }' "$skill_md" | grep -qxF -- "$GATE"; then
    finding "$skill_md" "no '## Result block' section with the gate line: $GATE"
  fi
  if ! awk '/^## Result block[[:space:]]*$/ { in_block = 1; next } in_block && /^## / { in_block = 0 } in_block { print }' "$skill_md" | grep -qF -- 'echo "AW_DIR='; then
    finding "$skill_md" "the Result block's gate does not print AW_DIR (source skills/_shared/repo-slug.sh in it; #2036)"
  fi
  if awk '/^## Result block[[:space:]]*$/ { in_block = 1; next } in_block && /^## / { in_block = 0 } in_block { print }' "$skill_md" | grep -qF -- 'in your final reply, after the last tool call, before `## Next steps`'; then
    finding "$skill_md" "the Result block puts the aw-result block after the reply's prose; say: open your final reply (the message after the last tool call) with it, before any prose (#2034)"
  fi
  if awk '/^## Result block[[:space:]]*$/ { in_block = 1; next } in_block && /^## / { in_block = 0 } in_block { print }' "$skill_md" | grep -F -- '`aw-result` block' | grep -F -- 'before `## Next steps`' | grep -qvF -- 'final reply'; then
    finding "$skill_md" "the Result block puts the aw-result block before ## Next steps without saying final reply (write every file first, then print it in the final reply, after the last tool call)"
  fi
  if [ -f "$dir/block.yaml" ]; then
    block_text="$(awk '/^## Result block[[:space:]]*$/ { in_block = 1; next } in_block && /^## / { in_block = 0 } in_block { print }' "$skill_md")"
    for word in AW_RESULT_FILE waiting; do
      grep -qF -- "$word" <<<"$block_text" || finding "$skill_md" "has a block.yaml but its Result block never mentions $word (under AW_RESULT_SKILL it writes AW_RESULT_FILE and hands a question back as waiting)"
    done
    for gate_var in 'echo "AW_RESULT_SKILL=' 'echo "AW_RESULT_FILE='; do
      grep -qF -- "$gate_var" <<<"$block_text" || finding "$skill_md" "has a block.yaml but its Result block gate never prints ${gate_var#echo \"} (print AW_RESULT_SKILL and AW_RESULT_FILE next to AW_DIR)"
    done
  fi
  # The call is always in the SKILL.md; the runs it covers are in the SKILL.md and in references/*.md (#5053).
  while IFS=$'\t' read -r file how rel; do
    [ -n "$rel" ] || continue
    # A $VAR/<rel> run must name <rel> exactly; only the full-path spelling may name a trailing part of it (review of #5052).
    awk -v rel="$rel" -v how="$how" '
      # Two flags: any fence closes on the next ```, and only a bash (or sh, or bare) fence holds a call (review of #5101).
      /^[[:space:]]*```/ { if (infence) { infence = 0; inbash = 0 } else { infence = 1; inbash = ($0 ~ /```[[:space:]]*(bash|sh)?[[:space:]]*$/) }; next }
      inbash && /(^|[[:space:];&|(`])bash[[:space:]]+"?[^[:space:]"]*require-scripts\.sh/ {
        # A trailing comment is not part of the call: cut the line at " #" before the split (review of #5072).
        line = $0; sub(/[[:space:]]#.*$/, "", line)
        n = split(line, w, /[[:space:]"\047`]+/)
        for (i = 1; i <= n; i++) {
          if (w[i] == rel) found = 1
          else if (substr(how, 1, 1) != "$" && w[i] != "" && length(rel) > length(w[i]) && substr(rel, length(rel) - length(w[i])) == "/" w[i]) found = 1
        }
      }
      END { exit !found }' "$skill_md" \
      || finding "$file" "runs $how/$rel but no skills/_shared/require-scripts.sh call names $rel (add it to the call in SKILL.md, after the variable is set; #4993)"
  done < <(refs=(); for r in "$dir"/references/*.md; do [ -f "$r" ] && refs+=("$r"); done; own_scripts "$dir" "$skill_md" ${refs[@]+"${refs[@]}"})
  # Byte cap check
  if ! skill_bytes="$(wc -c < "$skill_md" 2>/dev/null | tr -d ' ')" || [ -z "$skill_bytes" ]; then
    echo "SKILL-REQUIRES: cannot read $skill_md" >&2
    exit 2
  fi
  skill_cap="$(cap_for_dir "$dir")"
  if [ "$skill_bytes" -gt "$skill_cap" ]; then
    finding "$skill_md" "SKILL.md is $skill_bytes bytes, over the $skill_cap-byte cap (move details into references/)"
  fi

  # Every concrete references/<file>.md named in SKILL.md (bare or full toolkit path) must exist on disk
  while IFS= read -r ref_rel; do
    [ -n "$ref_rel" ] || continue
    [ -f "$dir/$ref_rel" ] || finding "$skill_md" "references missing file $dir/$ref_rel"
  done < <(DIR="$dir" perl -ne 'my $d = quotemeta($ENV{DIR}); while (m{(?:(?<![A-Za-z0-9_./-])|(?:$d/))(references/[A-Za-z0-9][A-Za-z0-9_./-]*\.md)(?![A-Za-z0-9_./-])}g) { print "$1\n" }' "$skill_md" | sort -u)

  case "$UNSWEPT" in
    *" $dir "*) ;;
    *) has_opening "$skill_md" || finding "$skill_md" "the opening (before the first ## heading) does not run the Result block's gate: add the opening line from skills/_shared/output-contract.md" ;;
  esac
done

# Block private internal domains across skills/ and evals/
for scan_root in skills evals; do
  [ -d "$scan_root" ] || continue
  rc=0
  hits="$(grep -rniE 'vitalizecare|vitalize\.care' "$scan_root")" || rc=$?
  if [ "$rc" -gt 1 ]; then
    echo "SKILL-REQUIRES: grep failed while scanning $scan_root (exit $rc)" >&2
    exit 2
  fi
  while IFS= read -r hit; do
    [ -n "$hit" ] || continue
    hit_file="${hit%%:*}"
    hit_rest="${hit#*:}"
    hit_line="${hit_rest%%:*}"
    finding "${hit_file}:${hit_line}" "contains private domain reference (vitalizecare / vitalize.care is forbidden in public skills/ and evals/)"
  done <<<"$hits"
done

[ "$FINDINGS" -eq 0 ]
