using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Workshop.Core;

namespace Aw.Workshop.Infrastructure;

/// <summary>Reads a settings file: 'NAME=value' lines, with '#' comments, 'export ' and quotes. A message names a line, never what is in it.</summary>
internal static partial class WorkshopSettings
{
    /// <summary>Reads the file.</summary>
    /// <param name="root">The worktree, with links resolved.</param>
    /// <param name="shown">Its path as the workshop file writes it.</param>
    /// <returns>The file, also when it isn't there, or SND-WORKSHOP-002.</returns>
    internal static Result<WorkshopSettingsFile> Read(string root, string shown)
    {
        if (WorkshopPlace.Of(root, shown) is not { } file)
        {
            return WorkshopErrors.WorkshopFileInvalid.With($"the settings file {shown} leads out of the repo");
        }

        try
        {
            var bytes = WorkshopPlace.Bytes(file);
            if (bytes.Length > WorkshopPlace.MaxBytes)
            {
                return WorkshopErrors.WorkshopFileInvalid.With($"the settings file {shown} is larger than 64 KB");
            }

            var values = Parse(Encoding.UTF8.GetString(bytes), shown);
            return values.IsError ? values.Error : new WorkshopSettingsFile(shown, Convert.ToHexStringLower(SHA256.HashData(bytes)), values.Value);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return WorkshopSettingsFile.Missing(shown);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return WorkshopErrors.WorkshopFileInvalid.With($"the settings file {shown} can't be read");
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
                return WorkshopErrors.WorkshopFileInvalid.With(
                    string.Create(CultureInfo.InvariantCulture,
                        $"line {at + 1} of the settings file {shown} isn't NAME=value"));
            }

            var name = match.Groups["name"].Value;
            if (!WorkshopVariables.MaySet(name))
            {
                const string fix = "(fix: take the line out, or write the variable into the step's \"run\", where the person sees it)";
                return WorkshopErrors.WorkshopFileInvalid.With(
                    string.Create(CultureInfo.InvariantCulture,
                        $"line {at + 1} of the settings file {shown} sets {name}, which can make a program load other code {fix}"));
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

    [GeneratedRegex("^(?:export\\s+)?(?<name>[A-Za-z_][A-Za-z0-9_]{0,199})\\s*=\\s*(?<value>.*)\\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Line { get; }
}
