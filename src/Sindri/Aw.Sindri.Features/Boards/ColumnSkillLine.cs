using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.SkillCatalog;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Builds '/skill value arguments' ('$skill value arguments' for Codex) (issue 6782). The value comes from the card and the arguments from the column's rule; both and the skill's name are checked for form, the skill must be
/// installed where the card's agent works.
/// </summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed partial class ColumnSkillLine(ICardSkillOutputs outputs, IAgentSkills skills, IBoardViewReader views,
    BoardRepos repos, CardFirstPlace places, ITextScrubber scrubber, ILaunchSignals files)
{
    internal async ValueTask<Result<string>> Of(BoardCardDetail card, ColumnSkill skill, CancellationToken cancellationToken)
    {
        var agent = await Runner(card, skill.Skill, cancellationToken).ConfigureAwait(false);
        if (agent.IsError)
        {
            return agent.Error;
        }

        var name = CardAgents.Typed(agent.Value, skill.Skill);

        // why: the save checks them too; a rule from before a stricter check, or from an edited ledger, sends nothing
        if (!ColumnSkillArgs.Usable(skill.Args) || Whole(name, skill.Args) is not { } bare)
        {
            return SindriErrors.WakeSkillValue.With($"The column's fixed arguments for {name} can't be typed, or look like a secret. Save the column's skill again with other ones; nothing was sent");
        }

        return skill.Input == ColumnSkillInput.None ? bare : await WithValue(card, skill, name, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<string>> WithValue(BoardCardDetail card, ColumnSkill skill, string name, CancellationToken cancellationToken)
    {
        var value = await Value(card, skill, cancellationToken).ConfigureAwait(false);
        if (value.IsError)
        {
            return value.Error;
        }

        return value.Value is { } found && Argument.IsMatch(found) && Whole($"{name} {found}", skill.Args) is { } line
            ? line
            : SindriErrors.WakeSkillValue.With($"The card {card.Card.Id.Value} has no usable {Named(skill)}: a value is one word with no leading dash or @, quote or backslash; nothing was sent");
    }

    // why: a line the redaction would change is not what the card and the rule say any more
    private string? Whole(string start, string? args)
    {
        var line = args is null ? start : $"{start} {args}";
        return string.Equals(scrubber.Scrub(line), line, StringComparison.Ordinal) ? line : null;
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
        ColumnSkillInput.Path when IsSpec(skill) => "spec, a .md path in the repo from an evidence link (input path)",
        ColumnSkillInput.Path => $"output '{skill.Output}' (input path)",
        ColumnSkillInput.None => "value",
        _ => "value",
    };

    private async ValueTask<Result<string?>> Value(BoardCardDetail card, ColumnSkill skill, CancellationToken cancellationToken)
    {
        if (skill.Input != ColumnSkillInput.Path)
        {
            return Results.Success(OnCard(card, skill.Input));
        }

        var reported = await outputs.Find(card.Card.Id, OutputName(skill), cancellationToken).ConfigureAwait(false);
        if (reported.IsError || !IsSpec(skill))
        {
            return reported;
        }

        var path = reported.Value ?? CardSpecPath.Linked(card);
        return Results.Success(path is not null && CardSpecPath.Safe(path) ? path : null);
    }

    private static string OutputName(ColumnSkill skill) => string.IsNullOrEmpty(skill.Output) ? CardSpecPath.Output : skill.Output;

    private static bool IsSpec(ColumnSkill skill) => string.Equals(OutputName(skill), CardSpecPath.Output, StringComparison.Ordinal);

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
        var resolved = last is not null
            ? Results.Success(last.Target.Value)
            : await CardAgents.Of(card.Card, repos.Profiles, cancellationToken).ConfigureAwait(false);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        var agent = resolved.Value;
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
        return CardAgents.WaitsInTerminal(last, agent, files)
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
