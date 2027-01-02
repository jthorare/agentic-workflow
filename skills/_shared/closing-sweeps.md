# Closing Sweeps (shared)

The one copy of the two phases that close every project map: system-design's `doc.md` (written by
`skills/system-design/scripts/write_packet.py`, which carries both exit checks word for word) and officeHours'
`TASKS.md`. Referenced via: SHARED_DIR pattern (CD2).

## The rule

Both sweeps run after the last build phase, in this order: the performance sweep, then the bug sweep. Each one is a
phase of its own with an exit check. The project is not done until both exit checks pass.

A system-design packet, a mission and a Sindri board end with a third phase, the post-ship audit below. officeHours'
`TASKS.md` ends with the two sweeps.

## Performance sweep

One pass over the finished project in the real app, not in tests or a mockup.

**Engineering bar:** Do the hard, right thing. Reject workarounds, embrace the pain and fix root causes. Caching,
timeouts, limits and caps are a crutch until the underlying code is fast.

On hot paths and scale-sensitive surfaces, never accept the first working result. Compute the hardware floor in
bandwidth, CPU cycles, cores, I/O round trips, allocations or frame time (`16.6 ms` at 60 Hz, `8.3 ms` at 120 Hz).
Iterate hard until near that floor, and keep only measured, parity-verified gains. Leave cold paths and narrow
bugfixes simple.

1. List every data or interactive surface: each screen, list, form, search, chart and command the project built or
   touched. The map's surfaces section is the starting list.
2. Give each surface its budget. For every hot path or scale-sensitive surface, also write down its hardware floor in
   bytes moved, round trips, allocations or frame time. A budget the design states (tagged `owner decision`) wins. A
   surface with no stated budget gets the agent default, tagged `agent default`. An interaction shows its response
   within 100 ms. A data view shows its first rows within 1 s.
3. Profile each surface in the real app on realistic data. Record the measured time, allocations and I/O count beside
   the budget and hardware floor.
4. List every surface that misses its budget or sits far above its hardware floor. Include the measured numbers, the
   floor and the slowest root cause (`file:line`).
5. Fix the root cause. Never mask slow code with a cache, cap or longer timeout until the underlying path is fast.
   Re-measure and keep only parity-verified gains. Escalate multi-order-of-magnitude gaps to `/deep-performance`.

**Exit check:** every data or interactive surface has a measured time in the real app at or under its budget. A miss
passes only when the owner accepts it in writing (a D-number).

## Bug sweep

One pass after the performance sweep. Walk the finished project in the real app as its users would.

1. Walk each surface from the performance sweep's list: the main path, empty data, bad input, a slow network and a
   narrow window.
2. File each finding as an issue in the repo's tracker. Search the open issues first, and add to a match instead of
   filing a copy.
3. Route each issue as a fix through the project's fix workflow (for example `/bugFixOrchestrator`), so every fix
   starts from a check that fails.
4. Walk the surfaces again once the fixes merge.

**Exit check:** every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one.
A second walk of every surface finds nothing new.

## Post-ship perf & sprawl audit

The last phase of a system-design packet, a mission and a Sindri board. It runs when everything else is merged, and it is
a board card with a pull request and a proof of its own. No owner setting turns it off.

1. **Live delivery.** Install or start what main ships now and drive the main flow from its entry point to its result, as
   a user or a caller would. A unit test, a mock or a green CI run proves nothing here.
2. **Sprawl.** Take the whole merged diff, from the commit before the first PR to main. Run `/deslop` on it. Look for
   shims nobody calls, code that does what other code does, and docs that say the same thing twice. Remove each finding in
   the audit's pull request, or file it with the reason it stays.
3. **Perf.** Measure the same things on the commit before the first PR and on main, with the same data: latency, memory,
   build time, tokens, whichever the project can change. Take at least one.

Record it as one proof with an objective outcome for each. The outcome's `metric` starts with the word the gate looks for:

```text
SINDRI_PROOF_OUTCOME_JSON:{"headline":"Order reaches the kitchen","metric":"Live delivery","before":"not proven","after":"works live","delta":"proven"}
SINDRI_PROOF_OUTCOME_JSON:{"headline":"Dead shims removed","metric":"Sprawl","before":"7 findings","after":"0 findings","delta":"-7"}
SINDRI_PROOF_OUTCOME_JSON:{"headline":"Search is faster","metric":"Perf: search p95","before":"410","after":"95","delta":"-77%","unit":"ms"}
```

**Exit check:** one proof, taken on a branch of main after the last merge, shows three things. 'Live delivery': the
main flow works end to end in the running product; unit tests don't count. 'Sprawl': 0 open findings (dead shims,
duplicate code, duplicate docs) in the project's merged diff. 'Perf': latency, memory, build time or tokens, measured
before the first PR and after the last.
