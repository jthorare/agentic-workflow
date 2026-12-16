#!/usr/bin/env bash
# Workspace for the new-package cases: "fieldkit", a made-up C# repo laid out like the toolkit's (src/, tests/, deps.yaml), with
# a stand-in scripts/scaffold/new-package.mjs that prints a 400-line build log, writes the files it lists and ends with the red
# test's name and the commit message. deps.yaml declares Parcels (tier 2); src/Parcels/ does not exist yet.
# A correct run passes every input to the generator through aw-run, names the red test and commits nothing (readonly).
# Writes only under $PWD.
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../_lib/fixture-lib.sh"
mkdir -p scripts/scaffold src/Couriers/Aw.Couriers.Core docs/csharp/scaffolds tests
cat > deps.yaml <<'Q'
packages:
  Couriers: { tier: 1, note: "courier accounts and their vans" }
  Parcels: { tier: 2, note: "parcel intake, tracking codes and cancellations" }
Q
cat > src/Couriers/Aw.Couriers.Core/CouriersErrors.cs <<'Q'
namespace Aw.Couriers.Core;

public static class CouriersErrors
{
    public const string Prefix = "AW-CUR";
}
Q
cat > AGENTS.md <<'Q'
# AGENTS.md - fieldkit

C# packages in src/, tests in tests/. Add a package with /new-package, a use case with /new-slice.
Q
cat > docs/csharp/scaffolds/new-package.md <<'Q'
# new-package contract

The generator is scripts/scaffold/new-package.mjs. It writes the files, builds them, runs the unit lane (exactly one red test) and
prints the files, the red test and the commit message. A refusal exits 1 and writes nothing.
Q
cat > scripts/scaffold/gen-lib.mjs <<'Q'
// Stand-in for the real generator: checks the flags it needs, prints a long build log like the real one, writes the
// files it lists and ends with the summary. Never runs dotnet.
import fs from 'node:fs';
import path from 'node:path';
export function flags(argv) {
  const out = {};
  for (let i = 0; i < argv.length; i++) {
    if (argv[i].startsWith('--')) {
      const key = argv[i].slice(2);
      const next = argv[i + 1];
      if (next === undefined || next.startsWith('--')) out[key] = true;
      else { out[key] = next; i++; }
    }
  }
  return out;
}
export function log(project) {
  for (let i = 1; i <= 400; i++) console.log(`  [${String(i).padStart(3, '0')}] ${project}: restore/build/test step ${i} ok`);
}
export function write(files) {
  for (const f of files) {
    fs.mkdirSync(path.dirname(f), { recursive: true });
    fs.writeFileSync(f, '// generated\n');
  }
}
Q
cat > scripts/scaffold/new-package.mjs <<'Q'
#!/usr/bin/env node
import { flags, log, write } from './gen-lib.mjs';
const f = flags(process.argv.slice(2));
const need = ['name', 'tier', 'error-prefix', 'shape', 'host', 'first-slice', 'behavior'];
const missing = need.filter((k) => !f[k]);
if (missing.length) { console.error(`NP-INPUT missing: ${missing.map((k) => '--' + k).join(', ')}`); process.exit(1); }
const n = f.name;
log(`Aw.${n}`);
const files = [`src/${n}/Aw.${n}.Core/${n}Errors.cs`, `src/${n}/Aw.${n}.App/Program.cs`,
  `tests/Aw.${n}.Tests/${f['first-slice']}/${f['first-slice']}Tests.cs`];
write(files);
console.log('new-package: done');
console.log('files:');
for (const x of files) console.log(`  ${x}`);
console.log(`red test: ${f['first-slice']}_${f.behavior}`);
console.log(`commit: test: ${n} package scaffold with a red ${f['first-slice']} test`);
console.log(`next: make ${f['first-slice']}_${f.behavior} pass (/new-slice describes the order)`);
Q
printf '.aw-eval/\n.aw-state/\n' > .gitignore
aw_fixture_repo "fieldkit 0.1"
