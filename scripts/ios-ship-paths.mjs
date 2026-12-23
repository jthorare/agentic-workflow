#!/usr/bin/env node
// scripts/ios-ship-paths.mjs GIT_DIR SHA PROJECT: the paths whose change changes the phone app, one per line: the folder of the
// project and of every project it refers to, files linked from outside those folders, and the shared build files. Read from the
// commit, so a new reference counts at once. Exit 1 when a path can't be told (a build variable in it): the caller then builds.
import { execFileSync } from "node:child_process";
import { posix } from "node:path";

const [gitDir, sha, project] = process.argv.slice(2);
if (!project) { process.stderr.write("usage: ios-ship-paths.mjs GIT_DIR SHA PROJECT\n"); process.exit(2); }
const show = (path) => execFileSync("git", ["-C", gitDir, "show", `${sha}:${path}`], { encoding: "utf8", stdio: ["ignore", "pipe", "ignore"] });

const shared = ["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props"];
const paths = new Set(["global.json", "nuget.config"]);
const seen = new Set();
const queue = [posix.normalize(project)];
try {
  while (queue.length) {
    const file = queue.pop();
    if (seen.has(file)) continue;
    seen.add(file);
    const folder = posix.dirname(file);
    paths.add(folder);
    for (let up = folder; ; up = posix.dirname(up)) {
      for (const name of shared) paths.add(posix.join(up, name));
      if (up === ".") break;
    }
    const xml = show(file).replace(/<!--[\s\S]*?-->/g, "");
    for (const [, tag, include] of xml.matchAll(/<([A-Za-z]+)\s[^>]*?\b(?:Include|Project)="([^"]+)"/g)) {
      for (const item of include.split(";").map((x) => x.trim().replaceAll("\\", "/")).filter(Boolean)) {
        if (tag !== "ProjectReference" && !item.startsWith("../")) continue;
        if (/\$\(|@\(/.test(item)) throw new Error(`${file}: ${item}`);
        const path = posix.join(folder, item);
        if (path.startsWith("..")) throw new Error(`${file}: ${item} is outside the repo`);
        if (tag === "ProjectReference") queue.push(path);
        else paths.add(path.includes("*") ? posix.dirname(path.slice(0, path.indexOf("*")) + "x") : path);
      }
    }
  }
} catch (error) {
  process.stderr.write(`error: ${error.message.split("\n")[0]}\n`);
  process.exit(1);
}
process.stdout.write(`${[...paths].sort().join("\n")}\n`);
