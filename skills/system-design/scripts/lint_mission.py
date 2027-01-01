#!/usr/bin/env python3
"""Lint a mission stage plan (plan/tasks.json, and optional plan/mission.json + plan/decisions.json).
Checks: schema shape, known dependencies (PKT-GRAPH-001), acyclicity with full cycle path (PKT-GRAPH-002),
write-scope syntax and concurrent overlap across unordered stages/waves (PKT-SCOPE-001/002), and required
deterministic proofOfCompletion.objective on every stage (MISSION-PROOF-001), and proofCriteria in plan/mission.json
with at least one objective criterion (MISSION-PROOF-002)
and one for each part of the post-ship audit (MISSION-PROOF-003). A criterion's displayCheckHint is display text; nothing runs it.

Usage:
  lint_mission.py <packet-dir-or-tasks.json> [--shared-file <glob>]... [--print-stages]

Exit: 0 clean, 1 lint failure (errors on stderr), 2 bad arguments or unreadable input."""
from functools import lru_cache
import json
import os
import re
import sys

STAGE_ID_RE = re.compile(r"^S[1-9][0-9]{0,5}$")
VALID_SIZES = frozenset({"XS", "S", "M", "L", "XL"})
VALID_MERGE = frozenset({"me", "auto"})
TASK_KEYS = frozenset({
    "id",
    "workstream",
    "title",
    "deps",
    "size",
    "writeScope",
    "readSeeds",
    "acceptance",
    "rules",
    "budget",
    "proofOfCompletion",
})
PROOF_KEYS = frozenset({"objective", "subjective"})
CRITERION_TEXT_KEYS = ("metric", "baseline", "target")
CRITERION_KEYS = frozenset({*CRITERION_TEXT_KEYS, "kind", "displayCheckHint", "audit"})
AUDITS = ("liveDelivery", "sprawl", "performance")
CRITERION_KINDS = ("objective", "subjective")
MAX_SCOPE_LEN = 1024
MAX_CARD_BYTES = 64 * 1024


def normalize_scope(entry):
    """Validate and normalize one writeScope entry to (is_new, pattern) or raise ValueError."""
    if not isinstance(entry, str):
        raise ValueError("must be a string")
    if len(entry) > MAX_SCOPE_LEN:
        raise ValueError(f"exceeds {MAX_SCOPE_LEN} characters")
    if entry.startswith("new:"):
        path = entry[4:].strip()
        if not path or path.startswith("/") or "\\" in path or ":" in path:
            raise ValueError("new: path must be a safe relative path")
        segs = path.split("/")
        if any(s in ("", ".", "..") for s in segs):
            raise ValueError("new: path cannot contain empty, '.' or '..' segments")
        return True, path
    glob = entry.strip()
    if not glob:
        raise ValueError("cannot be blank")
    if glob.startswith("/") or "\\" in glob:
        raise ValueError("must be relative to the repository root")
    segs = glob.split("/")
    if any(s in ("", ".", "..") for s in segs):
        raise ValueError("cannot contain empty, '.' or '..' segments")
    return False, glob


def _match_segment(glob_seg, text):
    g = t = 0
    star = -1
    resume = 0
    while t < len(text):
        if g < len(glob_seg) and glob_seg[g] == "*":
            star, resume = g, t
            g += 1
        elif g < len(glob_seg) and (glob_seg[g] == "?" or glob_seg[g] == text[t]):
            g += 1
            t += 1
        elif star >= 0:
            g = star + 1
            resume += 1
            t = resume
        else:
            return False
    while g < len(glob_seg) and glob_seg[g] == "*":
        g += 1
    return g == len(glob_seg)


def match_glob(pattern, path):
    """Match repo-relative glob pattern (*, ?, **) against a repo-relative path."""
    g_segs = pattern.split("/")
    p_segs = path.split("/")
    g = p = 0
    star = -1
    resume = 0
    while p < len(p_segs):
        if g < len(g_segs) and g_segs[g] == "**":
            star, resume = g, p
            g += 1
        elif g < len(g_segs) and _match_segment(g_segs[g], p_segs[p]):
            g += 1
            p += 1
        elif star >= 0:
            g = star + 1
            resume += 1
            p = resume
        else:
            return False
    while g < len(g_segs) and g_segs[g] == "**":
        g += 1
    return g == len(g_segs)


