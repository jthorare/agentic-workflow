#!/usr/bin/env bash
# scripts/ci/affected-tests.sh — which test projects a change can reach. scripts/main-watch.sh and
# scripts/ci/test-branch.sh source it. Linux only (GNU realpath). The caller sets TREE, a checkout at the newer commit.

# The test projects that the changes between two commits can reach, one directory a line.
affected() { # base head
  local file all="" changed=" " files d
  # a move changes the project it left too
  files=$(git -C "$TREE" diff --no-renames --name-only "$1" "$2")
  while IFS= read -r file; do
    case "$file" in
      # every project gets the analyzers without naming them
      Directory.* | global.json | nuget.config | .editorconfig | BannedSymbols* | *.slnx | tests/fixtures/* | tests/*.props | src/*.props | src/Aw.Analyzers/*) all=1 ;;
      src/* | tests/*)
        d=$(dirname "$file")
        while [ "$d" != . ] && ! compgen -G "$TREE/$d/*.csproj" > /dev/null; do d=$(dirname "$d"); done
        if [ "$d" = . ]; then all=1; else changed="$changed$d "; fi ;;
    esac
  done <<< "$files"
  local t
  for t in "$TREE"/tests/*.Tests; do
    [ -d "$t" ] || continue
    t=${t#"$TREE"/}
    if [ -n "$all" ] || reaches "$t" "$changed" "$files"; then echo "$t"; fi
  done
}

# The project file and the files it imports by a path.
project_files() { # project dir
  local proj imp
  for proj in "$TREE/$1"/*.csproj; do
    [ -f "$proj" ] || continue
    echo "$proj"
    while IFS= read -r imp; do
      echo "$TREE/$1/${imp//\\//}"
    done < <(sed -n 's/.*<Import Project="\([^"$]*\)".*/\1/p' "$proj")
  done
}

# Whether a changed file is one that a project takes from outside its folder: a linked source, golden or config file.
links_changed() { # project dir, project file, changed files
  local inc path
  while IFS= read -r inc; do
    inc=${inc//\\//}
    path=$(realpath -m "$TREE/$1/${inc%%[*%]*}")
    path=${path#"$(realpath -m "$TREE")"/}
    case $'\n'"$3"$'\n' in *$'\n'"$path"$'\n'* | *$'\n'"$path"/*) return 0 ;; esac
  done < <(grep -v '<ProjectReference' "$2" | sed -n 's/.* Include="\(\.\.[^"]*\)".*/\1/p')
  return 1
}

reaches() { # project dir, " changed dirs ", changed files: it, one it references or a file one of them links, changed
  local queue=("$1") seen=" " d proj ref
  while [ ${#queue[@]} -gt 0 ]; do
    d=${queue[0]} queue=("${queue[@]:1}")
    case "$seen" in *" $d "*) continue ;; esac
    seen="$seen$d "
    case "$2" in *" $d "*) return 0 ;; esac
    while IFS= read -r proj; do
      ! links_changed "$d" "$proj" "$3" || return 0
      while IFS= read -r ref; do
        ref=$(realpath -m "$TREE/$d/${ref//\\//}")
        queue+=("$(dirname "${ref#"$(realpath -m "$TREE")"/}")")
      done < <(sed -n 's/.*<ProjectReference Include="\([^"]*\)".*/\1/p' "$proj")
    done < <(project_files "$d")
  done
  return 1
}
