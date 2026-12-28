#!/usr/bin/env bash
# src/Sindri/aot-smoke/normalize.sh WORK ROOT — the smoke's normalizer: stdin is the raw transcript, stdout what
# expected.txt pins. It drops every optional ' (last TIME)' suffix from status's services line (a service has it once it ran, which a loaded box
# reaches before 'sindri status'; any built-in can carry it), replaces this run's paths, host, hashes, pids, ports and times with fixed words, and drops doctor's
# claude-code line, the launcher and launcher:agents lines (this box's viewer and CLI paths; launcher:adoption is pinned), the setup:banners line (a Mac's only, and whether this box has terminal-notifier), the remote:daemon and remote:sleep lines (a Mac's only, and what this box's power source does), the remote:push line (it names the scratch home) and the code-index:ollama line (a live probe of this box's Ollama and embedding model) and, once a profile is approved, the context:models line (the routes name the agent CLIs this box has; the not-configured line is pinned) and the sandbox, sandbox:login, sandbox:limits, sandbox:hooks and sandbox:inner rows (whether this box can confine a Step, which agent logins it holds, its memory; they change with the box and with the mechanism the build registers) (re-probed inside Claude Code, the installed version elsewhere; the pending owner-probe lines are pinned).
# The time at the end of each doctor line (' [12 ms]', ' [1.2 s]') is dropped too: it changes with every run (#6585).
# The next run of a service the scheduler holds at start is HELD, a dash or a time: which one depends on how far this box is into the hold (#6388).
# Tests: bash scripts/tests/sindri-smoke-normalize.test.sh
set -euo pipefail
work="$1" root="$2"
sed -E -e '/^(ok|warn|fail) /s/ \[[0-9.]+ m?s\]$//' -e "s#$work#WORK#g" -e "s#$root#ROOT#g" -e "s#held by $(hostname -s)[^/ ]*#held by HOST#g" -e 's/[0-9a-f]{64}/HASH/g' -e 's/hash [0-9a-f]{6}/hash HASH6/g' -e 's/approve profile [0-9a-f]{6}/approve profile HASH6/g' \
  -e 's/pid [0-9]+/pid PID/g' -e 's#HOST/[0-9]+#HOST/PID#g' -e 's/127\.0\.0\.1:[0-9]+/127.0.0.1:PORT/g' \
  -e 's/[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9:]{8}Z/TIME/g' -e 's/\(last [0-9:]{8}Z\)/(last TIME)/g' \
  -e '/^  services  /s/ \(last TIME\)//g' \
  -e 's/cursor [0-9]+ of( head)? [0-9]+/cursor N of\1 M/g' -e 's/, (just built|[0-9]+ min old),/, AGE,/' -e 's/context\.db [0-9.]+ [KMG]?B, its log [0-9.]+ [KMG]?B/context.db SIZE, its log SIZE/' -e 's/\(sequence [0-9]+\)/(sequence SEQ)/' -e 's/ITM-[0-9A-Za-z]+/ITM-ID/g' -e 's/REQ-[0-9A-Za-z]+/REQ-ID/g' -e 's/DEC-[0-9A-Za-z]+/DEC-ID/g' -e 's/JOB-[0-9a-f]{32}/JOB-ID/g' \
  -e '/^(ok|warn) +claude-code /d' -e '/^(ok|warn) +launcher(:agents)? /d' -e '/^(ok|warn|fail) +code-index:ollama /d' -e '/^(ok|warn) +setup:banners /d' -e '/^(ok|warn) +remote:(daemon|sleep|push) /d' -e '/^(ok|warn|fail) +context:models /{/not configured/!d;}' -e '/^(ok|warn|fail) +sandbox(:[a-z]+)? /d' \
  -e 's/^((code-index-embed|code-index-main-move|context-concept-scan|context-map-refresh|context-sync-gaps|context-upkeep|index-decisions|index-embed|index-sync) +every .* next: )(-|TIME)$/\1HELD/'