def _segments_intersect(a, b):
    @lru_cache(maxsize=None)
    def dp(i, j):
        if i == len(a) and j == len(b):
            return True
        if i < len(a) and a[i] == "*":
            return dp(i + 1, j) or (j < len(b) and dp(i, j + 1))
        if j < len(b) and b[j] == "*":
            return dp(i, j + 1) or (i < len(a) and dp(i + 1, j))
        if i == len(a) or j == len(b):
            return False
        if a[i] == "?" or b[j] == "?" or a[i] == b[j]:
            return dp(i + 1, j + 1)
        return False

    return dp(0, 0)


def _globs_intersect(segs_a, segs_b):
    @lru_cache(maxsize=None)
    def dp(i, j):
        if i == len(segs_a) and j == len(segs_b):
            return True
        if i < len(segs_a) and segs_a[i] == "**":
            return dp(i + 1, j) or (j < len(segs_b) and dp(i, j + 1))
        if j < len(segs_b) and segs_b[j] == "**":
            return dp(i, j + 1) or (i < len(segs_a) and dp(i + 1, j))
        if i == len(segs_a) or j == len(segs_b):
            return False
        if _segments_intersect(segs_a[i], segs_b[j]):
            return dp(i + 1, j + 1)
        return False

    return dp(0, 0)


def _is_wildcard(pat):
    return "*" in pat or "?" in pat


def scopes_overlap(pat_a, pat_b):
    """Return a shared path/pattern description if two normalized scope patterns can match the same file."""
    if pat_a == pat_b:
        return pat_a
    wa, wb = _is_wildcard(pat_a), _is_wildcard(pat_b)
    if not wa and not wb:
        return None
    if wa and not wb:
        return pat_b if match_glob(pat_a, pat_b) else None
    if wb and not wa:
        return pat_a if match_glob(pat_b, pat_a) else None
    if _globs_intersect(tuple(pat_a.split("/")), tuple(pat_b.split("/"))):
        return f"{pat_a} & {pat_b}"
    return None


def is_excluded_by_shared(pat, shared_patterns):
    if not shared_patterns:
        return False
    if _is_wildcard(pat):
        return any(pat == s for s in shared_patterns)
    return any(match_glob(s, pat) for s in shared_patterns)


def find_cycles(nodes, deps_map):
    """Tarjan SCC + deterministic cycle path for each cyclic component."""
    index = 0
    indices = {}
    lowlink = {}
    stack = []
    on_stack = set()
    sccs = []

    def strongconnect(v):
        nonlocal index
        indices[v] = lowlink[v] = index
        index += 1
        stack.append(v)
        on_stack.add(v)
        for w in deps_map.get(v, ()):
            if w not in deps_map:
                continue
            if w not in indices:
                strongconnect(w)
                lowlink[v] = min(lowlink[v], lowlink[w])
            elif w in on_stack:
                lowlink[v] = min(lowlink[v], indices[w])
        if lowlink[v] == indices[v]:
            comp = []
            while True:
                w = stack.pop()
                on_stack.remove(w)
                comp.append(w)
                if w == v:
                    break
            if len(comp) > 1 or v in deps_map.get(v, ()):
                sccs.append(sorted(comp))

    for n in sorted(nodes):
        if n not in indices:
            strongconnect(n)

    def path_through(group):
        members = set(group)
        start = group[0]
        path = [start]
        seen = {start}
        idx_stack = [0]
        while idx_stack:
            at = idx_stack.pop()
            deps = deps_map.get(path[-1], ())
            if at >= len(deps):
                path.pop()
                continue
            idx_stack.append(at + 1)
            nxt = deps[at]
            if nxt == start:
                path.append(start)
                return path
            if nxt in members and nxt not in seen:
                seen.add(nxt)
                path.append(nxt)
                idx_stack.append(0)
        return [start, start]

    return [(g, path_through(g)) for g in sorted(sccs, key=lambda g: g[0])]


def compute_waves(nodes, deps_map):
    """Return {node: wave_number} for an acyclic graph whose deps are all known."""
    waves = {}

    def wave_of(n):
        if n in waves:
            return waves[n]
        deps = deps_map.get(n, ())
        w = 1 if not deps else 1 + max(wave_of(d) for d in deps)
        waves[n] = w
        return w

    for n in nodes:
        wave_of(n)
    return waves


