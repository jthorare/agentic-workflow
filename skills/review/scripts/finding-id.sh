#!/usr/bin/env bash
# finding-id.sh: the file part of a review finding id, computed from the path so that every run gives the same id.
#
# A finding id is <file-slug>-<problem-slug>. The lens writes the problem part; this script owns the file part.
# Two files with one base name (src/a/index.ts, src/b/index.ts) have one file slug. The second of them to get an id
# for the same problem gets its folder in front: <folder-slug>-<file-slug>-<problem-slug> (rule 4 of `id`).
#
# Usage: finding-id.sh file-slug PATH
#        finding-id.sh map PATH LINE [--from SHA] [--to SHA] [--repo DIR]
#        finding-id.sh id PATH LENS_ID [--line N] [SAVED_ID[=LENS@[LINE|-]]...] [--addressed ID...] [--seen ID@LINE...] [--other ID...] [--run LENS@[LINE]...] [--from SHA [--to SHA] [--repo DIR]]
#
# file-slug PATH prints the file slug. The one rule:
#   1. Take the base name (the text after the last `/`; a trailing `/` is dropped first).
#   2. A dotfile (the name starts with `.`) loses that dot and keeps the rest: `.env.example` is `env.example`.
#      Any other name loses its last extension only, the text from its last `.`: `a.test.sh` is `a.test`.
#   3. Lowercase it. Each run of characters outside a-z and 0-9 becomes one `-`. Drop a `-` at either end.
#   4. Nothing left (a name of punctuation only): the slug is `file`.
#   a.test.sh -> a-test, a.g.cs -> a-g, .env.example -> env-example, Foo_Bar.cs -> foo-bar, dir/x.y.z.md -> x-y-z
#
# map PATH LINE --from SHA --to SHA prints LINE of PATH at FROM moved to TO, by the same diff rule 2a reads. A line
#   below a hunk moves by its added minus removed lines. A line the diff removed or changed prints an empty line: its
#   code is gone, and any line given to it could be a live neighbor finding's line. No FROM, FROM or TO not a commit,
#   or PATH not in FROM: LINE as it is. Step 8 of SKILL.md moves each carried finding's line this way and saves an
#   empty answer as `line: null` with `line_gone: true`, so a saved line is always a line at the saved `commit_sha`.
#   --to defaults to HEAD and --repo to the current folder.
#
# id PATH LENS_ID [--line N] [SAVED_ID[=LENS@[LINE|-]]...] [--addressed ID...] [--seen ID@LINE...] [--other ID...] [--run LENS@[LINE]...] [--from SHA [--to SHA] [--repo DIR]] prints the id to store for a lens finding on PATH.
#   LENS_ID is slugged by step 3. A lens may have put a file part in front of the problem, and it may have read
#   "file name" several ways: the whole name slugged (a-test-sh), the file slug (a-test), the name up to its first
#   `.` (a). A dotfile is read without its leading dot, and one more way: without its last extension, so
#   `.eslintrc.json` is eslintrc-json or eslintrc and `.env.example` is env-example or env.
#   The text alone can't say which reading is right: on `.env.example`, `env-var-missing` is the problem
#   `env-var-missing` or the file part `env` and the problem `var-missing`. So a LENS_ID has a set of readings: one
#   id <file-slug>-<problem> per file part it starts with, and one with nothing cut.
#   A known id shares a reading with LENS_ID when one of its readings is one of LENS_ID's. A known id is a finished
#   id, so its readings are its own, and those of each lens id that it could have come from (its problem alone, or
#   behind any file part).
#   N is the finding's line. SAVED_ID are the ids the state file already holds for PATH, from earlier runs. A
#   SAVED_ID is either a bare id (a review file written before #5134) or ID=LENS@LINE: the id, the `lens_id` the
#   review file saved beside it and the `line` of its finding. LINE is empty (`ID=LENS@`) for a finding with no line,
#   and `-` (`ID=LENS@-`) for a carried finding whose line a fix removed (`line_gone: true`). A `-` entry is taken:
#   no rule pairs it with a finding or prints its id. So a fixed finding that comes back gets a new id and is posted
#   again, and no other finding inherits its thread.
#   SKILL.md Step 7 also passes `-` for an open entry that a finding got and that is a different problem, fixed by hand
#   (#5298; near-pairs.sh prints the pair). It runs `id` once more for that finding only, with the ids that stay in --seen.
#   When the answer is a saved id that is a different problem too, that entry gets `-` and the call runs again. An answer
#   that is already in --seen (rule 1) ends it: the two findings are one.
#   Each --addressed ID is a closed or stale SAVED_ID. Closed: the state file holds its finding as `addressed: true`, so
#   it was fixed, rejected, answered or closed as n/a. Stale: the finding is open with `stale: true`, because the last
#   full review did not find it again (#5298). All that this header says about an addressed entry holds for a stale one.
#   A fix made in another file, or on other lines, leaves the entry's line in place, and so does a close with no change.
#   So the entry has a real LINE. It pairs only with a finding on that exact line, never
#   with one up to 3 lines away. So a live finding or a new finding next to it can't take its id, its thread and its
#   `addressed` flag (#5173). The exact line is the line the diff moved it to. In the vote of rule 2a it is LINE plus
#   the winning shift. Without --run it is LINE. A finding on the exact line is the closed one flagged again, and it
#   keeps the id. The list may be empty. It comes before --seen, --other and --run.
#   The cost (#5331): a rejected finding that a lens flags again 1 line away gets a new id and is posted a second time.
#   Giving it the old id could hide a live finding behind the `addressed` flag, and that is worse.
#   An addressed entry on a line that an open entry of the same lens id shares pairs with nothing, whatever the ids
#   are. A finding on that line takes the open entry. When another finding has that one, it can take another open entry
#   of the same lens id (without --run the nearest free one, with --run a free one with no line), or it gets a new id.
#   Never the closed id.
#   An addressed entry with an empty LINE pairs with nothing. A bare SAVED_ID has no lens id and no line, so
#   --addressed doesn't change it: rules 2b and 2c still match it by its text.
#   An id and a lens id are slugs, so neither holds `=` or `@`, and the last `@` starts the line. Each
#   --seen ID@LINE is an id this run already printed for PATH, with the line of its finding. Each --other ID is an id
#   that belongs to ANOTHER path: one the state file holds for it, or one this run already printed for it.
#   Each --run LENS@LINE is one finding this run has on PATH, as its lens id and its line: every finding of the run on
#   PATH, this one included, in any order. A finding with no line is `LENS@`. LENS_ID@N must be one of them, or
#   LENS_ID@ for a call with no --line. Rule 2a reads it.
#   --from SHA is the commit the saved run reviewed (`commit_sha` of the review file), --to SHA this run's head
#   (default HEAD), and --repo DIR the checkout that has both (default the current folder). Rule 2a reads them.
#   A known id of PATH may have folder slugs in front, put there by rule 4 on an earlier call. It is read without
#   them too: on src/b/index.ts, `b-index-x` and `src-b-index-x` are read as `index-x`.
#   The answer is the first of rules 1 to 3 that applies, and rule 4 then checks it:
#   A known id is numbered for LENS_ID when it is one of LENS_ID's readings with `-<n>` behind it (`a-x-2` for
#   `a-x`). Rule 3 and rule 4c make such ids, and they share no reading with the lens id they came from.
#   So no NEW id may end in `-<digits>` any other way: rules 3 and 4 build the problem part with the dash before each
#   trailing number group dropped (`missing-http-2` -> `missing-http2`, `missing-tls-1-2` -> `missing-tls12`). The
#   lens's own form is still a reading, so a saved id in the old form (`a-missing-http-2`) keeps matching its finding.
#   The one gap: in a state file written before this rule, a saved old-form `a-x-2` can be read as numbered for a
#   lens id `x` that comes first in the run. That can happen once per such finding: its next id is in the new form.
#   1. A seen id on line N that shares a reading, or is numbered for LENS_ID. Two lenses named one finding two
#      ways, and it keeps one id.
#      On purpose: two real problems on the SAME line whose readings overlap merge into one id within a run. A
#      shared reading on one line is almost always one finding that two lenses saw.
#      A seen id on another line never matches: `env-var-missing` on line 3 and `var-missing` on line 9 share a
#      reading and are two problems.
#   2. A saved id that no seen id took, found in this order:
#      a. An ID=LENS@LINE entry whose LENS (slugged by step 3) is LENS_ID. The text of the id is not read.
#         With --run, the findings of the run with LENS_ID and the entries with LENS_ID and a LINE pair up by the
#         line shift most of them share. A fix commit that adds lines above them moves every finding by the same
#         count, so each keeps its id: run 1 at 10 and 20, run 2 at 16 and 26. The steps:
#           1. Each finding line minus each entry line is a candidate shift.
#           2. For one shift, walk both lists in line order. A finding and an entry pair when the finding is at most
#              3 lines from the entry's line plus the shift. Each is used once, and no two pairs cross.
#           3. The shift with the most pairs wins. A tie goes to the least summed distance of its pairs, then to the
#              smaller shift size, then to the negative shift.
#         So with entries at 10 and 20 and a run at 5, 16 and 26, the shift 6 pairs 16 and 26, and 5 gets a new id.
#         An --addressed entry pairs only with the finding on its line plus the shift. No open entry on another line
#         takes that finding from it. It gives one candidate shift, 0, when a finding is on its own LINE, and that pair counts at shift 0. So with s23 addressed at 23, s60 open at
#         60 and one finding at 23, the shift is 0 and 23 keeps s23. At any other shift its pair counts only when that
#         shift puts every finding of the run with LENS_ID exactly on an entry. So with s10 open at 10, s20 addressed
#         at 20 and a run at 20 and 30, the shift is 10: 20 keeps s10 and 30 keeps s20. Otherwise the open entries
#         alone are counted there. A shift with more pairs than shift 0 wins, and the exact line is then LINE plus
#         that shift. With no candidate the shift is 0.
#         A finding added between two saved ones (10, 15, 20) gets a new id, and the two keep theirs (shift 0).
#         With --from, no vote: `git diff -U0 FROM TO -- :(literal)PATH` moves each entry's line. An entry moves by the lines
#         added minus the lines removed in every hunk that ends above it. An entry on a line the diff removed or
#         changed moves nowhere and pairs with no finding. Then a finding and an entry pair at shift 0: the two
#         nearest each other first (at most 3 lines; a tie goes to the lower finding line, then the lower entry
#         line), then the rest above that pair and the rest below it the same way, so no two pairs cross.
#         An --addressed entry pairs only with a finding on its moved line, and no other pair counts it.
#         So with entries at 23 and 38, a fix on line 23 and a new finding at 52, 38 keeps its id and 52 gets a
#         new one. The vote gave 38 the id of 23. When FROM or TO is not a commit, or PATH is not in FROM, the vote.
#         Every call reads the same --run, so the pairs don't depend on the call order. The run's findings with no
#         line take the open entries with an empty LINE, in the order given: with M such findings, the first M such
#         entries. They never take an entry with a LINE, and with none free they get a new id. A finding with a line
#         left without a pair, or whose entry a seen id took, takes the first free entry with an empty LINE after
#         those M, in the order given.
#         Without --run, the free entry whose LINE is nearest N wins (an --addressed entry only when its LINE is N),
#         a tie goes to the lower LINE, and an entry with an empty LINE, or a call with no N, comes after every entry with a known distance, in the order given.
#         So `x`, `x` and `x-sh` on x.sh at lines 1, 5 and 9 get their run 1 ids back in any call or state file
#         order (#5134: the text rules swapped them).
#      b. A bare saved id (no lens id) that shares a reading. The line is not compared, because lines move between
#         runs. So an id saved before this rule is never renamed.
#      c. When no bare saved id shares a reading: a bare saved id that is numbered for LENS_ID. So an id that rule 3
#         or rule 4c printed on an earlier run is read back, also when the id that forced the number is gone.
#         Without this the finding gets a new id and is posted a second time.
#      An ID=LENS@LINE entry with another lens id is never matched by text: it belongs to the finding of its own
#      lens id, which may come later in the run.
#   3. <file-slug>-<problem> with the longest file part cut. When a seen id took that one, or an ID=LENS@LINE entry
#      holds it, the next reading that is free, and after the last reading the first one with `-2`, `-3` and so on.
#   4. Only an answer of rule 3 is checked, and only when an --other id is the same text. Without this rule the two
#      files' findings have one id: the review file keeps one of them and the other is lost (#5020). The first of
#      these that no --other id and no seen id took is printed:
#        a. the parent folder's slug in front: src/b/index.ts gives `b-index-x`;
#        b. the folder above it too: `src-b-index-x`;
#        c. the first reading with `-2`, `-3` and so on: `index-x-2`.
#      A folder slug is the folder's name by step 3 of file-slug. A path with no folder, or a folder whose slug is
#      empty (`..`), has no a and b. An answer of rule 1 or 2 is printed as it is, whatever --other holds: a saved
#      id is never renamed, and a seen id passed this rule when it was printed.
#
# Exit: 0 printed, 2 usage.
set -euo pipefail

