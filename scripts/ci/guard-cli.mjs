// scripts/ci/guard-cli.mjs — shared CLI/git helpers for CI guard scripts (Node builtins only).

import { execFileSync } from "node:child_process";
import path from "node:path";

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

export function parseCommonGuardArgs(argv, { usage, defaults = {}, handleExtra = null }) {
  const opts = { base: null, head: null, root: process.cwd(), explicitRoot: false, json: false, ...defaults };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === "--base") { opts.base = requireFlagValue(argv, i, a); i++; }
    else if (a === "--head") { opts.head = requireFlagValue(argv, i, a); i++; }
    else if (a === "--root") { opts.root = path.resolve(requireFlagValue(argv, i, a)); opts.explicitRoot = true; i++; }
    else if (a === "--json") opts.json = true;
    else if (a === "-h" || a === "--help") {
      console.log(usage);
      process.exit(0);
    } else if (handleExtra) {
      const consumed = handleExtra(a, argv, i, opts);
      if (consumed > 0) {
        i += consumed - 1;
      } else {
        throw new ToolError(`unknown argument: ${a}`);
      }
    } else {
      throw new ToolError(`unknown argument: ${a}`);
    }
  }
  return opts;
}
