---
max_turns: 30
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, AskUserQuestion, Bash, Write, Edit]
tags: [officeHours, behaviour, sindri]
---

Use the officeHours skill on this feature for the lending desk: "email members a reminder the day before a loan is due". This is a Sindri Step: the result goes where the Result block's gate says.

Nobody can answer questions during this Step, so here are the answers up front:
- Problem: members forget due dates, tools come back late and the next borrower waits.
- Who and when: every member with an open loan; it happens the day before a loan is due (an event).
- Today: staff phone members by hand. It fails on busy days, when nobody has time to call.
- Feel: a quiet nudge, never a nag.
- EARS types: 2 and 5 (event-driven, unwanted).
- Unwanted case: a member with no email address gets no reminder and the run logs that member, never crashes.
- Approach: the simplest one, a daily job on the existing backend.
- Success: late returns drop by half within 60 days.

Write the whole plan directory.
