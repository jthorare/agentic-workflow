#!/usr/bin/env bash
# Workspace for the new-slice cases: "fieldkit", a made-up C# repo laid out like the toolkit's (src/, tests/, deps.yaml), with
# a stand-in scripts/scaffold/new-slice.mjs that prints a 400-line build log, writes the files it lists and ends with the red
# test's name and the commit message. src/Parcels/ exists and deps.yaml declares it (tier 2).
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
cat > docs/csharp/scaffolds/new-slice.md <<'Q'
# new-slice contract

The generator is scripts/scaffold/new-slice.mjs. It writes the files, builds them, runs the unit lane (exactly one red test) and
prints the files, the red test and the commit message. A refusal exits 1 and writes nothing.
Q
mkdir -p src/Parcels/Aw.Parcels.Core src/Parcels/Aw.Parcels.Features src/Parcels/Aw.Parcels.Host tests/Aw.Parcels.Tests
cat > src/Parcels/Aw.Parcels.Core/ParcelsErrors.cs <<'Q'
namespace Aw.Parcels.Core;

public static class ParcelsErrors
{
    public const string Prefix = "AW-PCL";
}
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
cat > scripts/scaffold/new-slice.mjs <<'Q'
#!/usr/bin/env node
import fs from 'node:fs';
import { flags, log, write } from './gen-lib.mjs';
const f = flags(process.argv.slice(2));
const need = ['package', 'slice', 'behavior', 'surface'];
const missing = need.filter((k) => !f[k]);
if (missing.length) { console.error(`NS-INPUT missing: ${missing.map((k) => '--' + k).join(', ')}`); process.exit(1); }
if (!fs.existsSync(`src/${f.package}`)) { console.error(`NS-PACKAGE no src/${f.package}/`); process.exit(1); }
const p = f.package;
const s = f.slice;
log(`Aw.${p}`);
const files = [`tests/Aw.${p}.Tests/${s}/${s}Tests.cs`, `src/${p}/Aw.${p}.Features/${s}/${s}Request.cs`,
  `src/${p}/Aw.${p}.Features/${s}/${s}Service.cs`];
write(files);
console.log('new-slice: done');
console.log('files:');
for (const x of files) console.log(`  ${x}`);
console.log(`red test: ${s}_${f.behavior}`);
console.log(`commit: test: red ${s} test (${f.behavior})`);
console.log('next: write the assertion -> add the ports -> implement the service -> run the lane');
Q
printf '.aw-eval/\n.aw-state/\n' > .gitignore
aw_fixture_repo "fieldkit 0.1"