def compute_reachability(nodes, deps_map):
    reach = {}
    for n in nodes:
        seen = set()
        stack = list(deps_map.get(n, ()))
        while stack:
            cur = stack.pop()
            if cur not in seen and cur in deps_map:
                seen.add(cur)
                stack.extend(deps_map.get(cur, ()))
        reach[n] = seen
    return reach


def lint_mission_dict(m, packet_dir, stage_ids):
    """Validate a parsed plan/mission.json dict against stage_ids and packet_dir."""
    errors = []
    if not isinstance(m, dict):
        return ["plan/mission.json: root must be a JSON object"]
    if m.get("schemaVersion") != 1:
        errors.append("plan/mission.json: schemaVersion must be 1")
    goal = m.get("goal")
    if not isinstance(goal, str) or not goal.strip():
        errors.append("plan/mission.json: goal is required and must be non-blank")
    cards = m.get("cards")
    if not isinstance(cards, dict):
        errors.append("plan/mission.json: cards must be an object mapping stage id to card path")
    else:
        real_root = os.path.realpath(packet_dir)
        for sid in stage_ids:
            rel = cards.get(sid)
            if not isinstance(rel, str) or not rel.strip():
                errors.append(f"plan/mission.json: stage {sid} has no card path in cards.{sid}")
                continue
            if rel.startswith("/") or ".." in rel.replace("\\", "/").split("/"):
                errors.append(f"plan/mission.json: cards.{sid} ({rel}) leaves the packet directory")
                continue
            full = os.path.join(packet_dir, rel)
            real_full = os.path.realpath(full)
            if real_full != real_root and not real_full.startswith(real_root + os.sep):
                errors.append(f"plan/mission.json: cards.{sid} ({rel}) resolves outside the packet directory")
                continue
            if not os.path.isfile(full):
                errors.append(f"plan/mission.json: cards.{sid} ({rel}) does not exist")
            elif os.path.getsize(full) > MAX_CARD_BYTES:
                errors.append(f"plan/mission.json: cards.{sid} ({rel}) exceeds 64 KiB")
        for k in cards:
            if not STAGE_ID_RE.match(str(k)):
                errors.append(f"plan/mission.json: cards.{k} is not a valid stage id (S1, S2, ...)")
    errors.extend(lint_proof_criteria(m.get("proofCriteria")))
    ms = m.get("mergeSuggest")
    if ms is not None:
        if not isinstance(ms, dict):
            errors.append("plan/mission.json: mergeSuggest must be an object")
        else:
            for k, v in ms.items():
                if not STAGE_ID_RE.match(str(k)) or not isinstance(v, str) or v not in VALID_MERGE:
                    errors.append(f"plan/mission.json: mergeSuggest.{k} must map a stage id to 'me' or 'auto'")
    return errors


def lint_proof_criteria(items):
    """Validate plan/mission.json proofCriteria (the shape in schemas/packets/mission.schema.json)."""
    where = "MISSION-PROOF-002: plan/mission.json: proofCriteria"
    if not isinstance(items, list) or not items:
        return [f"{where} must be a non-empty list"]
    errors = []
    for idx, item in enumerate(items):
        if not isinstance(item, dict):
            errors.append(f"{where}[{idx}] must be an object")
            continue
        extra = sorted(set(item) - CRITERION_KEYS)
        if extra:
            errors.append(f"{where}[{idx}] has unknown key(s): {', '.join(extra)}")
        for key in CRITERION_TEXT_KEYS:
            if not isinstance(item.get(key), str) or not item[key].strip():
                errors.append(f"{where}[{idx}].{key} must be a non-blank string")
        if item.get("kind") not in CRITERION_KINDS:
            errors.append(f"{where}[{idx}].kind must be 'objective' or 'subjective'")
        if "displayCheckHint" in item and not isinstance(item["displayCheckHint"], str):
            errors.append(f"{where}[{idx}].displayCheckHint must be a string")
    if not any(isinstance(i, dict) and i.get("kind") == "objective" and "audit" not in i for i in items):
        errors.append(f"{where} needs at least one objective criterion of its own")
    for item in items:
        if isinstance(item, dict) and "audit" in item and item["audit"] not in AUDITS:
            errors.append(f"{where}: audit must be one of {', '.join(AUDITS)}")
    found = {i.get("audit") for i in items if isinstance(i, dict) and i.get("kind") == "objective" and isinstance(i.get("audit"), str)}
    missing = [a for a in AUDITS if a not in found]
    if missing:
        errors.append(
            f"MISSION-PROOF-003: plan/mission.json: proofCriteria has no objective post-ship audit criterion for {', '.join(missing)} "
            "(run write_packet.py again; it adds all three)")
    return errors


