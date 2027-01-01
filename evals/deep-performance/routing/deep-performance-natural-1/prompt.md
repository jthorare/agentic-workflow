---
max_turns: 8
timeout_seconds: 300
allowed_tools: [Read, Glob, Grep, Skill, Bash, Write]
tags: [deep-performance, routing, natural]
---

Our checkout reservation endpoint falls over at 250 writes/s with p95 over 1.8s and 400 live WebSocket viewers dropping behind. Small tweaks will not get us a 20x jump; we need a real load benchmark, a native Rust reference to see the hardware limit, and a full architectural plan that deploys safely with zero parity drift.
