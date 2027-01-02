---- MODULE FlakyQuarantine ----
\* The flaky-test quarantine: tests run on main, an evaluation reads their reports and proposes a new .github/quarantine.json
\* as one pull request, somebody merges it, and pull requests skip the tests it lists. Time runs by itself.
\* One action per real atomic step; above each, the code it models.
EXTENDS Integers, FiniteSets

CONSTANTS Tests,           \* the tests of the solution, e.g. {a, b, d}
          Denied,          \* the security tests that may never be skipped (DENYLIST)
          Cap,             \* most entries in the manifest (CAP, 15 in the code)
          Ttl,             \* an entry's life in ticks (TTL_DAYS, 14 in the code)
          Green,           \* green runs in a row that end an entry (GREEN_RUNS, 20 in the code)
          Guarded,         \* CI's gate refuses a pull request of anybody else that adds an entry; FALSE is the design without it
          ErrorStops,      \* an API error ends the evaluation with exit 2; FALSE reads it as "no reports"
          FilterReadsTtl   \* filter-args leaves out an entry past its end; FALSE waits for the pull request that removes it

Absent == -1
Nobody == [t \in Tests |-> Absent]

VARIABLES evid,            \* flaky failures of each test in the last 7 days, 0..2 (2 stands for "2 or more")
          streak,          \* green runs in a row, 0..Green
          manifest,        \* main's manifest: each test's age in ticks, or Absent
          open,            \* the pull request ci/quarantine-sync is open
          pr,              \* the manifest it proposes
          base,            \* the tests main listed when it was made; another list on main is a conflict
          api              \* GitHub answers: "up" or "down"
vars == <<evid, streak, manifest, open, pr, base, api>>

