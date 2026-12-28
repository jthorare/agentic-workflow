#!/usr/bin/env python3
"""Create or update board cards for each pull request in a design packet."""

import argparse
import json
import subprocess
import sys
from pathlib import Path


SINDRI_TIMEOUT_S = 60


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


def _build_notes(packet_dir: Path, entry: dict) -> str:
    change = str(entry.get("change", "")).strip()
    needs = entry.get("needs") or []
    if needs:
        needs_line = "Needs first: " + ", ".join(f"PR {n}" for n in needs)
    else:
        needs_line = "Needs nothing"
    pr_rel = entry.get("pr") or f"prs/pr-{int(entry['number']):02d}.md"
    plan_path = (packet_dir / pr_rel).resolve()
    lines = [
        change,
        needs_line,
        f"Plan: {plan_path}",
        f"Packet: {packet_dir}",
    ]
    return "\n".join(line for line in lines if line)[:8000]


def main() -> int:
    parser = argparse.ArgumentParser(description="Create board cards from a design packet.")
    parser.add_argument("packet_dir", help="Path to the design packet directory")
    parser.add_argument("--board", required=True, help="Target board ID")
    parser.add_argument("--column", help="Optional target column name")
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
        return 0

    slug = str(packet.get("slug") or packet_dir.name)
    ordered = sorted(cards, key=lambda c: (int(c["wave"]), int(c["number"])))

    for entry in ordered:
        number = int(entry["number"])
        wave = int(entry["wave"])
        title = _one_line_title(number, entry.get("title", ""))
        local_key = f"{slug}-pr-{number}"

        add_args = [
            "board", "card", "add", args.board,
            "--title", title,
            "--local-key", local_key,
        ]
        if args.column:
            add_args.extend(["--column", args.column])
        add_args.append("--json")

        res = _run_sindri(add_args)
        card = res.get("card") or {}
        card_id = str(card.get("id", ""))
        if not card.get("notes"):
            notes = _build_notes(packet_dir, entry)
            _run_sindri([
                "board", "card", "details", card_id,
                "--labels", f"wave {wave}",
                "--notes", notes,
                "--json",
            ])
        else:
            raw_labels = card.get("labels") or ""
            labels = [x.strip() for x in str(raw_labels).split(",") if x.strip()]
            expected_label = f"wave {wave}"
            if expected_label not in labels:
                shown = ", ".join(labels) if labels else "none"
                sys.stderr.write(
                    f"warning: PR {number}: the card's labels are '{shown}', the packet says {expected_label}; the card is left as it is\n"
                )
        print(f"wave {wave}  PR {number}  {card_id}  {title}")

    return 0


if __name__ == "__main__":
    sys.exit(main())