die() { echo "finding-id: $*" >&2; exit 2; }

slug() { # text -> lowercase, runs outside a-z0-9 as one '-', no '-' at the ends
  printf '%s' "$1" | LC_ALL=C tr '[:upper:]' '[:lower:]' | LC_ALL=C tr -c 'a-z0-9' '-' | sed -e 's/--*/-/g' -e 's/^-//' -e 's/-$//'
}

base_name() { # path -> the name after the last '/', trailing '/' dropped
  local p="$1"
  while [ "${p%/}" != "$p" ]; do p="${p%/}"; done
  printf '%s' "${p##*/}"
}

file_slug() { # path -> the file slug
  local b s
  b="$(base_name "$1")"
  case "$b" in
    .*) b="${b#.}" ;;
    *.*) b="${b%.*}" ;;
  esac
  s="$(slug "$b")"
  printf '%s' "${s:-file}"
}

# The -U0 diff of PATH from FROM to TO. Fails when either is not a commit or PATH is not in FROM.
# PATH is read literally, never as a glob: `app/[id]/page.tsx` is not `app/i/page.tsx`.
diff_hunks() {
  git -C "$repo" cat-file -e "$from^{commit}" 2>/dev/null && git -C "$repo" cat-file -e "$to^{commit}" 2>/dev/null &&
    git -C "$repo" cat-file -e "$from:./$path" 2>/dev/null &&
    git -C "$repo" diff --no-ext-diff --no-color -U0 "$from" "$to" -- ":(literal)$path"
}

