using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.BindAgent;

/// <summary>The shape of a bind: at least one of issue, PR and card; each in its own form; a Rex block that passes <see cref="RexBlockId"/>. There is no session field to check: a bind never names one.</summary>
internal sealed partial class BindAgentValidator : IValidator<BindAgentRequest>
{
    public Result<Unit> Validate(BindAgentRequest value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Problem(value) is { } problem ? SindriErrors.InvalidInput.With(problem) : Unit.Value;
    }

    private static string? Problem(BindAgentRequest value) => true switch
    {
        _ when value.Issue is null && value.Pr is null && value.Card is null => "give at least one of issue, pr and card (fix: sindri session bind --issue AW-4916)",
        _ when value.Issue is { } issue && !IssueKey.IsMatch(issue) => "the issue is a tracker key such as AW-4916",
        _ when value.Pr is { } pr && !PullRequest.IsMatch(pr) => "the PR is owner/name#number, such as jthorare/agentic-workflow#4916",
        _ when value.Card is { } card && !BoardCardId.TryFrom(card, out _) => "the card is a board card id (1 to 128 of letters, digits, '.', '_', ':' and '-')",
        _ when value.RexBlock is { } block && !RexBlockId.IsValid(block) => "the Rex block is the REX_BLOCK of your own environment (1 to 128 of letters, digits, '_', '.', ':' and '-')",
        _ when value.Title is { } title && (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 200) => "the title must be 1 to 200 non-whitespace characters",
        _ => null,
    };

    [GeneratedRegex("^[A-Z][A-Z0-9]{1,9}-[0-9]{1,7}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex IssueKey { get; }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,99}/[A-Za-z0-9._-]{1,100}#[1-9][0-9]{0,8}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PullRequest { get; }
}
