fire_rate: 3/3
delta: 0.33
last_run: 2026-12-19
pr: #5558

Run 20261219T103613-77048 (1 run per case, preamble off, readonly git): both natural cases fired and the near-miss did not, which is right.
- delta: 0.67 with the skill, 0.33 without. Every behaviour run, with and without the skill, hit the 480-second limit, so the end-of-run checks (the written plan, the aw-result block) had no final message to read. This PR raises the limit to 900 seconds.
- A rerun at 900 seconds (20261219T150207-58252) is void: every run made 1 turn in about 12 minutes while the model provider answered "unknown provider for model". Re-run once it answers.
