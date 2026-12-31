using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The agents a person can pick, of <see cref="FakeSindriApi"/>.</summary>
internal sealed partial class FakeSindriApi
{
    /// <summary>Gets or sets what AgentChoices answers.</summary>
    internal AgentChoicesView Choices { get; set; } = new(
    [
        new AgentChoiceView("antigravity", "Antigravity", CanStart: false, "not signed in", [new("neon-low", "Neon Low")]),
        new AgentChoiceView("claude-code", "Claude Code", CanStart: true, Models: [new("haiku", "Haiku"), new("opus", "Opus")]),
        new AgentChoiceView("codex", "Codex", CanStart: true, Models: [], ModelsProblem: "its model list could not be read"),
    ]);

    /// <summary>Refuses the read of the agents when set.</summary>
    internal Error? ChoicesError { get; set; }

    /// <summary>When set, the read of the agents waits for it.</summary>
    internal TaskCompletionSource? ChoicesGate { get; set; }

    public async Task<Result<AgentChoicesView>> AgentChoices(Uri api, CancellationToken cancellationToken)
    {
        if (ChoicesGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(true);
        }

        return ChoicesError is { } refused ? refused : Choices;
    }
}
