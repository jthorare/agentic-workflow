#!/usr/bin/env bash
# The schema tests can borrow the main checkout's Ajv when this worktree has no scripts/node_modules.
repo_config_ajv_dir() {
  local d
  command -v node > /dev/null 2>&1 || return 1
  for d in "$1/scripts/node_modules" "$(git -C "$1" worktree list --porcelain 2> /dev/null | sed -n '1s/^worktree //p')/scripts/node_modules"; do
    if [ -d "$d/ajv" ]; then printf '%s\n' "$d"; return 0; fi
  done
  return 1
}

# $1 node_modules, $2 schema, $3 config, $4 test code with the compiled check and the parsed config (good).
repo_config_schema_check() {
  node -e '
    const { createRequire } = require("module"); const req = createRequire(process.argv[1] + "/");
    const Ajv = req("ajv/dist/2020").default; const fs = require("fs");
    const check = new Ajv({ allErrors: true }).compile(JSON.parse(fs.readFileSync(process.argv[2])));
    const good = JSON.parse(fs.readFileSync(process.argv[3]));
  '"$4" "$1" "$2" "$3"
}
