#!/usr/bin/env python3
"""Create or update board cards for each pull request in a design packet."""

import argparse
import json
import re
import shlex
import subprocess
import sys
from pathlib import Path


SINDRI_TIMEOUT_S = 60
NOTES_MAX = 8000
PROOF_LINE_MAX = 300
# The closing phases and their exit checks (skills/_shared/closing-sweeps.md, word for word); write_packet.py reads them too.
SWEEPS = [
    ("Performance sweep", "Exit check: every data or interactive surface has a measured time in the real app at or under its budget. "
     "A miss passes only when the owner accepts it in writing (a D-number)."),
    ("Bug sweep", "Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. "
     "A second walk of every surface finds nothing new."),
]
# The last phase. Sindri's close check looks for a card with this title (BoardProofTemplates.AuditCard) and reads these three metrics from its proof.
AUDIT = ("Post-ship perf & sprawl audit", "Exit check: one proof, taken on a branch of main after the last merge, shows three things. 'Live delivery': the main flow works end to end in the running product; unit tests don't count. 'Sprawl': 0 open findings (dead shims, duplicate code, duplicate docs) in the project's merged diff. 'Perf': latency, memory, build time or tokens, measured before the first PR and after the last.")
AUDIT_CRITERIA = [
    {"metric": "Live delivery", "baseline": "not proven", "target": "works end to end in the running product", "kind": "objective", "audit": "liveDelivery"},
    {"metric": "Sprawl", "baseline": "not swept", "target": "0 open findings in the merged diff", "kind": "objective", "audit": "sprawl"},
    {"metric": "Perf", "baseline": "measured before the first PR", "target": "measured after the last PR, at or under its budget", "kind": "objective", "audit": "performance"},
]


def _run_sindri(args: list[str]) -> dict:
    try:
        proc = subprocess.run(
            ["sindri", *args],
            capture_output=True,
            text=True,
            check=False,
            timeout=SINDRI_TIMEOUT_S,
        )
    except subprocess.TimeoutExpired:
        sys.stderr.write(f"sindri did not answer within {SINDRI_TIMEOUT_S} s\n")
        sys.exit(1)
    except FileNotFoundError:
        sys.stderr.write("sindri is not installed\n")
        sys.exit(1)
    if proc.returncode != 0:
        if proc.stderr:
            sys.stderr.write(proc.stderr)
            if not proc.stderr.endswith("\n"):
                sys.stderr.write("\n")
        else:
            sys.stderr.write(f"sindri {' '.join(args)} failed with exit code {proc.returncode}\n")
        sys.exit(1)
    try:
        return json.loads(proc.stdout)
    except json.JSONDecodeError as exc:
        sys.stderr.write(f"invalid JSON from sindri {' '.join(args)}: {exc}\n")
        sys.exit(1)


def _one_line_title(number: int, raw_title: str) -> str:
    cleaned = " ".join(str(raw_title).split())
    title = f"PR {number}: {cleaned}"
    while len(title.encode("utf-16-le")) // 2 > 300:
        title = title[:-1]
    return title


def _join_notes(head: list[str], tail: list[str]) -> str:
    """The tail (Plan:, Packet:) always survives the server's note limit; the head is cut to fit."""
    end = "\n".join(tail)
    start = "\n".join(line for line in head if line)[: max(0, NOTES_MAX - len(end) - 1)]
    return f"{start}\n{end}" if start else end[:NOTES_MAX]


def _proof_lines(entry: dict) -> list[str]:
    lines = []
    for item in entry.get("proof_criteria") or []:
        if item.get("kind") != "objective":
            continue
        line = " ".join(f"Proof: {item.get('metric')}: {item.get('baseline')} -> {item.get('target')}".split())
        lines.append(line if len(line) <= PROOF_LINE_MAX else line[: PROOF_LINE_MAX - 3] + "...")
    return lines


def _build_notes(packet_dir: Path, entry: dict) -> str:
    change = str(entry.get("change", "")).strip()
    needs = entry.get("needs") or []
    if needs:
        needs_line = "Needs first: " + ", ".join(f"PR {n}" for n in needs)
    else:
        needs_line = "Needs nothing"
    pr_rel = entry.get("pr") or f"prs/pr-{int(entry['number']):02d}.md"
    plan_path = (packet_dir / pr_rel).resolve()
    return _join_notes([change, needs_line, *_proof_lines(entry)], [f"Plan: {plan_path}", f"Packet: {packet_dir}"])