map_lines() { # hunks, "LINE TAG" lines -> each LINE moved through the hunks, as "LINE TAG"
  # A line the diff removed or changed is left out: its code is gone, and any line given to it could be a live
  # neighbor finding's line, which would then hand that finding this one's id.
  # The entries go through ENVIRON, not -v: BSD awk (macOS) exits 2 on a newline in a -v value (#5342).
  printf '%s\n' "$1" | ENTS="$2" awk '
    # @@ -a,b +c,d @@: old lines a..a+b-1 became d new lines. A missing count is 1; b=0 adds lines after line a.
    /^@@ -/ {
      split($2, o, ","); split($3, n, ",")
      h++; ha[h] = substr(o[1], 2) + 0; hb[h] = (2 in o) ? o[2] + 0 : 1
      hd[h] = (2 in n) ? n[2] + 0 : 1
    }
    END {
      m = split(ENVIRON["ENTS"], e, "\n")
      for (k = 1; k <= m; k++) {
        if (e[k] == "") continue
        split(e[k], f, " "); l = f[1] + 0; net = 0; gone = 0
        for (x = 1; x <= h; x++) {
          end = hb[x] == 0 ? ha[x] : ha[x] + hb[x] - 1
          if (hb[x] > 0 && l >= ha[x] && l <= end) { gone = 1; break }
          if (l > end) net += hd[x] - hb[x]
        }
        if (!gone) print (l + net) " " f[2]
      }
    }'
}

