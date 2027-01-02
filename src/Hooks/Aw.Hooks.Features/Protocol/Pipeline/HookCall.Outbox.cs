using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{

    private string Outbox => Env("AW_OUTBOX_DIR", State + "/judge/outbox") + "/" + Sid;
    private string Queue => Outbox + ".jsonl";

    private List<JsonObject>? ReadQueue()
    {
        var text = Files.Read(Queue);
        if (text == null && Files.Exists(Queue))
        {
            return null;
        }

        var rows = new List<JsonObject>();
        var bad = false;
        foreach (var line in (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Parse(line) is { } row)
            {
                rows.Add(row);
            }
            else
            {
                if (!Files.Append(Queue + ".bad", line))
                {
                    return null;
                }

                bad = true;
            }
        }
        if (bad)
        {
            if (!SaveQueue(rows) || UnreadableFlush(rows.Count))
            {
                return null;
            }

            _ = Fail("outbox-broken-line");
        }
        return rows;
    }

    private bool UnreadableFlush(int validRows) => validRows == 0 && _name == "outbox-flush";

    private bool SaveQueue(IEnumerable<JsonObject> rows) => Files.Save(Queue, string.Concat(rows.Select(row => row.ToJsonString() + "\n")));

    internal HookDecision Flush()
    {
        if (Sid.Length == 0 || !Files.Exists(Queue))
        {
            return Allow;
        }

        using var lease = Files.Acquire(Queue + ".lock", 5000);
        if (lease == null)
        {
            return Fail("outbox-lock-timeout");
        }

        var rows = ReadQueue();
        if (rows == null)
        {
            return Fail("outbox-unreadable");
        }

        var sender = Field(Input, "teammate_name");
        var pending = rows.Where(r => Field(r, "agentType") == sender && Field(r, "held") != "true").ToList();
        if (pending.Count == 0)
        {
            return Allow;
        }

        return HoldMessages(rows, pending);
    }

    private HookDecision HoldMessages(List<JsonObject> rows, List<JsonObject> pending)
    {
        var lines = new List<string>();
        foreach (var group in pending.GroupBy(r => Field(r, "to"), StringComparer.Ordinal))
        {
            var messages = string.Join(" | ", group.Select(r => Field(r, "text")));
            lines.Add($"- to {group.Key}: {messages[..Math.Min(300, messages.Length)]}");
        }
        foreach (var row in pending)
        {
            row["held"] = true;
        }

        if (!SaveQueue(rows))
        {
            return Fail("outbox-unwritable");
        }

        return Block("Queued messages of yours were never sent. Before you stop, send one SendMessage to "
            + "each recipient below. The queued text is attached to it by itself, so write "
            + "one line and don't repeat it.\n" + string.Join('\n', lines));
    }

    internal async Task<HookDecision> Send()
    {
        var to = Field(Args, "to");
        var message = Field(Args, "message");
        if (!Tokens.OneOf(Field(Args, "type"), "", "message"))
        {
            return Allow;
        }

        if (Sid.Length == 0 || message.Length == 0)
        {
            return Fail("field-missing");
        }

        if (LaneName.Length > 0 && Tokens.OneOf(to, "main", "team-lead", MetaLane))
        {
            return Allow;
        }

        return await QueueOrSend(to, message).ConfigureAwait(false);
    }

    private async Task<HookDecision> QueueOrSend(string to, string message)
    {
        var type = Field(Input, "agent_type");
        var kind = type.Length == 0 ? "main" : Named(type) ? "teammate" : "subagent";
        var id = kind == "subagent" ? Field(Input, "agent_id") : "";
        using var lease = Files.Acquire(Queue + ".lock", 5000);
        if (lease == null)
        {
            return Fail("outbox-lock-timeout");
        }

        var rows = ReadQueue();
        if (rows == null)
        {
            return Fail("outbox-unreadable");
        }

        return await DecideSend((type, kind, id), rows, to, message).ConfigureAwait(false);
    }

    private async Task<HookDecision> DecideSend((string Type, string Kind, string Id) sender, List<JsonObject> rows, string to, string message)
    {
        var (type, kind, id) = sender;
        var mine = rows.Where(r => Field(r, "agentType") == type && IsOrUnset(r, "to", to) && SameAgent(r, id)).ToList();
        var urgent = AsksForSomething(message)
            || mine.Exists(r => Field(r, "held") == "true" || Field(r, "text") == message);
        var (decision, preRule) = urgent ? ("send", true) : await Wake(message, kind).ConfigureAwait(false);
        if (decision.Length == 0)
        {
            return Allow;
        }

        if (decision == "drop")
        {
            return Block("This was a pure ack with nothing to act on — don't send it.");
        }

        if (decision == "send" && !Debounce($"{type}/{id}>{to}", preRule))
        {
            return AttachQueue(message, type, rows, mine);
        }

        return Enqueue(type, kind, id, to, message);
    }

    // ACTION, a verdict, a blocking finding, a question, or "stop", "do not" or "don't" at the start of a sentence.
    private static bool AsksForSomething(string message) =>
        Matches(message, @"(?m)(^|[^A-Za-z])(ACTION|BLOCKING|BLOCKER|VERDICT)([^A-Za-z]|$)|\?[""')]?(\s|$)")
        || Matches(message, @"(?im)(^|[^a-z])(verdict|blocking|changes requested|request changes)([^a-z]|$)")
        || Matches(message, @"(?im)(^|[^a-z])review:?\s+(OK|blocked) at [0-9a-f]{7}|(^\s*|[.!:]\s+)(stop|do not|don't)\s");

    // An item an older version queued has no recipient or no agent id, and belongs to any.
    private static bool IsOrUnset(JsonObject row, string name, string value) => Field(row, name) is "" || Field(row, name) == value;

    // A sender without an id takes its type's items.
    private static bool SameAgent(JsonObject row, string id) => id.Length == 0 || IsOrUnset(row, "agentId", id);

    private HookDecision Enqueue(string type, string kind, string id, string to, string message)
    {
        var row = new JsonObject { ["ts"] = Timestamp, ["agentType"] = type.Length == 0 ? null : type, ["to"] = to, ["text"] = message };
        if (id.Length != 0)
        {
            row["agentId"] = id;
        }

        if (!Files.Append(Queue, row.ToJsonString()))
        {
            return Fail("outbox-unwritable");
        }

        var later = kind switch
        {
            "main" => ", and you're asked once to send it when your turn ends",
            "teammate" => ", and you're asked once to send it before you go idle",
            _ => "; nothing else sends it",
        };
        return Block("Queued, not sent: the send gate holds it back as progress, or as a quick follow-up. "
            + $"To send it now, send the same message again. Otherwise it's attached to your next message to {to}{later}.");
    }

    private bool Debounce(string key, bool urgent)
    {
        var path = Outbox + ".debounce.json";
        var now = Now.ToUnixTimeSeconds();
        var row = Parse(Files.Read(path)) ?? [];
        var delay = int.TryParse(Env("AW_SEND_GATE_DEBOUNCE_SEC"), CultureInfo.InvariantCulture, out var seconds) ? seconds : 90;
        if (!urgent && now >= Number(row, key) && now - Number(row, key) < delay)
        {
            return true;
        }

        row[key] = now;
        _ = Files.Save(path, row.ToJsonString());
        return false;
    }

    // PreRule: the judge settled it by a rule (an explicit blocker or a decision request), so it never waits.
    private async Task<(string Decision, bool PreRule)> Wake(string message, string kind)
    {
        var data = new JsonObject { ["text"] = message, ["senderKind"] = kind };
        Attach(data, message);
        var r = await Judge(["wake-gate"], data).ConfigureAwait(false);
        if (r.ExitCode != 0) { _ = Fail(string.Create(CultureInfo.InvariantCulture, $"judge-exit-{r.ExitCode}")); return ("", false); }
        var row = Parse(r.Stdout);
        var decision = Field(row, "decision");
        if (decision.Length == 0)
        {
            _ = Fail(row == null ? "judge-output-unparsable" : "judge-decision-missing");
        }

        return (decision, Field(row, "reason_code") == "pre-rule" || Field(row, "reasonCode") == "pre-rule");
    }

    private HookDecision AttachQueue(string message, string type, List<JsonObject> rows, List<JsonObject> mine)
    {
        if (mine.Count == 0)
        {
            return Allow;
        }

        var digest = mine.Select(r => Field(r, "text")).Where(t => t != message && (t.Length < 40 || !message.Contains(t, StringComparison.Ordinal)))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (!SaveQueue(rows.Except(mine)))
        {
            return Fail("outbox-unwritable");
        }

        if (digest.Count == 0)
        {
            return Allow;
        }

        var sender = type.Length == 0 ? "the main session" : type;
        Args["message"] = $"{message}\n\n[queued progress, now attached] from {sender}:\n- " + string.Join("\n- ", digest);
        return Allow with { UpdatedInputJson = Args.ToJsonString() };
    }

}