Listed(m) == {t \in Tests : m[t] # Absent}
\* quarantine.mjs filter-args: what a pull request skips
Skipped == {t \in Listed(manifest) : FilterReadsTtl => manifest[t] < Ttl}

TypeOK ==
    /\ evid \in [Tests -> 0..2] /\ streak \in [Tests -> 0..Green]
    /\ manifest \in [Tests -> Absent..Ttl] /\ pr \in [Tests -> Absent..Ttl]
    /\ base \subseteq Tests /\ open \in BOOLEAN /\ api \in {"up", "down"}

Init ==
    /\ evid = [t \in Tests |-> 0] /\ streak = [t \in Tests |-> 0]
    /\ manifest = Nobody /\ open = FALSE /\ pr = Nobody /\ base = {} /\ api = "up"

\* main-watch.yml runs every test, also a listed one, and keeps the report
Pass(t) ==
    /\ streak[t] < Green
    /\ streak' = [streak EXCEPT ![t] = @ + 1]
    /\ UNCHANGED <<evid, manifest, open, pr, base, api>>
Flake(t) ==
    /\ streak' = [streak EXCEPT ![t] = 0]
    /\ evid' = [evid EXCEPT ![t] = IF @ < 2 THEN @ + 1 ELSE 2]
    /\ UNCHANGED <<manifest, open, pr, base, api>>

\* a failure is more than 7 days old
Fade(t) ==
    /\ evid[t] > 0
    /\ evid' = [evid EXCEPT ![t] = @ - 1]
    /\ UNCHANGED <<streak, manifest, open, pr, base, api>>

\* time: the entries on main and in the pull request get older together (their end is a fixed date)
Older(m) == [t \in Tests |-> IF m[t] = Absent \/ m[t] = Ttl THEN m[t] ELSE m[t] + 1]
Tick ==
    /\ Older(manifest) # manifest \/ Older(pr) # pr
    /\ manifest' = Older(manifest) /\ pr' = Older(pr)
    /\ UNCHANGED <<evid, streak, open, base, api>>

ApiFails == api = "up" /\ api' = "down" /\ UNCHANGED <<evid, streak, manifest, open, pr, base>>
ApiBack == api = "down" /\ api' = "up" /\ UNCHANGED <<evid, streak, manifest, open, pr, base>>

\* quarantine.mjs decide, then carry: the new list from main's list and the reports (e, s). An entry leaves on its green streak or
\* at its end; a test that is still flaky at its end gets a new one. New tests take the free places. An entry that is new compared
\* with main keeps the age it has in the open pull request.
Plans(e, s) ==
    LET flaky == {t \in Tests \ Denied : e[t] = 2 /\ s[t] < Green}
        out == {t \in Listed(manifest) : s[t] = Green \/ (manifest[t] = Ttl /\ t \notin flaky)}
        renew == {t \in Listed(manifest) \ out : manifest[t] = Ttl}
        stay == Listed(manifest) \ out
        want == flaky \ Listed(manifest)
        room == Cap - Cardinality(stay)
        n == IF Cardinality(want) < room THEN Cardinality(want) ELSE IF room > 0 THEN room ELSE 0
        fresh(t) == IF open /\ pr[t] \notin {Absent, Ttl} THEN pr[t] ELSE 0
    IN {[t \in Tests |-> IF t \in new \cup renew THEN fresh(t) ELSE IF t \in stay THEN manifest[t] ELSE Absent]
          : new \in {x \in SUBSET want : Cardinality(x) = n}}

\* quarantine.yml: evaluate, then quarantine-publish.mjs moves the branch in one step, or closes a pull request that changes nothing
Publish(plan) ==
    /\ open' = (plan # manifest)
    /\ pr' = IF plan # manifest THEN plan ELSE Nobody
    /\ base' = IF plan # manifest THEN Listed(manifest) ELSE {}
    /\ UNCHANGED <<evid, streak, manifest, api>>
Evaluate == api = "up" /\ \E plan \in Plans(evid, streak) : Publish(plan)
\* the design that reads an API error as an empty history
EvaluateBlind ==
    /\ api = "down" /\ ~ErrorStops
    /\ Publish(Nobody)

\* the owner merges the open pull request; with another list on main it has a conflict until the next evaluation
Merge ==
    /\ open /\ base = Listed(manifest)
    /\ manifest' = pr /\ open' = FALSE /\ pr' = Nobody /\ base' = {}
    /\ UNCHANGED <<evid, streak, api>>

\* quarantine.mjs guard: anybody may merge a pull request that only takes entries out
PersonRemoves(t) ==
    /\ manifest[t] # Absent
    /\ manifest' = [manifest EXCEPT ![t] = Absent]
    /\ UNCHANGED <<evid, streak, open, pr, base, api>>
\* the design without the guard: any merged pull request can list any test
PersonAdds(t) ==
    /\ ~Guarded /\ manifest[t] = Absent
    /\ manifest' = [manifest EXCEPT ![t] = 0]
    /\ UNCHANGED <<evid, streak, open, pr, base, api>>

Next ==
    \/ \E t \in Tests : Pass(t) \/ Flake(t) \/ Fade(t) \/ PersonRemoves(t) \/ PersonAdds(t)
    \/ Tick \/ ApiFails \/ ApiBack \/ Evaluate \/ EvaluateBlind \/ Merge

\* time passes, GitHub comes back, the schedule fires and the owner merges again and again; nobody has to fail, remove or break anything
Fairness == WF_vars(Tick) /\ WF_vars(ApiBack) /\ SF_vars(Evaluate) /\ SF_vars(Merge)
Spec == Init /\ [][Next]_vars /\ Fairness
\* the same with an owner who never merges
SpecNoMerge == Init /\ [][Next]_vars /\ WF_vars(Tick)

\* --- safety ---
NeverSkipsDenied == (Listed(manifest) \cup Listed(pr)) \cap Denied = {}
CapHolds == Cardinality(Listed(manifest)) <= Cap /\ Cardinality(Listed(pr)) <= Cap
ErrorChangesNothing == [][Listed(pr') # Listed(pr) /\ open' => api = "up"]_vars
EntersOnlyOnEvidence == [][\A t \in Tests : pr[t] = Absent /\ pr'[t] # Absent /\ manifest[t] = Absent => evid[t] = 2 /\ streak[t] < Green]_vars

\* --- liveness ---
GreenLeaves == \A t \in Tests : <>[](streak[t] = Green) => <>[](manifest[t] = Absent)
\* every skip ends by itself, merged or not: an entry is renewed only after its end, so a test that stays flaky runs in between
SkipEnds == \A t \in Tests : (t \in Skipped) ~> (t \notin Skipped)
NotFlakyStopsSkipping == \A t \in Tests : <>[](evid[t] < 2) => <>[](t \notin Skipped)

\* --- reachability: each must fail ---
NeverListed == Listed(manifest) = {}
NeverFull == Cardinality(Listed(manifest)) < Cap
NeverExpired == \A t \in Tests : manifest[t] < Ttl
NeverConflict == ~(open /\ base # Listed(manifest))
NeverDeniedFlaky == \A t \in Denied : evid[t] < 2
NeverDownWithOpenPr == ~(api = "down" /\ open)
NeverGraduates == \A t \in Tests : ~(manifest[t] # Absent /\ open /\ pr[t] = Absent /\ streak[t] = Green)
NeverRenews == \A t \in Tests : ~(manifest[t] = Ttl /\ open /\ pr[t] \notin {Absent, Ttl})
====
