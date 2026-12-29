using Aw.Kernel;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launch.Argv;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Mcp;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The command line of the Mate's agent (issues 5966, 5696): the switches and Sindri's tools, the conversation, the model, and the first task last.</summary>
internal static class MateArguments
{
    private const string Antigravity = "antigravity";
    private const string Codex = "codex";
    private static readonly StepRef _mate = new("mate", "mate");

    /// <summary>The command line.</summary>
    /// <param name="agent">The agent.</param>
    /// <param name="conversation">The conversation it goes on with.</param>
    /// <param name="choice">The model and the effort, or null.</param>
    /// <param name="args">The Mate's own arguments, start-report arguments, and first task.</param>
    /// <returns>The arguments with the program first; SND-LAUNCH-013 for an agent that takes no model.</returns>
    internal static Result<string[]> Of(AgentEntry agent, MateConversation conversation, MateChoice? choice, MateStartArgs args)
    {
        var model = StepForms.Arguments(agent, new StepArgs(choice?.Model, Policy: null, _mate), policyFilePath: null);
        if (model.IsError)
        {
            return model.Error;
        }

        string[] chosen = [.. model.Value, .. Effort(agent, choice?.Effort)];
        string[] first = args.Task is null ? [] : Is(agent, Antigravity) ? ["--prompt-interactive", args.Task] : [args.Task];

        // why: agy stops reading flags at the conversation and the prompt; the other two take them after 'resume <id>' and '--resume <id>' too
        string[] rest = Is(agent, Antigravity)
            ? [.. chosen, .. conversation.Arguments, .. args.Report]
            : [.. conversation.Arguments, .. args.Report, .. chosen];
        return BypassFlags.AfterBin([agent.Bin, .. args.Own, .. rest, .. first], agent).ToArray();
    }

    internal sealed record MateStartArgs(IReadOnlyList<string> Own, IReadOnlyList<string> Report, string? Task);

    /// <summary>The arguments that name the Mate's tools, and its instructions where the agent takes them on the command line.</summary>
    internal static string[] Own(AgentEntry agent, string mcpConfig, int forwarderPort, string instructions) => agent.Id.Value switch
    {
        Antigravity => [],
        Codex => ["-c", $"mcp_servers.{McpScope.ServerName}.url={McpLaunchConfig.Toml(MateFolder.ForwarderUrl(forwarderPort))}"],
        _ => ["--mcp-config", mcpConfig, "--strict-mcp-config", "--append-system-prompt", instructions],
    };

    // an Antigravity model has its strength in its id
    private static string[] Effort(AgentEntry agent, string? effort) => (effort, agent.Id.Value) switch
    {
        ({ } hard, "claude-code") => ["--effort", hard],
        ({ } hard, Codex) => ["-c", $"model_reasoning_effort={McpLaunchConfig.Toml(hard)}"],
        _ => [],
    };

    private static bool Is(AgentEntry agent, string id) => string.Equals(agent.Id.Value, id, StringComparison.Ordinal);
}