[ $# -ge 1 ] || die "need a subcommand: file-slug PATH | map PATH LINE [--from SHA] [--to SHA] [--repo DIR] | id PATH LENS_ID [--line N] [SAVED_ID[=LENS@[LINE|-]]...] [--addressed ID...] [--seen ID@LINE...] [--other ID...] [--run LENS@[LINE]...] [--from SHA [--to SHA] [--repo DIR]]"
cmd="$1"; shift
case "$cmd" in
  file-slug)
    [ $# -eq 1 ] && [ -n "$1" ] || die "usage: finding-id.sh file-slug PATH"
    file_slug "$1"; echo
    ;;
  map)
    usage="usage: finding-id.sh map PATH LINE [--from SHA] [--to SHA] [--repo DIR]"
    [ $# -ge 2 ] && [ -n "$1" ] || die "$usage"
    path="$1" line="$2" from="" to=HEAD repo=.; shift 2
    case "$line" in "" | *[!0-9]*) die "$usage" ;; esac
    while [ $# -gt 0 ]; do
      case "$1" in
        --from) [ $# -ge 2 ] || die "$usage"; from="$2"; shift ;;
        --to) [ $# -ge 2 ] && [ -n "$2" ] || die "$usage"; to="$2"; shift ;;
        --repo) [ $# -ge 2 ] && [ -n "$2" ] || die "$usage"; repo="$2"; shift ;;
        *) die "$usage" ;;
      esac
      shift
    done
    if [ -n "$from" ] && hunks="$(diff_hunks)"; then
      moved="$(map_lines "$hunks" "$line x")"
      printf '%s\n' "${moved%% *}"
    else
      printf '%s\n' "$line"
    fi
    ;;
  id)
    usage="usage: finding-id.sh id PATH LENS_ID [--line N] [SAVED_ID[=LENS@[LINE|-]]...] [--addressed ID...] [--seen ID@LINE...] [--other ID...] [--run LENS@[LINE]...] [--from SHA [--to SHA] [--repo DIR]]"
    [ $# -ge 2 ] && [ -n "$1" ] && [ -n "$2" ] || die "$usage"
    path="$1" lens="$(slug "$2")"; shift 2
    line="" saved="" lensed="" gone="" addr="" seen="" other="" run="" from="" to=HEAD repo=. mode=saved
    while [ $# -gt 0 ]; do
      case "$1" in
        --line) [ $# -ge 2 ] || die "$usage"; line="$2"; shift ;;
        --from) [ $# -ge 2 ] && [ -n "$2" ] || die "$usage"; from="$2"; shift ;;
        --to) [ $# -ge 2 ] && [ -n "$2" ] || die "$usage"; to="$2"; shift ;;
        --repo) [ $# -ge 2 ] && [ -n "$2" ] || die "$usage"; repo="$2"; shift ;;
        --addressed) mode=addressed ;;
        --seen) mode=seen ;;
        --other) mode=other ;;
        --run) mode=run ;;
        "") ;;
        *) case "$mode" in
            seen) seen="$seen$1
" ;;
            addressed) addr="$addr$1
" ;;
            other) other="$other${1%@*}
" ;;
            run) case "$1" in *@*) ;; *) die "$usage" ;; esac
              run="$run$(slug "${1%@*}")@${1##*@}
" ;;
            *) case "$1" in
                *=*@-) gone="$gone${1%%=*}
" ;; # ID=LENS@-: a line a fix removed. Taken, never paired
                *=*@*) lensed="$lensed$1
" ;; # ID=LENS@LINE (#5134): rule 2a reads it, the text rules never do
                *=*) die "$usage" ;;
                *) saved="$saved$1
" ;;
              esac ;;
          esac ;;
      esac
      shift
    done
    [ -n "$lens" ] || die "LENS_ID has no letter or digit"
    if [ -n "$run" ]; then
      case "$line" in *[!0-9]*) die "--run needs a number for --line" ;; esac
      case "
