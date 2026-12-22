import { existsSync } from "node:fs";
import { dirname, join, resolve } from "node:path";

/**
 * The web-app checkout the runner loads Playwright and sharp from: `--repo-root <dir>`, else
 * WEB_APP_ROOT, else the nearest folder at or above `cwd` that holds a package.json, else `cwd`.
 */
export const resolveWebAppRoot = ({ argv = process.argv.slice(2), env = process.env, cwd = process.cwd() } = {}) => {
  const flag = argv.indexOf("--repo-root");
  if (flag !== -1 && argv[flag + 1]) return resolve(argv[flag + 1]);
  if (env.WEB_APP_ROOT) return resolve(env.WEB_APP_ROOT);
  for (let dir = resolve(cwd); ; dir = dirname(dir)) {
    if (existsSync(join(dir, "package.json"))) return dir;
    if (dirname(dir) === dir) return resolve(cwd);
  }
};
