#!/usr/bin/env bash
# finding-id.sh: the file part of a review finding id, computed from the path so that every run gives the same id.
#
# A finding id is <file-slug>-<problem-slug>. The lens writes the problem part; this script owns the file part.
#
# Usage: finding-id.sh file-slug PATH
#        finding-id.sh id PATH LENS_ID [SAVED_ID...]
#
# file-slug PATH prints the file slug. The one rule:
#   1. Take the base name (the text after the last `/`; a trailing `/` is dropped first).
#   2. A dotfile (the name starts with `.`) loses that dot and keeps the rest: `.env.example` is `env.example`.
#      Any other name loses its last extension only, the text from its last `.`: `a.test.sh` is `a.test`.
#   3. Lowercase it. Each run of characters outside a-z and 0-9 becomes one `-`. Drop a `-` at either end.
#   4. Nothing left (a name of punctuation only): the slug is `file`.
#   a.test.sh -> a-test, a.g.cs -> a-g, .env.example -> env-example, Foo_Bar.cs -> foo-bar, dir/x.y.z.md -> x-y-z
#
# id PATH LENS_ID [SAVED_ID...] prints the id to store for a lens finding on PATH.
#   The problem part is LENS_ID, slugged by step 3, minus the file part the lens put in front of it. A lens may have
#   read "file name" several ways, so the longest match of these is cut: the whole name slugged (a-test-sh), the file
#   slug (a-test), the name up to its first `.` (a). A dotfile is read without its leading dot, and one more way:
#   without its last extension. `.eslintrc.json` is cut as eslintrc-json or eslintrc, `.env.example` as env-example
#   or env. No match: the whole LENS_ID is the problem part.
#   The answer is <file-slug>-<problem>. SAVED_ID are the ids the state file already holds for PATH. One of them that
#   is the same problem behind any of these file parts is printed as it is, so an id saved before this rule is
#   never renamed and the re-run still matches it.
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

[ $# -ge 1 ] || die "need a subcommand: file-slug PATH | id PATH LENS_ID [SAVED_ID...]"
cmd="$1"; shift
case "$cmd" in
  file-slug)
    [ $# -eq 1 ] && [ -n "$1" ] || die "usage: finding-id.sh file-slug PATH"
    file_slug "$1"; echo
    ;;
  id)
    [ $# -ge 2 ] && [ -n "$1" ] && [ -n "$2" ] || die "usage: finding-id.sh id PATH LENS_ID [SAVED_ID...]"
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
    problem="$lens"
    for part in "$whole" "$fs" "$noext" "$stem"; do
      [ -n "$part" ] || continue
      case "$lens" in
        "$part"-?*) problem="${lens#"$part"-}"; break ;;
      esac
    done
    for saved in "$@"; do
      for part in "$whole" "$fs" "$noext" "$stem"; do
        if [ -n "$part" ] && [ "$saved" = "$part-$problem" ]; then echo "$saved"; exit 0; fi
      done
    done
    echo "$fs-$problem"
    ;;
  *) die "unknown subcommand: $cmd" ;;
esac