$run" in *"
$lens@$line
"*) ;; *) die "--run must name this finding, $lens@$line" ;; esac
    fi
    name="$(base_name "$path")"
    fs="$(file_slug "$path")"
    whole="$(slug "$name")"
    noext=""
    # The slugs of the two folders above the file, nearest first. Empty when the path has no such folder.
    dir="$path" up1="" up2=""
    while [ "${dir%/}" != "$dir" ]; do dir="${dir%/}"; done
    case "$dir" in
      */*)
        dir="${dir%/*}"
        up1="$(slug "$(base_name "$dir")")"
        case "$dir" in
          */*) [ -n "$up1" ] && up2="$(slug "$(base_name "${dir%/*}")")" ;;
        esac
        ;;
    esac
    case "$name" in
      .*) # A dotfile: the leading dot is not an extension cut. `.a.b.c` gives a-b-c, a-b and a.
        bare="${name#.}"
        noext="$(slug "${bare%.*}")"
        stem="$(slug "${bare%%.*}")"
        ;;
      *) stem="$(slug "${name%%.*}")" ;;
    esac
    problem_form() { # problem [new] -> the problem as it is, or with `new`: each trailing `-<digits>` loses its dash
      local p="$1" n
      if [ "${2:-}" = new ]; then
        while :; do
          case "$p" in
            ?*-[0-9]*)
              n="${p##*-}"
              case "$n" in *[!0-9]*) break ;; *) p="${p%-*}$n" ;; esac
              ;;
            *) break ;;
          esac
        done
      fi
      printf '%s' "$p"
    }
    # Longest first: `whole` starts with `fs`, `fs` with `noext` (a dotfile only) and `noext` with `stem`.
    readings() { # lens id [new] -> one id per reading, a line each: every file part it starts with cut, then nothing cut
      local part
      for part in "$whole" "$fs" "$noext" "$stem"; do
        [ -n "$part" ] || continue
        case "$1" in
          "$part"-?*) printf '%s\n' "$fs-$(problem_form "${1#"$part"-}" "${2:-}")" ;;
        esac
      done
      printf '%s\n' "$fs-$(problem_form "$1" "${2:-}")"
    }
    known_readings() { # finished id -> its own readings, and those of each lens id it could have come from
      local part from problem
      printf '%s\n' "$1"
      readings "$1"
      for part in "$whole" "$fs" "$noext" "$stem"; do
        [ -n "$part" ] || continue
        case "$1" in
          "$part"-?*) problem="${1#"$part"-}" ;;
          *) continue ;;
        esac
        readings "$problem"
        for from in "$whole" "$fs" "$noext" "$stem"; do
          [ -n "$from" ] && readings "$from-$problem"
        done
      done
    }
    known_all() { # finished id of this path -> known_readings of it, and of it without the folder slugs of rule 4
      local pre
      known_readings "$1"
      for pre in "$up1" "${up2:+$up2-$up1}"; do
        [ -n "$pre" ] || continue
        case "$1" in
          "$pre-$fs"-?*) known_readings "${1#"$pre"-}" ;;
        esac
      done
    }
    # `fresh` holds the readings in the new form, the only form rule 3 and rule 4 build. `mine` holds the readings as
    # the lens wrote them, then the fresh ones that differ, so a saved id in either form still shares a reading.
    fresh="$(readings "$lens" new)"
    mine="$(readings "$lens")"
    while IFS= read -r r; do
      case "
$mine
" in
        *"
$r
"*) ;;
        *) mine="$mine
$r" ;;
      esac
    done <<EOF2
$fresh
EOF2
    shares() { # finished id -> 0 when one of its readings is one of this lens id's
      local r
      while IFS= read -r r; do
        case "
$mine
" in
          *"
$r
"*) return 0 ;;
        esac
      done <<EOF2
$(known_all "$1")
EOF2
      return 1
    }
    numbered() { # finished id -> 0 when it is one of this lens id's readings with `-<n>` behind it
      local r n
      while IFS= read -r r; do
        case "$1" in
          "$r"-[0-9]*)
            n="${1#"$r"-}"
            case "$n" in *[!0-9]*) ;; *) return 0 ;; esac
            ;;
        esac
      done <<EOF2
$mine
EOF2
      return 1
    }
    taken=""
    while IFS= read -r entry; do
      [ -n "$entry" ] || continue
      case "$entry" in
        *@*) id="${entry%@*}" at="${entry##*@}" ;;
        *) id="$entry" at="" ;;
      esac
      if [ -n "$line" ] && [ "$at" = "$line" ] && { shares "$id" || numbered "$id"; }; then printf '%s\n' "$id"; exit 0; fi
      taken="$taken$id
"
    done <<EOF2
