using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{

    private readonly HookEnvelope _event;
    private readonly HookRuntime _runtime;
    private readonly CancellationToken _ct;
    private readonly string _name;

    internal HookCall(HookEnvelope envelope, HookRuntime runtime, string name, CancellationToken token)
    {
        _event = envelope;
        _runtime = runtime;
        _ct = token;
        _name = name;
    }

    private string Env(string key, string fallback = "") => _runtime.Environment.GetVariable(key) is { Length: > 0 } v ? v : fallback;
    private string State => Env("AW_STATE_DIR", Home.Length == 0 ? "" : Home + "/.agentic-workflow");
    private string Home => Env("HOME");
    private string DirectoryFor(string key, string subdir) => Files.ResolveEnvOrStateSubdir(key, subdir) ?? throw new InvalidOperationException();
    private string Sindri => DirectoryFor("AW_SINDRI_HOME", "sindri-app");
    private string Sessions => DirectoryFor("AW_JUDGE_SESSIONS_DIR", "judge/sessions");
    private string Sid => _event.SessionId?.Value ?? "";
    private string Cwd => _event.WorkingDirectory is { Length: > 0 } dir ? dir : ".";
    private string Command => _event.Command ?? "";
    private string Tool => _event.ToolName ?? "";
    private string Event => HookEventKindNames.ToCanonicalName(_event.Event);
    private DateTimeOffset Now => _runtime.Clock.GetUtcNow();
    private IHookState Files => _runtime.State;
    private JsonObject Input => field ??= Parse(_event.CanonicalJson) ?? [];
    private JsonObject Args => Input["tool_input"] as JsonObject ?? [];
    private static string Field(JsonNode? obj, string name) => (obj as JsonObject)?[name]?.ToString() ?? "";
    private static JsonObject? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try { return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { MaxDepth = 128 }) as JsonObject; }
        catch (JsonException) { return null; }
    }

    private static bool Matches(string text, string pattern) => Regex.IsMatch(text, pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
    private static HookDecision Allow => HookDecision.NeutralAllow();
    private static HookDecision Text(string text) => Allow with { PlainTextOutput = text.TrimEnd() };
    private static HookDecision Note(string text) => Allow with { AdditionalContext = text };
    private static HookDecision Block(string text) => HookDecision.Deny(text);
    private HookDecision Fail(string cause)
    {
        if (cause != "field-missing" || Env("AW_FAILOPEN_INPUT_LOGGED") != "1")
        {
            _runtime.Log.Write(new(_name, cause, _event.Provider));
        }

        return HookDecision.FailOpen(cause);
    }

    private string PolicyMode(string id)
    {
        var stem = id.Replace('/', '-');
        var key = "AW_POLICY_" + stem.Replace('-', '_').ToUpperInvariant() + "_MODE";
        var value = Env(key).Trim();
        if (value.Length == 0)
        {
            value = Files.Read(State + "/policy/" + stem + ".mode")?.Trim() ?? "";
        }

        if (value.Length == 0)
        {
            value = InstalledMode(id);
        }

        return Tokens.OneOf(value, "off", "block") ? value : "advisory";
    }

    private string InstalledMode(string id)
    {
        var folder = Env("AW_HOOKS_DIR", Home + "/.claude/hooks");
        var policies = Parse(Files.Read(folder + "/policy/interventions.json"))?["policies"] as JsonObject;
        var policy = policies?[id] as JsonObject;
        var value = Field(policy, "mode");
        return value == "block" && policy?["evidence"] == null ? "advisory" : value;
    }

    private int Budget(string key, int fallback) => int.TryParse(Env(key), CultureInfo.InvariantCulture, out var value) && value >= 0
        ? Math.Clamp(value, 1, 60000) : fallback;

    internal HookDecision Interrupted() =>
        Tokens.OneOf(_name, "prompt-sort", "sindri-tasks") ? Allow : Fail(FailOpenCauses.HostTerm);

    internal bool HostTerminated { get; private set; }

    private async Task<ProcessRunResult> Run(string exe, string[] args, string? stdin = null, int ms = 3000, IReadOnlyDictionary<string, string?>? env = null)
    {
        var result = await _runtime.Processes.RunAsync(new ProcessRunRequest
        {
            FileName = exe,
            Arguments = args,
            WorkingDirectory = Cwd == "." ? null : Cwd,
            StdinText = stdin,
            Timeout = TimeSpan.FromMilliseconds(ms),
            EnvironmentVariables = env,
        }, _ct).ConfigureAwait(false);
        if (result.HostTerminated)
        {
            HostTerminated = true;
            throw new OperationCanceledException(_ct);
        }

        return result;
    }

    private async Task<string> Git(params string[] args)
    {
        var result = await Run("git", args, env: new Dictionary<string, string?>(StringComparer.Ordinal) { ["GIT_NO_LAZY_FETCH"] = "1" }).ConfigureAwait(false);
        if (result.TimedOut)
        {
            throw new OperationCanceledException(_ct);
        }

        return result.ExitCode == 0 ? result.Stdout.TrimEnd() : "";
    }

    internal async Task<HookDecision> Legacy()
    {
        var dir = Env("AW_HOOKS_DIR", _event.Provider == ProviderKind.Claude ? Home + "/.claude/hooks" : State + "/hooks");
        var path = dir + "/" + _name + ".sh";
        if (!Files.Exists(path))
        {
            return Fail("hook-script-missing");
        }

        var run = await Run("/bin/bash", _name == "probe-log" ? [path, Event] : [path], _event.CanonicalJson, 20000,
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["AW_HOOK_PROVIDER"] = ProviderKindNames.ToWireName(_event.Provider),
            }).ConfigureAwait(false);
        return Codecs.ScriptDecisionParser.Parse(run, _runtime.Json) with { RawJsonOutput = null };
    }

}
