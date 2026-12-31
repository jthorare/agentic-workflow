# Fold only toolkit commands into the dispatcher. Keep other groups and their matchers.
def event:
  {PreToolUse:"pre-tool-use", PostToolUse:"post-tool-use", PostToolUseFailure:"post-tool-use-failure",
   Stop:"stop", SessionStart:"session-start", SessionEnd:"session-end", UserPromptSubmit:"user-prompt-submit",
   SubagentStart:"subagent-start", SubagentStop:"subagent-stop", PermissionRequest:"permission-request",
   Notification:"notification", TeammateIdle:"teammate-idle"}[.];

def names:
  (.command // "") as $c |
  if ($c | endswith("# aw:probe")) then ["probe-log"]
  elif ($c | endswith("# aw:winch")) then ["winch"]
  elif ($c | endswith("# aw:native")) then
    [ $c | capture("--only (?<ids>[^ ]+)").ids | split(",")[] ]
  elif ($c | test("^['\" ]?(~|\\$HOME|/[^;|&]+)?/\\.claude/hooks/")) then
    [ $c | scan("/\\.claude/hooks/([a-z0-9-]+)\\.sh") | .[0] | select(. as $s | $known | index($s)) | select(. != "hook-run") ]
  else [] end;

def collapse($slug):
  ([.[]?.hooks[]? | names[]] + (if $slug == "pre-tool-use" or $slug == "stop" then ["winch"]
      elif $slug == "session-start" then ["retention"] else [] end) |
    map(select(. != "fleet-state" or $fleet == "1")) |
    unique) as $handlers |
  def dispatch($ids; $tag):
    {hooks:[{type:"command", command:(($bin | @sh) + " " + $slug + " --provider claude --only " + ($ids | join(",")) + " # aw:" + $tag), timeout:30}]};
  ($handlers - ["probe-log"]) as $shared |
  [ .[]? | .hooks = [.hooks[]? | select(names == [])] | select(.hooks | length > 0) ] +
  [ if $shared != [] then dispatch($shared; "native") else empty end,
    # Also split probes written by older migrations, which lost the tool matcher.
    if $handlers | index("probe-log") then
      dispatch(["probe-log"]; "probe") |
      if $slug == "pre-tool-use" or $slug == "post-tool-use" then .matcher = "Agent|SendMessage" else . end
    else empty end ];

.hooks.Stop //= [] |
.hooks.PreToolUse //= [] |
.hooks |= with_entries((.key | event) as $slug | if $slug then .value |= collapse($slug) else . end)
