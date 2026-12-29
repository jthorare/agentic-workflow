using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Builds '/skill value' ('$skill value' for Codex) from the card (issue 6782). No caller passes text: the skill's name and the value are checked for form, the skill must be
/// installed where the card's agent works, and the value comes from the card.
/// </summary>
internal sealed partial class ColumnSkillLine(ICardSkillOutputs outputs, IAgentSkills skills, IViewReader views, BoardRepos repos, CardFirstPlace places, ITextScrubber scrubber, ILaunchFiles files)
{
    internal async ValueTask<Result<string>> Of(BoardCardDetail card, ColumnSkill skill, CancellationToken cancellationToken)
    {
        var agent = await Runner(card, skill.Skill, cancellationToken).ConfigureAwait(false);
        if (agent.IsError)
        {
            return agent.Error;
        }

        var name = CardAgents.Typed(agent.Value, skill.Skill);
        if (skill.Input == ColumnSkillInput.None)
        {
            return name;
        }

        var value = await Value(card, skill, cancellationToken).ConfigureAwait(false);
        if (value.IsError)
        {
            return value.Error;
        }

        var line = value.Value is { } found && Argument.IsMatch(found) ? $"{name} {found}" : null;

        // why: a line the redaction would change is not the card's value any more
        return line is not null && string.Equals(scrubber.Scrub(line), line, StringComparison.Ordinal)
            ? line
            : SindriErrors.WakeSkillValue.With($"The card {card.Card.Id.Value} has no usable {Named(skill)}: a value is one word with no leading dash or @, quote or backslash; nothing was sent");
    }

    // why: no space, line break, control or format character, quote or backslash, so the line is one word after the name and the same inside the prompt hook's JSON
    [GeneratedRegex("""^[^-@\s\p{C}"'\\][^\s\p{C}"'\\]{0,999}\z""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Argument { get; }

    [GeneratedRegex("""^[A-Za-z0-9_][A-Za-z0-9_.-]{0,99}(:[A-Za-z0-9_][A-Za-z0-9_.-]{0,99})?\z""", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    internal static partial Regex Name { get; }

    private static string Named(ColumnSkill skill) => skill.Input switch
    {
        ColumnSkillInput.Pull => "pull request",
        ColumnSkillInput.Ticket => "ticket",
        ColumnSkillInput.Branch => "branch",
        ColumnSkillInput.Path => $"output '{skill.Output}' (input path)",
        ColumnSkillInput.None => "value",
        _ => "value",
    };

    private async ValueTask<Result<string?>> Value(BoardCardDetail card, ColumnSkill skill, CancellationToken cancellationToken)
    {
        if (skill is { Input: ColumnSkillInput.Path, Output: { Length: > 0 } output })
        {
            return await outputs.Find(card.Card.Id, output, cancellationToken).ConfigureAwait(false);
        }

        return Results.Success(OnCard(card, skill.Input));
    }

    private static string? OnCard(BoardCardDetail card, ColumnSkillInput input) => input switch
    {
        ColumnSkillInput.Pull => BoardPr.TryParse(card.Card.PrimaryPr, out _, out var number) ? number.ToString(CultureInfo.InvariantCulture) : null,
        ColumnSkillInput.Ticket => card.Card.IssueKey,
        ColumnSkillInput.Branch => card.Links.FirstOrDefault(static l => string.Equals(l.Kind, nameof(BoardCardLinkKind.Branch), StringComparison.OrdinalIgnoreCase))?.Reference.Split(':', 2) is [_, var branch] ? branch : null,
        ColumnSkillInput.None or ColumnSkillInput.Path => null,
        _ => null,
    };

    // the agent that gets the line, when it has the skill: the card's running or last one, else the one the card would start
    private async ValueTask<Result<string>> Runner(BoardCardDetail card, string skill, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var last = CardAgents.Last(listed.Value, card);
        var agent = last?.Target.Value ?? CardAgents.Of(card.Card);
        if (Refused(last, agent, skill) is { } refused)
        {
            return refused;
        }

        var folders = await Folders(card, last, cancellationToken).ConfigureAwait(false);
        if (folders.IsError)
        {
            return folders.Error;
        }

        return Name.IsMatch(skill) && skills.Installed(agent, skill, folders.Value, last?.Sandbox is not null)
            ? agent
            : SindriErrors.WakeSkillMissing.With($"{CardAgents.Name(agent)} loads no skill '{(Name.IsMatch(skill) ? skill : "of that form")}' for the card's agent (names match case); nothing was sent");
    }

    // why the card's agent can take no skill at all, or null
    private Error? Refused(LaunchRow? last, string agent, string skill)
    {
        var typed = Name.IsMatch(skill) ? CardAgents.Typed(agent, skill) : "a skill";
        if (!CardAgents.WithSkills.Contains(agent, StringComparer.Ordinal))
        {
            return SindriErrors.WakeSkillMissing.With($"This column runs {typed}, and {CardAgents.Name(agent)} can't run it here; nothing was sent");
        }

        // why: Sindri never types to such an agent, and an ended one comes back only by a press, so the line would wait for ever
        return last is not null && (last.Live || last.ResumableId is not null) && CardAgents.OnlyInTerminal(files.ReportsTurnEnds(last.Id), agent)
            ? SindriErrors.WakeSkillMissing.With($"This column runs {typed}, and the {CardAgents.Name(agent)} agent of this card gets messages only in its terminal. Type it there; nothing was sent")
            : null;
    }

    // the agent's own folder first; the repo's checkout for an agent that has none yet, whose worktree comes from it
    private async ValueTask<Result<IReadOnlyList<string>>> Folders(BoardCardDetail card, LaunchRow? last, CancellationToken cancellationToken)
    {
        var repo = last?.Repo;
        if (repo is null)
        {
            var found = await places.RepoOf(card, cancellationToken).ConfigureAwait(false);
            if (found.IsError && last is null)
            {
                return found.Error;   // no agent and no repo: none can start
            }

            repo = found.IsError ? null : found.Value;
        }

        var read = await repos.Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var checkout = read.Value.Where(r => string.Equals(r.Checkout.Name, repo?.Value, StringComparison.Ordinal)).Select(static r => r.Checkout.Path).FirstOrDefault();
        return Results.Success<IReadOnlyList<string>>([.. new[] { Own(last, checkout), checkout }.OfType<string>()]);
    }

    private static string? Own(LaunchRow? last, string? checkout) => last switch
    {
        null => null,
        { Folder: { } recorded } => recorded,
        _ => checkout is null ? null : LaunchFolders.Of(checkout, last.Id, recorded: null, last.Sandbox is not null),
    };
}
