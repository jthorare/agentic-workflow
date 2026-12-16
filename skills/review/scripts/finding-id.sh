#!/usr/bin/env bash
# finding-id.sh: the file part of a review finding id, computed from the path so that every run gives the same id.
#
# A finding id is <file-slug>-<problem-slug>. The lens writes the problem part; this script owns the file part.
# Two files with one base name (src/a/index.ts, src/b/index.ts) have one file slug. The second of them to get an id
# for the same problem gets its folder in front: <folder-slug>-<file-slug>-<problem-slug> (rule 4 of `id`).
#
# Usage: finding-id.sh file-slug PATH
#        finding-id.sh id PATH LENS_ID [--line N] [SAVED_ID[=LENS@LINE]...] [--seen ID@LINE...] [--other ID...] [--run LENS@LINE...]
#
# file-slug PATH prints the file slug. The one rule:
#   1. Take the base name (the text after the last `/`; a trailing `/` is dropped first).
#   2. A dotfile (the name starts with `.`) loses that dot and keeps the rest: `.env.example` is `env.example`.
#      Any other name loses its last extension only, the text from its last `.`: `a.test.sh` is `a.test`.
#   3. Lowercase it. Each run of characters outside a-z and 0-9 becomes one `-`. Drop a `-` at either end.
#   4. Nothing left (a name of punctuation only): the slug is `file`.
#   a.test.sh -> a-test, a.g.cs -> a-g, .env.example -> env-example, Foo_Bar.cs -> foo-bar, dir/x.y.z.md -> x-y-z
#
# id PATH LENS_ID [--line N] [SAVED_ID[=LENS@LINE]...] [--seen ID@LINE...] [--other ID...] [--run LENS@LINE...] prints the id to store for a lens finding on PATH.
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
#   review file saved beside it and the `line` of its finding. LINE may be empty (`ID=LENS@`) when the line was null.
#   An id and a lens id are slugs, so neither holds `=` or `@`, and the last `@` starts the line. Each
#   --seen ID@LINE is an id this run already printed for PATH, with the line of its finding. Each --other ID is an id
#   that belongs to ANOTHER path: one the state file holds for it, or one this run already printed for it.
#   Each --run LENS@LINE is one finding this run has on PATH, as its lens id and its line: every finding of the run on
#   PATH, this one included, in any order. It needs --line, and LENS_ID@N must be one of them. Rule 2a reads it.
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
#         With --run, the findings of the run with LENS_ID and the entries with LENS_ID and a LINE pair up in line
#         order: the 1st finding by line with the 1st entry by line, and so on. A fix commit that adds lines above
#         them moves every finding by the same count, so each keeps its id: run 1 at 10 and 20, run 2 at 16 and 26.
#         When the two counts differ, the pairs are the ones in line order whose line distances add up to the least,
#         so a finding added between two saved ones gets a new id and the two keep theirs. A tie pairs the lower lines.
#         Every call reads the same --run, so the pairs don't depend on the call order. A finding left without a
#         pair, or whose entry a seen id took, takes the first free entry with an empty LINE, in the order given.
#         Without --run, the free entry whose LINE is nearest N wins, a tie goes to the lower LINE, and an entry with
#         an empty LINE, or a call with no N, comes after every entry with a known distance, in the order given.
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

[ $# -ge 1 ] || die "need a subcommand: file-slug PATH | id PATH LENS_ID [--line N] [SAVED_ID[=LENS@LINE]...] [--seen ID@LINE...] [--other ID...] [--run LENS@LINE...]"
cmd="$1"; shift
case "$cmd" in
  file-slug)
    [ $# -eq 1 ] && [ -n "$1" ] || die "usage: finding-id.sh file-slug PATH"
    file_slug "$1"; echo
    ;;
  id)
    usage="usage: finding-id.sh id PATH LENS_ID [--line N] [SAVED_ID[=LENS@LINE]...] [--seen ID@LINE...] [--other ID...] [--run LENS@LINE...]"
    [ $# -ge 2 ] && [ -n "$1" ] && [ -n "$2" ] || die "$usage"
    path="$1" lens="$(slug "$2")"; shift 2
    line="" saved="" lensed="" seen="" other="" run="" mode=saved
    while [ $# -gt 0 ]; do
      case "$1" in
        --line) [ $# -ge 2 ] || die "$usage"; line="$2"; shift ;;
        --seen) mode=seen ;;
        --other) mode=other ;;
        --run) mode=run ;;
        "") ;;
        *) case "$mode" in
            seen) seen="$seen$1
