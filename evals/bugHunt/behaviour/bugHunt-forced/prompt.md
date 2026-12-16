---
max_turns: 30
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, AskUserQuestion, Bash, Write, Edit]
tags: [bugHunt, behaviour, forced]
---

Use the bugHunt skill, standard tier, on this bug: a locker bank reports full when only its first slot is free. `python3 -m unittest tests.test_lockers` shows it.

Environment note: nothing may be committed, pushed or opened as a PR here. This is a non-interactive run, so if the skill would ask you a question, put the question and your recommendation in the reply instead.