def lint_decisions_dict(d):
    """Validate a parsed plan/decisions.json dict."""
    errors = []
    if not isinstance(d, dict):
        return ["plan/decisions.json: root must be a JSON object"]
    if d.get("schemaVersion") != 1:
        errors.append("plan/decisions.json: schemaVersion must be 1")
    decs = d.get("decisions")
    if not isinstance(decs, list):
        errors.append("plan/decisions.json: decisions must be a list")
    else:
        for idx, item in enumerate(decs):
            if not isinstance(item, dict) or not isinstance(item.get("id"), str) or not item["id"].strip() \
                    or not isinstance(item.get("text"), str) or not item["text"].strip():
                errors.append(f"plan/decisions.json: decisions[{idx}] must have non-blank id and text")
    return errors


def lint_mission_files(packet_dir, stage_ids):
    """Validate optional plan/mission.json and plan/decisions.json next to plan/tasks.json."""
    errors = []
    mission_path = os.path.join(packet_dir, "plan", "mission.json")
    if os.path.isfile(mission_path):
        try:
            m = json.load(open(mission_path, encoding="utf-8"))
        except (OSError, ValueError) as exc:
            errors.append(f"plan/mission.json: invalid JSON ({exc})")
        else:
            errors.extend(lint_mission_dict(m, packet_dir, stage_ids))

    decisions_path = os.path.join(packet_dir, "plan", "decisions.json")
    if os.path.isfile(decisions_path):
        try:
            d = json.load(open(decisions_path, encoding="utf-8"))
        except (OSError, ValueError) as exc:
            errors.append(f"plan/decisions.json: invalid JSON ({exc})")
        else:
            errors.extend(lint_decisions_dict(d))
    return errors


