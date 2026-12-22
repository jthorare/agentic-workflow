using System.Globalization;

namespace Aw.Sindri.Core.Handoff;

/// <summary>
/// The five lines every handoff carries (control-plane hardening PR 2, #5511): what a session needs to pick the work up cold after a model or session switch. Each line is one line of text, 1 to
/// <see cref="MaxLine"/> characters with no control character. The brief is untrusted text like the prompt, so it is stored whole and never public.
/// </summary>
/// <param name="Goal">What the work is for.</param>
/// <param name="CurrentState">Where it stands now.</param>
/// <param name="OpenFiles">The files the next session opens first.</param>
/// <param name="NextAction">The one thing to do next.</param>
/// <param name="Blockers">What stops it, or 'none'.</param>
public sealed record ColdSwitchBrief(string Goal, string CurrentState, string OpenFiles, string NextAction, string Blockers)
{
    /// <summary>The most characters one line holds.</summary>
    public const int MaxLine = 300;

    /// <summary>What is wrong with a brief, or null when it holds. A missing brief is refused too.</summary>
    /// <param name="brief">The brief, or null.</param>
    /// <returns>The problem, as a sentence with its fix; null when the brief is valid.</returns>
    public static string? Problem(ColdSwitchBrief? brief)
    {
        if (brief is null)
        {
            return "a handoff needs a 5-line brief: goal, currentState, openFiles, nextAction and blockers (fix: send 'brief', or --goal, --current-state, --open-files, --next-action and --blockers)";
        }

        foreach (var (name, line) in brief.Lines())
        {
            if (line is null || line.Trim().Length is 0 or > MaxLine || line.Any(char.IsControl))
            {
                return string.Create(CultureInfo.InvariantCulture, $"the brief's {name} is one line of 1 to {MaxLine} characters with no control character (fix: shorten it, say 'none' when there is nothing)");
            }
        }

        return null;
    }

    /// <summary>The brief as five 'Name: text' lines, the way an item body starts.</summary>
    /// <returns>The lines, joined by newlines.</returns>
    public string Render() => string.Join('\n', Lines().Select(static l => $"{l.Name}: {l.Text?.Trim()}"));

    private IEnumerable<(string Name, string? Text)> Lines() =>
    [
        ("goal", Goal), ("currentState", CurrentState), ("openFiles", OpenFiles), ("nextAction", NextAction), ("blockers", Blockers),
    ];
}