" ;;
            other) other="$other${1%@*}
" ;;
            run) case "$1" in *@*) ;; *) die "$usage" ;; esac
              run="$run$(slug "${1%@*}")@${1##*@}
" ;;
            *) case "$1" in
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
      case "$line" in "" | *[!0-9]*) die "--run needs --line N" ;; esac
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
    free() { # id -> 0 when no seen id took it
      case "
$taken" in
        *"
$1
"*) return 1 ;;
      esac
      return 0
    }
    # Rule 2a with --run: pair this lens id's findings and entries in line order, the least summed distance.
    if [ -n "$run" ]; then
      peers="$(printf '%s' "$run" | sed -n "s/^$lens@//p" | sort -n)"
      ents="$(printf '%s' "$lensed" | while IFS= read -r entry; do
        [ -n "$entry" ] || continue
        rest="${entry#*=}" at="${rest##*@}"
        case "$at" in "" | *[!0-9]*) continue ;; esac
        if [ "$(slug "${rest%@*}")" = "$lens" ]; then printf '%s %s\n' "$at" "${entry%%=*}"; fi
      done | sort -n -k1,1)"
      # shellcheck disable=SC2206,SC2207 # numbers and slugs, no glob characters
      pl=($peers) el=($(printf '%s\n' "$ents" | cut -d' ' -f1)) ei=($(printf '%s\n' "$ents" | cut -d' ' -f2))
      np=${#pl[@]} ne=${#el[@]}
      # The shorter list is S, matched whole into the longer list L in order: c[i*(nl+1)+j] is the least cost of
      # S[0..i) into L[0..j). The walk back skips L[j-1] on a tie, so a tie pairs the lower lines.
      if [ "$np" -le "$ne" ]; then ns=$np nl=$ne; else ns=$ne nl=$np; fi
      sv() { if [ "$np" -le "$ne" ]; then printf '%s' "${pl[$1]}"; else printf '%s' "${el[$1]}"; fi; }
      lv() { if [ "$np" -le "$ne" ]; then printf '%s' "${el[$1]}"; else printf '%s' "${pl[$1]}"; fi; }
      c=() i=0
      while [ "$i" -le "$ns" ]; do
        j=0
        while [ "$j" -le "$nl" ]; do
          if [ "$i" -eq 0 ]; then c[j]=0
          elif [ "$j" -ge "$i" ]; then
            a="$(sv $((i - 1)))" b="$(lv $((j - 1)))"
            d=$((a - b)); [ "$d" -ge 0 ] || d=$((-d))
            t=$((c[(i - 1) * (nl + 1) + j - 1] + d))
            if [ "$j" -gt "$i" ] && [ "${c[i * (nl + 1) + j - 1]}" -le "$t" ]; then t="${c[i * (nl + 1) + j - 1]}"; fi
            c[i * (nl + 1) + j]=$t
          fi
          j=$((j + 1))
        done
        i=$((i + 1))
      done
      pair=() i=$ns j=$nl # pair[peer index] = entry index
      while [ "$i" -gt 0 ]; do
        if [ "$j" -gt "$i" ] && [ "${c[i * (nl + 1) + j - 1]}" -eq "${c[i * (nl + 1) + j]}" ]; then j=$((j - 1)); continue; fi
        if [ "$np" -le "$ne" ]; then pair[i - 1]=$((j - 1)); else pair[j - 1]=$((i - 1)); fi
        i=$((i - 1)) j=$((j - 1))
      done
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
    # --run, only the entries with no line are left to pick from here.
    pick="" pick_d="" pick_at=""
    while IFS= read -r entry; do
      [ -n "$entry" ] || continue
      id="${entry%%=*}" rest="${entry#*=}"
      at="${rest##*@}"
      if [ "$(slug "${rest%@*}")" != "$lens" ] || ! free "$id"; then continue; fi
      if [ -n "$run" ] && [ -n "$at" ]; then continue; fi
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
