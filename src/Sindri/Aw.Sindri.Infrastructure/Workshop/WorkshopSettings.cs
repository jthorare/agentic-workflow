using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Reads a settings file: 'NAME=value' lines, with '#' comments, 'export ' and quotes. A message names a line, never what is in it.</summary>
internal static partial class WorkshopSettings
{
    /// <summary>The variables a step's settings file sets; none for a step without one.</summary>
    /// <param name="root">The worktree, with links resolved.</param>
    /// <param name="step">The step.</param>
    /// <returns>The variables, or SND-WORKSHOP-002.</returns>
    internal static Result<IReadOnlyDictionary<string, string>> Of(string root, WorkshopStep step) =>
        step.Settings is { } file ? Read(root, file) : new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Reads the file. Its place is looked up now, not when the plan was read.</summary>
    /// <param name="root">The worktree, with links resolved.</param>
    /// <param name="shown">Its path as the workshop file writes it.</param>
    /// <returns>The variables, or SND-WORKSHOP-002.</returns>
    private static Result<IReadOnlyDictionary<string, string>> Read(string root, string shown)
    {
        if (WorkshopPlace.Of(root, shown) is not { } file)
        {
            return SindriErrors.WorkshopFileInvalid.With($"the settings file {shown} leads out of the repo");
        }

        try
        {
            var bytes = WorkshopPlace.Bytes(file);
            return bytes.Length > WorkshopPlace.MaxBytes ? SindriErrors.WorkshopFileInvalid.With($"the settings file {shown} is larger than 64 KB") : Parse(Encoding.UTF8.GetString(bytes), shown);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return SindriErrors.WorkshopFileInvalid.With($"the settings file {shown} can't be read");
        }
    }

    /// <summary>Reads the text of a settings file.</summary>
    /// <param name="text">The text.</param>
    /// <param name="shown">The file's name for a message.</param>
    /// <returns>The variables, or SND-WORKSHOP-002.</returns>
    internal static Result<IReadOnlyDictionary<string, string>> Parse(string text, string shown)
    {
        var all = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (at, raw) in text.ReplaceLineEndings("\n").Split('\n').Index())
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var match = Line.Match(line);
            if (!match.Success || Value(match.Groups["value"].Value) is not { } value)
            {
                return SindriErrors.WorkshopFileInvalid.With(string.Create(CultureInfo.InvariantCulture, $"line {at + 1} of the settings file {shown} isn't NAME=value"));
            }

            var name = match.Groups["name"].Value;
            if (!WorkshopEnvironment.MaySet(name))
            {
                return SindriErrors.WorkshopFileInvalid.With(string.Create(CultureInfo.InvariantCulture, $"line {at + 1} of the settings file {shown} sets a variable that decides which program runs"));
            }

            all[name] = value;
        }

        return all;
    }

    private static string? Value(string text)
    {
        if (text.Length > 0 && text[0] is '\'' or '"')
        {
            var end = text.LastIndexOf(text[0]);
            var rest = text[(end + 1)..].TrimStart();
            if (end == 0 || (rest.Length > 0 && rest[0] != '#'))
            {
                return null;   // no closing quote, or more text after it
            }

            var inside = text[1..end];
            return text[0] == '"' ? inside.Replace("\\n", "\n", StringComparison.Ordinal).Replace("\\\"", "\"", StringComparison.Ordinal) : inside;
        }

        var comment = text.IndexOf(" #", StringComparison.Ordinal);
        return (comment < 0 ? text : text[..comment]).TrimEnd();
    }

    [GeneratedRegex("^(?:export\\s+)?(?<name>[A-Za-z_][A-Za-z0-9_]*)\\s*=\\s*(?<value>.*)\\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Line { get; }
}
