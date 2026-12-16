#!/usr/bin/env bash
# finding-id.sh: the file part of a review finding id, computed from the path so that every run gives the same id.
#
# A finding id is <file-slug>-<problem-slug>. The lens writes the problem part; this script owns the file part.
#
# Usage: finding-id.sh file-slug PATH
#        finding-id.sh id PATH LENS_ID [KNOWN_ID...]
#
# file-slug PATH prints the file slug. The one rule:
#   1. Take the base name (the text after the last `/`; a trailing `/` is dropped first).
#   2. A dotfile (the name starts with `.`) loses that dot and keeps the rest: `.env.example` is `env.example`.
#      Any other name loses its last extension only, the text from its last `.`: `a.test.sh` is `a.test`.
#   3. Lowercase it. Each run of characters outside a-z and 0-9 becomes one `-`. Drop a `-` at either end.
#   4. Nothing left (a name of punctuation only): the slug is `file`.
#   a.test.sh -> a-test, a.g.cs -> a-g, .env.example -> env-example, Foo_Bar.cs -> foo-bar, dir/x.y.z.md -> x-y-z
#
# id PATH LENS_ID [KNOWN_ID...] prints the id to store for a lens finding on PATH.
#   LENS_ID is slugged by step 3. A lens may have put a file part in front of the problem, and it may have read
#   "file name" several ways: the whole name slugged (a-test-sh), the file slug (a-test), the name up to its first
#   `.` (a). A dotfile is read without its leading dot, and one more way: without its last extension, so
#   `.eslintrc.json` is eslintrc-json or eslintrc and `.env.example` is env-example or env.
#   The text alone can't say which reading is right: on `.env.example`, `env-var-missing` is the problem
#   `env-var-missing` or the file part `env` and the problem `var-missing`. So a LENS_ID has a set of readings: one
#   id <file-slug>-<problem> per file part it starts with, and one with nothing cut.
#   KNOWN_ID are the ids the state file already holds for PATH, and the ids this run already printed for PATH. A
#   known id is the same finding when it shares a reading with LENS_ID. A known id is a finished id, so its readings
#   are its own, and those of each lens id that it could have come from (its problem alone, or behind any file part).
#   The first known id that matches is printed as it is: an id saved before this rule is never renamed, and two
#   lenses that name one finding two ways get one id, in either order.
#   No known id matches: the longest file part is cut, and <file-slug>-<problem> is printed.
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

[ $# -ge 1 ] || die "need a subcommand: file-slug PATH | id PATH LENS_ID [KNOWN_ID...]"
cmd="$1"; shift
case "$cmd" in
  file-slug)
    [ $# -eq 1 ] && [ -n "$1" ] || die "usage: finding-id.sh file-slug PATH"
    file_slug "$1"; echo
    ;;
  id)
    [ $# -ge 2 ] && [ -n "$1" ] && [ -n "$2" ] || die "usage: finding-id.sh id PATH LENS_ID [KNOWN_ID...]"
    path="$1" lens="$(slug "$2")"; shift 2
    [ -n "$lens" ] || die "LENS_ID has no letter or digit"
    name="$(base_name "$path")"
    fs="$(file_slug "$path")"
    whole="$(slug "$name")"
    noext=""
    case "$name" in
      .*) # A dotfile: the leading dot is not an extension cut. `.a.b.c` gives a-b-c, a-b and a.
        bare="${name#.}"
        noext="$(slug "${bare%.*}")"
        stem="$(slug "${bare%%.*}")"
        ;;
      *) stem="$(slug "${name%%.*}")" ;;
    esac
    # Longest first: `whole` starts with `fs`, `fs` with `noext` (a dotfile only) and `noext` with `stem`.
    readings() { # lens id -> one id per reading, a line each: every file part it starts with cut, then nothing cut
      local part
      for part in "$whole" "$fs" "$noext" "$stem"; do
        [ -n "$part" ] || continue
        case "$1" in
          "$part"-?*) printf '%s\n' "$fs-${1#"$part"-}" ;;
        esac
      done
      printf '%s\n' "$fs-$1"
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
    mine="$(readings "$lens")"
    for known in "$@"; do
      [ -n "$known" ] || continue
      while IFS= read -r r; do
        case "
$mine
" in
          *"
$r
"*) printf '%s\n' "$known"; exit 0 ;;
        esac
      done <<EOF2
$(known_readings "$known")
EOF2
    done
    printf '%s\n' "$mine" | head -n 1
    ;;
  *) die "unknown subcommand: $cmd" ;;
esac