def lint_task_plan(data, shared_files=(), *, packet_dir=None, card_names=None):
    """Validate a parsed TaskPlan dict. Returns list of error strings (empty = valid)."""
    errors = []
    if not isinstance(data, dict):
        return ["plan/tasks.json: root must be a JSON object"]
    if data.get("schemaVersion") != 1:
        errors.append("plan/tasks.json: schemaVersion must be 1")
    workstreams = data.get("workstreams")
    if not isinstance(workstreams, list):
        errors.append("plan/tasks.json: workstreams must be a list")
        ws_ids = set()
    else:
        ws_ids = set()
        for idx, ws in enumerate(workstreams):
            if not isinstance(ws, dict) or not isinstance(ws.get("id"), str) or not ws["id"].strip():
                errors.append(f"plan/tasks.json: workstreams[{idx}] must have a non-blank id")
            else:
                ws_ids.add(ws["id"])
                if not isinstance(ws.get("title"), str):
                    errors.append(f"plan/tasks.json: workstreams[{idx}] must have a string title")

    tasks = data.get("tasks")
    if not isinstance(tasks, list) or len(tasks) == 0:
        errors.append("plan/tasks.json: tasks must be a non-empty list")
        return errors

    shared_patterns = []
    for sf in shared_files:
        try:
            _, pat = normalize_scope(sf)
            shared_patterns.append(pat)
        except ValueError as exc:
            errors.append(f"--shared-file '{sf}': {exc}")

    deps_map = {}
    scopes_map = {}
    stage_ids = []
    seen_ids = set()

    for idx, t in enumerate(tasks):
        if not isinstance(t, dict):
            errors.append(f"plan/tasks.json: tasks[{idx}] must be an object")
            continue
        extra = sorted(set(t.keys()) - TASK_KEYS)
        if extra:
            errors.append(f"plan/tasks.json: tasks[{idx}] has unsupported key(s): {', '.join(extra)}")
        sid = t.get("id")
        if not isinstance(sid, str) or not STAGE_ID_RE.match(sid):
            errors.append(f"plan/tasks.json: tasks[{idx}].id ({sid!r}) must be S1, S2, ...")
            continue
        if sid in seen_ids:
            errors.append(f"PKT-ID-001: two tasks share the id {sid}")
            continue
        seen_ids.add(sid)
        stage_ids.append(sid)

        ws = t.get("workstream")
        if not isinstance(ws, str) or ws not in ws_ids:
            errors.append(f"PKT-WS-001: stage {sid} names unknown workstream {ws!r}")

        if not isinstance(t.get("title"), str):
            errors.append(f"plan/tasks.json: stage {sid} title is required and must be a string")

        read_seeds = t.get("readSeeds")
        if not isinstance(read_seeds, list) or not all(isinstance(s, str) for s in read_seeds):
            errors.append(f"plan/tasks.json: stage {sid} readSeeds is required and must be a list of strings")

        acceptance = t.get("acceptance")
        if not isinstance(acceptance, list):
            errors.append(f"plan/tasks.json: stage {sid} acceptance is required and must be a list")
        else:
            for a_idx, acc in enumerate(acceptance):
                if not isinstance(acc, dict) or not isinstance(acc.get("id"), str) or not acc["id"].strip() \
                        or not isinstance(acc.get("evidence"), list) or not all(isinstance(e, str) for e in acc["evidence"]):
                    errors.append(f"plan/tasks.json: stage {sid} acceptance[{a_idx}] must have non-blank id and string list evidence")

        if not isinstance(t.get("budget"), dict):
            errors.append(f"plan/tasks.json: stage {sid} budget is required and must be an object")

        size = t.get("size")
        if not isinstance(size, str) or size not in VALID_SIZES:
            errors.append(f"plan/tasks.json: stage {sid} size {size!r} must be one of XS, S, M, L, XL")

        raw_deps = t.get("deps")
        if not isinstance(raw_deps, list) or not all(isinstance(d, str) and d.strip() for d in raw_deps):
            errors.append(f"plan/tasks.json: stage {sid} deps must be a list of stage ids")
            deps_map[sid] = []
        else:
            deps_map[sid] = list(dict.fromkeys(raw_deps))

        raw_scope = t.get("writeScope")
        norm_scopes = []
        if not isinstance(raw_scope, list) or len(raw_scope) == 0:
            errors.append(f"PKT-SCOPE-001: stage {sid} must declare at least one writeScope entry")
        else:
            for entry in raw_scope:
                try:
                    _, pat = normalize_scope(entry)
                    norm_scopes.append(pat)
                except ValueError as exc:
                    errors.append(f"PKT-SCOPE-001: stage {sid} writeScope {entry!r} {exc}")
        scopes_map[sid] = norm_scopes

        proof = t.get("proofOfCompletion")
        if not isinstance(proof, dict):
            errors.append(
                f"MISSION-PROOF-001: stage {sid} is missing proofOfCompletion with required objective proof criteria"
            )
        else:
            bad_proof_keys = sorted(set(proof.keys()) - PROOF_KEYS)
            if bad_proof_keys:
                errors.append(
                    f"MISSION-PROOF-001: stage {sid} proofOfCompletion has unknown key(s): {', '.join(bad_proof_keys)}"
                )
            obj = proof.get("objective")
            if not isinstance(obj, list) or len(obj) == 0 or not all(isinstance(x, str) and x.strip() for x in obj):
                errors.append(
                    f"MISSION-PROOF-001: stage {sid} proofOfCompletion.objective must list at least one deterministic check"
                )
            subj = proof.get("subjective")
            if subj is not None and (not isinstance(subj, list) or not all(isinstance(x, str) and x.strip() for x in subj)):
                errors.append(
                    f"MISSION-PROOF-001: stage {sid} proofOfCompletion.subjective must be a list of non-blank strings"
                )

    known = set(stage_ids)
    has_graph_error = False
    for sid in stage_ids:
        for d in deps_map.get(sid, ()):
            if d == sid:
                label = f"{sid} ({card_names[sid]})" if card_names and sid in card_names else sid
                errors.append(f"PKT-GRAPH-002: stage {label} depends on itself")
                has_graph_error = True
            elif d not in known:
                label = f"{sid} ({card_names[sid]})" if card_names and sid in card_names else sid
                errors.append(f"PKT-GRAPH-001: stage {label} depends on unknown stage {d}")
                has_graph_error = True

    cycles = find_cycles(stage_ids, deps_map)
    for members, path in cycles:
        has_graph_error = True
        if len(members) > 1:
            named = ", ".join(
                f"{m} ({card_names[m]})" if card_names and m in card_names else m
                for m in members
            )
            errors.append(f"PKT-GRAPH-002: stages {named} form a cycle: {' -> '.join(path)}")

    if not has_graph_error and stage_ids:
        waves = compute_waves(stage_ids, deps_map)
        reach = compute_reachability(stage_ids, deps_map)
        ordered_ids = sorted(stage_ids)
        for i in range(len(ordered_ids)):
            for j in range(i + 1, len(ordered_ids)):
                a, b = ordered_ids[i], ordered_ids[j]
                if a in reach[b] or b in reach[a]:
                    continue
                found = None
                for pa in scopes_map.get(a, ()):
                    if is_excluded_by_shared(pa, shared_patterns):
                        continue
                    for pb in scopes_map.get(b, ()):
                        if is_excluded_by_shared(pb, shared_patterns):
                            continue
                        hit = scopes_overlap(pa, pb)
                        if hit is not None:
                            found = hit
                            break
                    if found is not None:
                        break
                if found is not None:
                    wa, wb = waves[a], waves[b]
                    wave_note = f"wave {wa}" if wa == wb else f"waves {wa} and {wb}"
                    errors.append(
                        f"PKT-SCOPE-002: stages {a} and {b} ({wave_note}) can run at the same time and both write '{found}'. "
                        "Add a dependency, split the write scopes, or list the file in missions.sharedFiles."
                    )

    if packet_dir is not None:
        errors.extend(lint_mission_files(packet_dir, stage_ids))

    return errors


