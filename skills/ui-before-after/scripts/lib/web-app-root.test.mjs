import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { test } from "node:test";

import { resolveWebAppRoot } from "./web-app-root.mjs";

const tree = () => {
  const root = mkdtempSync(join(tmpdir(), "uba-root-"));
  mkdirSync(join(root, "apps/web"), { recursive: true });
  writeFileSync(join(root, "package.json"), "{}");
  return root;
};

test("--repo-root wins over WEB_APP_ROOT and cwd", () => {
  const got = resolveWebAppRoot({ argv: ["s.mjs", "--repo-root", "/a/b"], env: { WEB_APP_ROOT: "/c" }, cwd: "/d" });
  assert.equal(got, "/a/b");
});

test("WEB_APP_ROOT wins over cwd", () => {
  assert.equal(resolveWebAppRoot({ argv: [], env: { WEB_APP_ROOT: "/c" }, cwd: "/d" }), "/c");
});

test("falls back to the nearest folder with a package.json above cwd", () => {
  const root = tree();
  assert.equal(resolveWebAppRoot({ argv: [], env: {}, cwd: join(root, "apps/web") }), root);
});

test("falls back to cwd when no package.json exists above it", () => {
  const empty = mkdtempSync(join(tmpdir(), "uba-empty-"));
  assert.equal(resolveWebAppRoot({ argv: [], env: {}, cwd: empty }), empty);
});
