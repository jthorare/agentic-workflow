---
max_turns: 30
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, AskUserQuestion, Bash, Write, Edit]
tags: [new-slice, behaviour, forced]
---

Use the new-slice skill: package Parcels, slice CancelParcel, behavior refuses_a_delivered_parcel, surface cli, command `cancel`, no new ids or ports.

Environment note: nothing may be committed, pushed or opened as a PR here. This is a non-interactive run, so if the skill would ask you a question, put the question and your recommendation in the reply instead.