def _add_card(args: argparse.Namespace, who: str, title: str, local_key: str, wave: int, notes: str) -> str:
    """Create the card (or find it by its local key) and give a card without notes its wave label and notes."""
    add_args = ["board", "card", "add", args.board, "--title", title, "--local-key", local_key]
    if args.column:
        add_args.extend(["--column", args.column])
    add_args.append("--json")

    card = _run_sindri(add_args).get("card") or {}
    card_id = str(card.get("id", ""))
    if not card.get("notes"):
        _run_sindri(["board", "card", "details", card_id, "--labels", f"wave {wave}", "--notes", notes, "--json"])
    else:
        labels = [x.strip() for x in str(card.get("labels") or "").split(",") if x.strip()]
        expected_label = f"wave {wave}"
        if expected_label not in labels:
            shown = ", ".join(labels) if labels else "none"
            sys.stderr.write(
                f"warning: {who}: the card's labels are '{shown}', the packet says {expected_label}; the card is left as it is\n"
            )
    return card_id


def _add_closing(args: argparse.Namespace, packet_dir: Path, slug: str, cards: list[dict]) -> None:
    wave = max(int(c["wave"]) for c in cards) + 1
    needs = "Needs first: " + ", ".join(f"PR {n}" for n in sorted(int(c["number"]) for c in cards))
    phases = [*(SWEEPS if args.with_sweeps else []), AUDIT]
    for index, (name, check) in enumerate(phases):
        title = name.title()
        after = f"Runs after the {phases[index - 1][0].title()} card." if index else ""
        notes = _join_notes([needs, after, check], [f"Packet: {packet_dir}"])
        card_id = _add_card(args, title, title, f"{slug}-{re.sub('[^a-z]+', '-', name.lower())}", wave, notes)
        print(f"wave {wave}  {card_id}  {title}")


def _print_board_definition(packet_dir: Path, board: str) -> None:
    """Only prints the command: the CLI has no 'board definition' verb yet."""
    path = packet_dir / "board" / "board.yaml"
    if not path.is_file():
        return
    found = re.search(r"^id:[ \t]*[\"']?([^\"'#\s]+)", path.read_text(encoding="utf-8"), re.M)
    if not found:
        sys.stderr.write(f"warning: {path} has no 'id:' line; no apply command to print\n")
        return
    command = shlex.join(["sindri", "board", "definition", "apply", found.group(1), "--board", board])
    print(f"board definition (works once shared boards are built): {command}")


def main() -> int:
    parser = argparse.ArgumentParser(description="Create board cards from a design packet.")
    parser.add_argument("packet_dir", help="Path to the design packet directory")
    parser.add_argument("--board", required=True, help="Target board ID")
    parser.add_argument("--column", help="Optional target column name")
    parser.add_argument("--with-sweeps", action="store_true", help="Also create the performance and bug sweep cards; the post-ship audit card is always made")
    args = parser.parse_args()

    packet_dir = Path(args.packet_dir).resolve()
    packet_path = packet_dir / "packet.json"
    if not packet_path.is_file():
        sys.stderr.write(f"packet.json not found in {packet_dir}\n")
        return 1

    try:
        packet = json.loads(packet_path.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError) as exc:
        sys.stderr.write(f"failed to read {packet_path}: {exc}\n")
        return 1

    cards = packet.get("cards")
    if cards is None:
        sys.stderr.write("packet.json has no 'cards' field; run write_packet.py again\n")
        return 1
    if not cards:
        print("the packet has no pull requests")
        _print_board_definition(packet_dir, args.board)
        return 0

    slug = str(packet.get("slug") or packet_dir.name)
    ordered = sorted(cards, key=lambda c: (int(c["wave"]), int(c["number"])))

    for entry in ordered:
        number = int(entry["number"])
        wave = int(entry["wave"])
        title = _one_line_title(number, entry.get("title", ""))
        card_id = _add_card(args, f"PR {number}", title, f"{slug}-pr-{number}", wave, _build_notes(packet_dir, entry))
        print(f"wave {wave}  PR {number}  {card_id}  {title}")

    _add_closing(args, packet_dir, slug, ordered)
    _print_board_definition(packet_dir, args.board)
    return 0


if __name__ == "__main__":
    sys.exit(main())
