using System.Text.Json;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Features.Protocol.Codecs;

/// <summary>Parses a canonical hook script's stdout/stderr/exit code into a normalized <see cref="HookDecision"/>.</summary>
internal static class ScriptDecisionParser
{
    internal static HookDecision Parse(ProcessRunResult run, IHookJsonEngine json)
    {
        var trimmedOut = TrimTrailingNewlines(run.Stdout);
        var trimmedErr = TrimTrailingNewlines(run.Stderr);

        if (run.ExitCode is not (0 or 2))
        {
            var cause = run.TimedOut ? FailOpenCauses.Timeout : FailOpenCauses.HookExit(run.ExitCode);
            return new HookDecision
            {
                Verdict = HookVerdict.Allow,
                IsFailOpen = true,
                FailOpenCause = cause,
                StderrText = trimmedErr,
            };
        }

        var parsedJson = string.IsNullOrEmpty(trimmedOut) ? null : TryParseCompactObject(trimmedOut, json);
        if (run.ExitCode == 2)
        {
            return new HookDecision
            {
                Verdict = HookVerdict.Deny,
                Reason = JoinMessage(parsedJson is null ? trimmedOut : string.Empty, trimmedErr),
                StderrText = trimmedErr,
                ExitedTwo = true,
            };
        }

        return parsedJson is not null
            ? BuildFromJson(parsedJson, trimmedErr, json)
            : new HookDecision { Verdict = HookVerdict.Allow, PlainTextOutput = trimmedOut, StderrText = trimmedErr };
    }

    private static HookDecision BuildFromJson(string compactJson, string trimmedErr, IHookJsonEngine json)
    {
        var res = json.ParseObject(compactJson);
        if (!res.IsSuccess)
        {
            return HookDecision.FailOpen(FailOpenCauses.ResultUnparsable);
        }

        using var doc = res.Value;
        var root = doc.RootElement;
        var hookOut = TryGetObject(root, "hookSpecificOutput");
        var updatedObj = hookOut is { } ho ? TryGetObject(ho, "updatedInput") : null;
        var perm = hookOut is { } h1 ? CodecJson.GetString(h1, "permissionDecision") : null;
        var reason = (hookOut is { } h2 ? CodecJson.GetString(h2, "permissionDecisionReason") : null)
            ?? CodecJson.GetString(root, "reason");

        return new HookDecision
        {
            Verdict = ResolveVerdict(perm, CodecJson.GetString(root, "decision")),
            Reason = reason,
            AdditionalContext = hookOut is { } h3 ? CodecJson.GetString(h3, "additionalContext") : null,
            SystemMessage = CodecJson.GetString(root, "systemMessage"),
            UpdatedCommand = updatedObj is { } u1 ? CodecJson.GetString(u1, "command") : null,
            UpdatedInputJson = updatedObj?.GetRawText(),
            RawJsonOutput = compactJson,
            StderrText = trimmedErr,
        };
    }

    private static JsonElement? TryGetObject(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.Object ? prop : null;

    private static HookVerdict ResolveVerdict(string? perm, string? topDecision)
    {
        if (string.Equals(perm, "deny", StringComparison.Ordinal) || string.Equals(topDecision, "block", StringComparison.Ordinal))
        {
            return HookVerdict.Deny;
        }

        return string.Equals(perm, "ask", StringComparison.Ordinal) ? HookVerdict.Ask : HookVerdict.Allow;
    }

    private static string? TryParseCompactObject(string text, IHookJsonEngine json)
    {
        var parsed = json.ParseObject(text);
        if (!parsed.IsSuccess)
        {
            return null;
        }

        using var doc = parsed.Value;
        return CodecJson.WriteJson(doc.RootElement.WriteTo);
    }

    private static string JoinMessage(string stdout, string stderr)
    {
        if (!string.IsNullOrEmpty(stdout) && !string.IsNullOrEmpty(stderr))
        {
            return $"{stdout}\n{stderr}";
        }

        return !string.IsNullOrEmpty(stdout) ? stdout : stderr;
    }

    private static string TrimTrailingNewlines(string text) =>
        text.TrimEnd('\r', '\n');
}