$seen
EOF2
    taken="$taken$gone" # a gone entry's id is never printed again
    free() { # id -> 0 when no seen id took it
      case "
$taken" in
        *"
$1
"*) return 1 ;;
      esac
      return 0
    }
    addressed() { # id -> 0 when --addressed names it
      case "
$addr" in
        *"
$1
"*) return 0 ;;
      esac
      return 1
    }
    # An addressed entry on a line that an open entry of this lens id shares is out: its id is taken, and no rule below
    # reads it. A finding on that line takes the open entry or gets a new id, never the closed one (#5331).
    openat=" " kept=""
    while IFS= read -r entry; do
      rest="${entry#*=}"
      if ! addressed "${entry%%=*}" && [ "$(slug "${rest%@*}")" = "$lens" ]; then openat="$openat${rest##*@} "; fi
    done <<EOF2
$lensed
EOF2
    while IFS= read -r entry; do
      rest="${entry#*=}"
      case "$openat" in
        *" ${rest##*@} "*) if addressed "${entry%%=*}" && [ "$(slug "${rest%@*}")" = "$lens" ]; then taken="$taken${entry%%=*}
"; continue; fi ;;
      esac
      kept="$kept$entry
"
    done <<EOF2
$lensed
EOF2
    lensed="$kept"
    # Rule 2a with --run: pair this lens id's findings and entries by the line shift most of them share.
    # The run's findings of this lens id with no line. They take the first that many entries with no line, in the
    # order given, and a finding with a line never takes one of those.
    nolines=0
    if [ -n "$run" ]; then nolines="$(printf '%s' "$run" | grep -c -x -F -- "$lens@" || true)"; fi
    if [ -n "$run" ] && [ -n "$line" ]; then
      peers="$(printf '%s' "$run" | sed -n "s/^$lens@\([0-9][0-9]*\)\$/\1/p" | sort -n)"
      ents="$(printf '%s' "$lensed" | while IFS= read -r entry; do
        [ -n "$entry" ] || continue
        rest="${entry#*=}" at="${rest##*@}"
        case "$at" in ("" | *[!0-9]*) continue ;; esac
        if [ "$(slug "${rest%@*}")" = "$lens" ]; then printf '%s %s\n' "$at" "${entry%%=*}"; fi
      done | sort -n -k1,1)"
      # With --from: each entry's line moved through the diff from the saved run's commit to this head. An entry on a
      # line the diff removed or changed is dropped here. No diff (an unknown commit, or no PATH at --from): the vote.
      hunks="" mapped=""
      if [ -n "$from" ] && hunks="$(diff_hunks)"; then
        mapped=1
        ents="$(map_lines "$hunks" "$ents" | sort -n -k1,1)"
      fi
      # ea[j] is 1 for an entry --addressed names. Such an entry pairs only with a finding on its exact line (#5173).
      ents="$(printf '%s\n' "$ents" | while read -r at id; do
        [ -n "$id" ] || continue
        if addressed "$id"; then printf '%s 1 %s\n' "$at" "$id"; else printf '%s 0 %s\n' "$at" "$id"; fi
      done | sort -k1,1n -k3,3)"
      # shellcheck disable=SC2206,SC2207 # numbers and slugs, no glob characters
      pl=($peers) el=($(printf '%s\n' "$ents" | cut -d' ' -f1)) ea=($(printf '%s\n' "$ents" | cut -d' ' -f2)) ei=($(printf '%s\n' "$ents" | cut -d' ' -f3))
      np=${#pl[@]} ne=${#el[@]}
      # The offset vote. Each finding line minus each entry line is a candidate shift d. For one d, walk both lists in
      # line order: a finding and an entry pair when the finding is at most 3 lines from the entry's line plus d, and
      # otherwise the lower of the two is skipped. Each is used once and no two pairs cross. The d with the most pairs
      # wins; a tie goes to the least summed distance, then the smaller |d|, then the smaller d. An addressed entry
      # gives one candidate, d = 0, and only when a finding is on its own line. That exact pair counts at d = 0 (a fixed
      # finding flagged again in a file that didn't move). At any other d it counts only when d puts every finding
      # exactly on an entry (the whole file moved by d). Otherwise the open entries alone are counted there.
      vote() { # d -> "count distance", and pair[finding index] = entry index for that d
        local d=$1 i=0 j=0 n=0 dist=0 ex=0 g x hit # ex: the addressed pairs at a d other than 0
        pair=()
        while [ "$i" -lt "$np" ] && [ "$j" -lt "$ne" ]; do
          g=$((pl[i] - el[j] - d))
          if [ "${ea[j]}" = 1 ]; then
            # An addressed entry pairs only with the finding on its line plus d. That pair counts in n at d = 0 and
            # in ex at any other d.
            # A finding above that line in the file is skipped when the exact one comes later. Else the entry is
            # skipped.
            if [ "$g" -eq 0 ]; then
              if [ "$d" -eq 0 ]; then n=$((n + 1)); else ex=$((ex + 1)); fi
              pair[i]=$j i=$((i + 1)) j=$((j + 1)); continue
            fi
            hit="" x=$((i + 1))
            while [ "$g" -lt 0 ] && [ "$x" -lt "$np" ] && [ $((pl[x] - el[j] - d)) -le 0 ]; do
              if [ $((pl[x] - el[j] - d)) -eq 0 ]; then hit=1; break; fi
              x=$((x + 1))
            done
            if [ -n "$hit" ]; then i=$((i + 1)); else j=$((j + 1)); fi
            continue
          fi
          if [ "$g" -ge -3 ] && [ "$g" -le 3 ]; then
            # A finding on the exact line of a later addressed entry is that entry's: this open one, up to 3 lines
            # away, is skipped.
            hit="" x=$((j + 1))
            while [ "$g" -gt 0 ] && [ "$x" -lt "$ne" ] && [ $((pl[i] - el[x] - d)) -ge 0 ]; do
              if [ "${ea[x]}" = 1 ] && [ $((pl[i] - el[x] - d)) -eq 0 ]; then hit=1; break; fi
              x=$((x + 1))
            done
            if [ -n "$hit" ]; then j=$((j + 1)); continue; fi
            pair[i]=$j n=$((n + 1)) dist=$((dist + (g < 0 ? -g : g))) i=$((i + 1)) j=$((j + 1))
          elif [ "$g" -lt 0 ]; then i=$((i + 1))
          else j=$((j + 1))
          fi
        done
        # Every finding is exactly on an entry at this d: the addressed pairs count too.
        if [ "$dist" -eq 0 ] && [ $((n + ex)) -eq "$np" ]; then n=$((n + ex)); fi
        printf '%s %s' "$n" "$dist"
      }
      best="" best_n=-1 best_dist=0 i=0
      [ -z "$mapped" ] || np=0 # the diff moved the lines: pair at shift 0 below, no vote
      while [ "$i" -lt "$np" ]; do
        j=0
        while [ "$j" -lt "$ne" ]; do
          # An addressed entry gives no candidate shift but 0, for a finding on its own line.
          if [ "${ea[j]}" = 1 ] && [ "${pl[i]}" -ne "${el[j]}" ]; then j=$((j + 1)); continue; fi
          d=$((pl[i] - el[j])) r="$(vote "$d")"
          n="${r% *}" dist="${r#* }" ad=$((d < 0 ? -d : d)) bd=$((best < 0 ? -best : best))
          if [ "$n" -gt "$best_n" ] || { [ "$n" -eq "$best_n" ] && { [ "$dist" -lt "$best_dist" ] ||
            { [ "$dist" -eq "$best_dist" ] && { [ "$ad" -lt "$bd" ] || { [ "$ad" -eq "$bd" ] && [ "$d" -lt "$best" ]; }; }; }; }; }; then
            best=$d best_n=$n best_dist=$dist
          fi
          j=$((j + 1))
        done
        i=$((i + 1))
      done
      pair=()
      # No candidate (every entry is addressed and no finding is on an entry's line): shift 0, where nothing pairs.
      if [ -z "$best" ] && [ "$np" -gt 0 ] && [ "$ne" -gt 0 ]; then best=0; fi
      if [ -n "$best" ]; then vote "$best" >/dev/null; fi
      if [ -n "$mapped" ]; then
        # Shift 0, in two steps. First a finding on the very line of a free moved entry is pinned to it, in line order,
        # each finding and entry once: a carried entry whose fix left its line in place can't take a neighbor's id
        # (#5173: saved 20 and 23, 23 fixed elsewhere, findings at 19 and 20 gave 20 the 23 entry's id).
        # Then each gap between two pins gets the non-crossing pairing of its findings and entries, each pair at most
        # 3 lines apart, with the most pairs, then the least summed distance. No pair crosses a pin. An addressed entry
        # is in the first step only: off its exact line it pairs with nothing. Nearest-pair-first
        # is not enough: saved 12 and 14 with findings at 10 and 13 would pair 13 with 12 and leave 10 alone.
        np=${#pl[@]}
        # gap I0 I1 J0 J1: the most-pairs pairing of findings I0..I1-1 and entries J0..J1-1. sc[i,j] is the best score
        # of findings i.. and entries j.. (pairs x K minus distance). The walk from the top line pairs when that keeps
        # the best score, and else skips the entry before the finding, so a tie goes to the lower finding line, then
        # the lower entry.
        gap() {
          local i0=$1 i1=$2 j0=$3 j1=$4 K=100000 w=$(($4 + 1)) i j v a b c g
          local -a sc=()
          i=$i1
          while [ "$i" -ge "$i0" ]; do
            j=$j1
            while [ "$j" -ge "$j0" ]; do
              v=0
              if [ "$i" -lt "$i1" ] && [ "$j" -lt "$j1" ]; then
                a=${sc[(i + 1) * w + j]} b=${sc[i * w + j + 1]}
                v=$((a > b ? a : b))
                g=$((pl[i] - el[j])) && g=${g#-}
                if [ "$g" -le 3 ] && [ "${ea[j]}" = 0 ]; then c=$((K - g + sc[(i + 1) * w + j + 1])) && v=$((c > v ? c : v)); fi
              fi
              sc[i * w + j]=$v
              j=$((j - 1))
            done
            i=$((i - 1))
          done
          i=$i0 j=$j0
          while [ "$i" -lt "$i1" ] && [ "$j" -lt "$j1" ]; do
            g=$((pl[i] - el[j])) && g=${g#-} v=${sc[i * w + j]}
            if [ "$g" -le 3 ] && [ "${ea[j]}" = 0 ] && [ $((K - g + sc[(i + 1) * w + j + 1])) -eq "$v" ]; then
              pair[i]=$j i=$((i + 1)) j=$((j + 1))
            elif [ "${sc[i * w + j + 1]}" -eq "$v" ]; then j=$((j + 1))
            else i=$((i + 1))
            fi
          done
        }
        # An entry that an earlier call of this run took is pinned too, or the pairs would depend on the call order (#5413).
        i=0 j=0 pi=0 pj=0
        while [ "$i" -lt "$np" ] && [ "$j" -lt "$ne" ]; do
          if [ "${pl[i]}" -lt "${el[j]}" ]; then i=$((i + 1))
          elif [ "${pl[i]}" -gt "${el[j]}" ]; then j=$((j + 1))
          else
            gap "$pi" "$i" "$pj" "$j"
            pair[i]=$j i=$((i + 1)) j=$((j + 1)) pi=$i pj=$j
          fi
        done
        gap "$pi" "$np" "$pj" "$ne"
      fi
      k=0
      while [ "$k" -lt "$np" ]; do
        if [ "${pl[k]}" = "$line" ] && [ -n "${pair[k]:-}" ] && free "${ei[${pair[k]}]}"; then
          printf '%s\n' "${ei[${pair[k]}]}"; exit 0
        fi
        k=$((k + 1))
      done
    fi
    # Rule 2a: the free entry with this lens id whose line is nearest N; a tie goes to the lower line, and an entry
    # with no line (or a call with no N) comes after every entry with a known distance, in the order given. With
    # --run, only the entries with no line are left to pick from here: a finding with no line takes one of the first
    # `nolines` of them, and a finding with a line one of the rest.
    pick="" pick_d="" pick_at="" k=0
    while IFS= read -r entry; do
      [ -n "$entry" ] || continue
      id="${entry%%=*}" rest="${entry#*=}"
      at="${rest##*@}"
      [ "$(slug "${rest%@*}")" = "$lens" ] || continue
      if addressed "$id"; then
        [ -n "$at" ] && [ "$at" = "$line" ] || continue # an addressed entry: its exact line only, and never counted in k
      fi
      if [ -n "$run" ]; then
        [ -z "$at" ] || continue
        k=$((k + 1))
        if [ -z "$line" ]; then [ "$k" -le "$nolines" ] || continue; else [ "$k" -gt "$nolines" ] || continue; fi
      fi
      free "$id" || continue
      d=""
      case "$line:$at" in
        *[!0-9:]* | :* | *:) ;;
        *) if [ "$at" -ge "$line" ]; then d=$((at - line)); else d=$((line - at)); fi ;;
      esac
      if [ -z "$pick" ]; then pick="$id" pick_d="$d" pick_at="$at"; continue; fi
      [ -n "$d" ] || continue
      if [ -z "$pick_d" ] || [ "$d" -lt "$pick_d" ] || { [ "$d" -eq "$pick_d" ] && [ "$at" -lt "$pick_at" ]; }; then
        pick="$id" pick_d="$d" pick_at="$at"
      fi
    done <<EOF2
$lensed
EOF2
    if [ -n "$pick" ]; then printf '%s\n' "$pick"; exit 0; fi
    # An entry with a lens id belongs to the finding of that lens id: no later rule gives its id to this finding.
    while IFS= read -r entry; do
      [ -n "$entry" ] && taken="$taken${entry%%=*}
"
    done <<EOF2
$lensed
EOF2
    while IFS= read -r known; do
      [ -n "$known" ] || continue
      if free "$known" && shares "$known"; then printf '%s\n' "$known"; exit 0; fi
    done <<EOF2
$saved
EOF2
    while IFS= read -r known; do
      [ -n "$known" ] || continue
      if free "$known" && numbered "$known"; then printf '%s\n' "$known"; exit 0; fi
    done <<EOF2
$saved
EOF2
    first="${fresh%%
*}" answer=""
    while IFS= read -r r; do
      if free "$r"; then answer="$r"; break; fi
    done <<EOF2
$fresh
EOF2
    if [ -z "$answer" ]; then
      n=2
      while ! free "$first-$n"; do n=$((n + 1)); done
      answer="$first-$n"
    fi
    open() { # id -> 0 when no seen id and no id of another path took it
      case "
$other" in
        *"
$1
"*) return 1 ;;
      esac
      free "$1"
    }
    if ! open "$answer"; then # rule 4: `answer` is free of seen ids, so another path holds it
      for pre in "$up1" "${up2:+$up2-$up1}"; do
        [ -n "$pre" ] || continue
        if open "$pre-$answer"; then printf '%s\n' "$pre-$answer"; exit 0; fi
      done
      n=2
      while ! open "$first-$n"; do n=$((n + 1)); done
      answer="$first-$n"
    fi
    printf '%s\n' "$answer"
    ;;
  *) die "unknown subcommand: $cmd" ;;
esac
