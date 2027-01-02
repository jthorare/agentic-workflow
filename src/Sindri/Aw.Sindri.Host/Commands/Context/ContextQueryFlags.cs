using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Contracts.Context;

namespace Aw.Sindri.Host.Commands.Context;

/// <summary>Validate CLI flags before sending the query. ContextClientRulesTests checks these limits against the engine.</summary>
internal static class ContextQueryFlags
{
    internal const int MaxDepth = 8;
    internal const int MaxSubgraphGet = 20;
    internal const int MaxEncodedText = 6_000;
    internal const string RepoMessage = "a repo goes with a diff only (it names the repo whose commits the range is read in)";
    internal const string DepthMessage = "depth must be a whole number of 0 or more (deeper than 8 is read as 8)";
    internal const string NodeMessage = "a node anchor names a node key, alias or name of 1 to 2000 characters";
    internal const string ShapeMessage = "ask exactly one of: text, node, item or symbol";
    internal const string ConceptMessage = "concept names a pin: its id or 'concept:<id>' (see context_concepts, rows with pinned: true)";
    internal const string DiffMessage = "a diff names two commit shas joined by '..' (base..head, 7 to 64 lower-case hex characters each); "
        + "resolve the refs to shas first: branch names, tags, HEAD, '~', '^' and '...' are not accepted";

    internal static bool FitsQueryUrl(string value) => Uri.EscapeDataString(value).Length <= MaxEncodedText;

    internal static bool IsRange(string value) =>
        value.Split("..", StringSplitOptions.None) is [var start, var end] && IsSha(start) && IsSha(end);

    private static bool IsSha(string value) =>
        value.Length is >= 7 and <= 64 && value.All(static c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    internal static Result<int?> ParseDepth(string? text)
    {
        if (text is null)
        {
            return (int?)null;
        }

        var digits = text.Length > 0 && text[0] is '-' or '+' ? text[1..] : text;
        if (digits.Length == 0 || !digits.All(char.IsAsciiDigit))
        {
            return ContextApiErrors.QueryInvalid.With(DepthMessage);
        }

        return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) && value >= 0
            ? Math.Min(value, MaxDepth)
            : ContextApiErrors.QueryInvalid.With($"{DepthMessage}; {(text.Length <= 12 ? text : "that value")} is out of range");
    }
}
