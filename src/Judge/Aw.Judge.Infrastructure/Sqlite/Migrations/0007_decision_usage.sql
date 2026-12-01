-- The deciding CLI's token usage and the hook call a decision came from (issue 4256). On the decisions row, not the
-- detail row, so they outlive the detail row's pruning. input_tokens and output_tokens are what the CLI counted, NULL
-- when it reported none (a rule, Jev, an escalation, a CLI that prints no usage): unknown, never 0. model is the id the
-- CLI says it ran, NULL when it doesn't say. hook_call is AW_HOOK_CALL ('<session id>:<pid>:<t0>'), NULL when unset or
-- malformed. None of them holds prompt text or payloads. NULL on every row written before this migration.
ALTER TABLE decisions ADD COLUMN input_tokens INTEGER;
ALTER TABLE decisions ADD COLUMN output_tokens INTEGER;
ALTER TABLE decisions ADD COLUMN model TEXT;
ALTER TABLE decisions ADD COLUMN hook_call TEXT;
