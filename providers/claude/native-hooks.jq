# Fold only toolkit commands into the dispatcher. Keep other groups and their matchers.
def event:
  {PreToolUse:"pre-tool-use", PostToolUse:"post-tool-use", PostToolUseFailure:"post-tool-use-failure",
   Stop:"stop", SessionStart:"session-start", SessionEnd:"session-end", UserPromptSubmit:"user-prompt-submit",
   SubagentStart:"subagent-start", SubagentStop:"subagent-stop", PermissionRequest:"permission-request",
   Notification:"notification", TeammateIdle:"teammate-idle"}[.];

def names:
  (.command // "") as $c |
  if ($c | endswith("# aw:winch")) then ["winch"]
  elif ($c | endswith("# aw:native")) then
    [ $c | capture("--only (?<ids>[^ ]+)").ids | split(",")[] ]
  elif ($c | test("^['\" ]?(~|\\$HOME|/[^;|&]+)?/\\.claude/hooks/")) then
    [ $c | scan("/\\.claude/hooks/([a-z0-9-]+)\\.sh") | .[0] | select(. as $s | $known | index($s)) | select(. != "hook-run") ]
  else [] end;

def collapse($slug):
  ([.[]?.hooks[]? | names[]] + (if $slug == "pre-tool-use" or $slug == "stop" then ["winch"]
      elif $slug == "session-start" then ["retention"] else [] end) |
    map(select(. != "fleet-state" or $fleet == "1")) |
    unique | join(",")) as $handlers |
  if $handlers == "" then [.[]? | .hooks = [.hooks[]? | select(names == [])] | select(.hooks | length > 0)]
  else
    [ .[]? | .hooks = [.hooks[]? | select(names == [])] | select(.hooks | length > 0) ] +
    [{hooks:[{type:"command", command:(($bin | @sh) + " " + $slug + " --provider claude --only " + $handlers + " # aw:native"), timeout:30}]}]
  end;

.hooks.Stop //= [] |
.hooks.PreToolUse //= [] |
.hooks |= with_entries((.key | event) as $slug | if $slug then .value |= collapse($slug) else . end)