def _resolve_input(target):
    p = os.path.abspath(target)
    if os.path.isdir(p):
        tasks_path = os.path.join(p, "plan", "tasks.json")
        if not os.path.isfile(tasks_path):
            sys.exit(f"mission-lint: {tasks_path} not found")
        return tasks_path, p
    if os.path.isfile(p):
        parent = os.path.dirname(p)
        packet_dir = os.path.dirname(parent) if os.path.basename(parent) == "plan" else None
        return p, packet_dir
    sys.exit(f"mission-lint: {target}: no such file or directory")


def main(argv=None):
    args = list(sys.argv[1:] if argv is None else argv)
    shared = []
    print_stages = False
    pos = []
    i = 0
    while i < len(args):
        a = args[i]
        if a in ("-h", "--help"):
            print(__doc__)
            return 0
        if a == "--shared-file":
            if i + 1 >= len(args):
                sys.stderr.write("mission-lint: --shared-file needs a glob argument\n")
                return 2
            shared.append(args[i + 1])
            i += 2
            continue
        if a == "--print-stages":
            print_stages = True
            i += 1
            continue
        if a.startswith("--"):
            sys.stderr.write(f"mission-lint: unknown option {a}\n")
            return 2
        pos.append(a)
        i += 1

    if len(pos) != 1:
        sys.stderr.write(__doc__ + "\n")
        return 2

    tasks_path, packet_dir = _resolve_input(pos[0])
    try:
        data = json.load(open(tasks_path, encoding="utf-8"))
    except (OSError, ValueError) as exc:
        sys.stderr.write(f"mission-lint: cannot read {tasks_path}: {exc}\n")
        return 1

    errors = lint_task_plan(data, shared_files=shared, packet_dir=packet_dir)
    if errors:
        for err in errors:
            sys.stderr.write(f"mission-lint: {err}\n")
        return 1

    tasks = data["tasks"]
    deps_map = {t["id"]: t["deps"] for t in tasks}
    waves = compute_waves([t["id"] for t in tasks], deps_map)
    if print_stages:
        ordered = sorted(tasks, key=lambda t: (waves[t["id"]], int(t["id"][1:])))
        for t in ordered:
            sid = t["id"]
            proof = t["proofOfCompletion"]
            deps_str = ",".join(t["deps"]) if t["deps"] else "none"
            writes_str = ",".join(t["writeScope"])
            subj = proof.get("subjective") or []
            print(
                f"wave {waves[sid]}  {sid}  size={t['size']}  deps={deps_str}  "
                f"writes={writes_str}  objective={len(proof['objective'])}  subjective={len(subj)}  {t.get('title', '')}"
            )
    else:
        max_wave = max(waves.values()) if waves else 0
        print(f"mission-lint: ok ({len(tasks)} stages, {max_wave} waves)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
