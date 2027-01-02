using System.Text.Json.Nodes;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launch.Argv;

namespace Aw.Sindri.Features.StartSession;

/// <summary>
/// What a one-off session's environment holds (agents spec §15.4): HOME, PATH, USER, LANG, LC_*, SHELL, TERM, the agent's home variable and its sign-in variable when set, and AW_FLEET_DIR and AW_STATE_DIR
/// so the fleet hook writes where Sindri reads. Sindri's tokens, every other AW_ variable and GH_TOKEN never pass. AW_SINDRI_ONEOFF=1 is set, so the sindri CLI
/// inside never calls as the person, though it runs as the same Unix user and could read the human token file (#3466).
/// </summary>
internal static class AgentEnvironment
{
    private static readonly string[] _common =
    [
        "HOME", "PATH", "USER", "LANG", "SHELL", "TERM",
        "LC_ALL", "LC_CTYPE", "LC_COLLATE", "LC_MESSAGES", "LC_MONETARY", "LC_NUMERIC", "LC_TIME",
        "AW_FLEET_DIR", "AW_STATE_DIR",
    ];

    internal static IReadOnlyDictionary<string, string> Of(IEnvironmentReader environment, AgentId agent)
    {
        var names = agent.Value switch
        {
            "claude-code" => [.. _common, "CLAUDE_CONFIG_DIR", "ANTHROPIC_API_KEY"],
            "codex" => [.. _common, "CODEX_HOME", "OPENAI_API_KEY"],
            _ => _common,
        };
        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            if (environment.Get(name) is { } value)
            {
                env[name] = value;
            }
        }

        env["AW_SINDRI_ONEOFF"] = "1";
        return env;
    }

    /// <summary>
    /// The argv: the agent's executable, then the interactive prompt for agy or the prompt after '--' as one element, so a prompt that starts with '-' arrives as typed. No prompt starts the agent at its own prompt.
    /// agy also gets <paramref name="folder"/> as a trusted workspace for this session ('--settings' is never saved), because in a folder it doesn't know it asks and waits (issue 6551).
    /// </summary>
    internal static IReadOnlyList<string> Argv(AgentEntry agent, string? prompt, string folder, string? model = null)
    {
        var argv = WithModel(WithPrompt(agent, prompt), agent, model);
        return BypassFlags.AfterBin(IsAntigravity(agent) ? Trusting(argv, folder) : argv, agent);
    }

    // why: before '--' and agy's prompt flag, where the agents stop reading flags. The preflight has checked that the agent takes this model.
    private static IReadOnlyList<string> WithModel(IReadOnlyList<string> argv, AgentEntry agent, string? model) =>
        model is not null && ListedModels.Arguments(agent, model) is { IsSuccess: true } form
            ? [argv[0], .. form.Value, .. argv.Skip(1)]
            : argv;

    private static bool IsAntigravity(AgentEntry agent) => agent.Id.Value == "antigravity";

    private static IReadOnlyList<string> WithPrompt(AgentEntry agent, string? prompt) =>
        string.IsNullOrEmpty(prompt) ? [agent.Bin]
        : IsAntigravity(agent) ? [agent.Bin, "--prompt-interactive", prompt] : [agent.Bin, "--", prompt];

    // why: before the prompt flag, where agy stops reading flags
    private static IReadOnlyList<string> Trusting(IReadOnlyList<string> argv, string folder) =>
        [argv[0], "--settings", new JsonObject { ["trustedWorkspaces"] = new JsonArray(folder) }.ToJsonString(), .. argv.Skip(1)];
}
