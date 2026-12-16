---
timeout_seconds: 300
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill, Agent, Bash, Write, Edit]
tags: [new-slice, routing, natural]
---

Add a CancelParcel use case to the Parcels package: cli command `cancel`, and the first test should say it refuses a delivered parcel.
