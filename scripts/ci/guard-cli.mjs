// scripts/ci/guard-cli.mjs — shared CLI/git helpers for CI guard scripts (Node builtins only).

import { execFileSync } from "node:child_process";

export const ZERO_SHA = "0000000000000000000000000000000000000000";

export class ToolError extends Error {}

export function requireFlagValue(argv, index, flag) {
  if (index + 1 >= argv.length || !argv[index + 1] || argv[index + 1].startsWith("-")) {
    throw new ToolError(`${flag} requires a value`);
  }
  return argv[index + 1];
}

export function resolveMergeBase(root, base, head) {
  try {
    return execFileSync("git", ["merge-base", base, head ?? "HEAD"], {
      cwd: root,
      encoding: "utf8",
      maxBuffer: 32 * 1024 * 1024,
    }).trim();
  } catch {
    return base;
  }
}
