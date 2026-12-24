# Owner-tagged hook merging for provider hook configs. Source this file.
# A toolkit hook command ends in "# aw:<name>"; merge_hook only ever
# replaces or removes commands carrying its own tag.
#
#   merge_hook       — nested shape: ~/.claude/settings.json, ~/.codex/hooks.json
#   merge_hook_flat  — flat shape:   ~/.cursor/hooks.json ({version:1, hooks:{ev:[{command}]}})
AW_LIB_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

# aw_json_blank <file> — the file holds nothing but whitespace. jq reads that as no input: it prints nothing and exits 0,
# so every writer of a JSON config treats such a file like a missing one (#6120). An unreadable file is not blank.
aw_json_blank() {
  local rc=0
  LC_ALL=C grep -q '[^[:space:]]' "$1" 2> /dev/null || rc=$?
  [ "$rc" = 1 ]
}

# aw_json_object <file> — the file is exactly one JSON object.
aw_json_object() { jq -es 'length == 1 and (.[0] | type == "object")' "$1" > /dev/null 2>&1; }

# Writing a person's config file (#6133, #6134). Every writer goes through these.
#
# aw_config_target <file> — prints the path a write to <file> has to replace: a symlink is followed, so a dotfiles link
# stays one. A link that loops or whose target is missing is refused (1, with a message).
aw_config_target() {
  local file="$1" link hops=0
  while [ -L "$file" ]; do
    hops=$((hops + 1))
    [ "$hops" -le 40 ] || { echo "$1: a loop of symlinks; left it alone. Fix it, then run setup again" >&2; return 1; }
    link="$(readlink "$file")" || return 1
    case "$link" in /*) file="$link" ;; *) file="$(dirname "$file")/$link" ;; esac
  done
  if [ "$hops" -gt 0 ] && [ ! -e "$file" ]; then
    echo "$1 is a symlink to $file, which is missing; left it alone. Fix it, then run setup again" >&2
    return 1
  fi
  printf '%s\n' "$file"
}

# aw_write_config <file> <candidate> — the candidate's bytes become <file>'s. It is copied next to the real file and
# renamed over it, so a stop in the middle leaves the old file, and the mode stays. A file or folder that isn't writable
# is refused. A candidate equal to the file writes nothing.
aw_write_config() {
  local target staged
  target="$(aw_config_target "$1")" || return 1
  if [ -e "$target" ]; then
    ! cmp -s "$2" "$target" || return 0
    if [ ! -f "$target" ] || [ ! -w "$target" ] || [ ! -w "$(dirname "$target")" ]; then
      echo "$1: $target is not writable; left it alone. Fix it, then run setup again" >&2
      return 1
    fi
  fi
  mkdir -p "$(dirname "$target")" || return 1
  staged="$target.aw-tmp.$$"
  if [ -e "$target" ]; then cp -p "$target" "$staged" || return 1; fi
  if cat "$2" > "$staged" && mv "$staged" "$target"; then return 0; fi
  rm -f "$staged"
  echo "$1: could not write it; left it alone. Fix it, then run setup again" >&2
  return 1
}

# aw_replace_json <file> <candidate> — aw_write_config for a JSON config: the candidate has to be one JSON object, and so
# does the file it replaces, unless that one is missing or blank.
aw_replace_json() {
  aw_json_object "$2" || { echo "$1: the new content is not one JSON object; left it alone. Fix it, then run setup again" >&2; return 1; }
  if [ -f "$1" ] && ! aw_json_blank "$1" && ! aw_json_object "$1"; then
    echo "$1 is not one JSON object; left it alone. Fix it, then run setup again" >&2
    return 1
  fi
  aw_write_config "$1" "$2"
}

# aw_seed_config <file> — a missing or blank JSON config becomes {}. Any other file stays.
aw_seed_config() {
  local seed rc=0
  if [ -f "$1" ] && ! aw_json_blank "$1"; then return 0; fi
  seed="$(mktemp)" || return 1
  echo '{}' > "$seed"
  aw_write_config "$1" "$seed" || rc=1
  rm -f "$seed"
  return "$rc"
}

# _aw_merge <flat:true|false> <file> <event> <id> <entry-json|null>
_aw_merge() {
  local flat="$1" file="$2" event="$3" id="$4" entry="$5" tmp rc=1
  if [ ! -f "$file" ] || aw_json_blank "$file"; then
    [ "$entry" != null ] || return 0   # nothing to remove
    aw_seed_config "$file" || return 1
  fi
  aw_json_object "$file" || { echo "merge-hook: $file is not a JSON object; left it alone. Fix it, then run setup again" >&2; return 1; }
  tmp="$(mktemp)" || return 1
  if jq --arg event "$event" --arg id "$id" --argjson entry "$entry" --argjson flat "$flat" \
      -f "$AW_LIB_DIR/merge-hook.jq" "$file" > "$tmp"; then
    rc=0
    aw_write_config "$file" "$tmp" || rc=1
  fi
  rm -f "$tmp"
  return "$rc"
}

# merge_hook <settings-file> <event> <id> <entry-json|null>
merge_hook() { _aw_merge false "$@"; }

# merge_hook_flat <cursor-hooks-file> <event> <id> <entry-json|null>
merge_hook_flat() { _aw_merge true "$@"; }

# hook_owners <settings-file>
hook_owners() {
  jq -r -f "$AW_LIB_DIR/hook-owners.jq" "$1"
}
