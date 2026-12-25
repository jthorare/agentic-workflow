using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Projects;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Commands;

/// <summary>Reads the arguments of 'sindri linear project create|edit|update' into one <see cref="Parsed"/>, or the usage error. Nothing is sent before this passes.</summary>
internal static class LinearProjectArguments
{
    private const string Usage = "linear project create <name> --team <key>... [--description <text>] [--lead <name|id>] [--start <yyyy-MM-dd>] [--target <yyyy-MM-dd>] [--client-id <uuid>] [--json]"
        + " | linear project edit <project> [--name <text>] [--description <text>] [--lead <name|id> | --clear-lead] [--start <yyyy-MM-dd> | --clear-start] [--target <yyyy-MM-dd> | --clear-target] [--json]"
        + " | linear project update <project> <text> --health <on-track|at-risk|off-track> [--client-id <uuid>] [--json]   (add --no-start to any; a text that starts with -- goes last, after a bare --)";

    private static readonly Dictionary<string, string[]> _valued = new(StringComparer.Ordinal)
    {
        ["create"] = ["--team", "--description", "--lead", "--start", "--target", "--client-id"],
        ["edit"] = ["--name", "--description", "--lead", "--start", "--target"],
        ["update"] = ["--health", "--client-id"],
    };

    private static readonly string[] _everywhere = ["--json", "--no-start"];

    private static readonly string[] _clears = ["--clear-lead", "--clear-start", "--clear-target"];

    /// <summary>Reads the arguments after 'linear project'.</summary>
    /// <param name="args">The verb and its words and flags.</param>
    /// <returns>The command, or SND-CLI-003 with the usage line (SND-PROJECT-004 for a project that isn't a key, a url or an id).</returns>
    internal static Result<Parsed> Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length == 0 || !_valued.TryGetValue(args[0], out var valued) || Split(args[1..], valued, args[0] == "edit" ? _clears : []) is not { } parts)
        {
            return Bad();
        }

        var parsed = new Parsed(args[0], parts.Words, parts.Values, parts.Switches);
        if (!Shaped(parsed) || !Days(parsed) || !Clears(parsed))
        {
            return Bad();
        }

        if (parsed.Verb == "create")
        {
            return parsed;
        }

        var project = Project(parsed.Words[0]);
        return project.IsError ? project.Error : parsed with { Project = project.Value };
    }

    /// <summary>The route's project id for what the owner typed: a 'linear:project/&lt;id&gt;' key, a project url (its slug's id) or the bare Linear id.</summary>
    private static Result<string> Project(string typed)
    {
        if (Guid.TryParseExact(typed, "D", out _))
        {
            return typed;
        }

        var read = LinearProjectRefs.Parse(typed);
        return read.IsError ? read.Error : read.Value.Slug ?? read.Value.Key![LinearProjectWriteView.KeyPrefix.Length..];   // why: a ref has a slug or a key, and Parse gives a key only with this prefix
    }

    private static bool Shaped(Parsed parsed) => parsed.Verb switch
    {
        "create" => parsed.Words.Count == 1 && parsed.Values.ContainsKey("--team"),
        "edit" => parsed.Words.Count == 1 && (parsed.Values.Count > 0 || _clears.Any(parsed.Switches.Contains)),
        _ => parsed.Words.Count == 2 && parsed.Health is not null,
    };

    private static bool Days(Parsed parsed) => Readable(parsed, "--start") && Readable(parsed, "--target");

    private static bool Readable(Parsed parsed, string flag) => parsed.One(flag) is null || parsed.Day(flag) is not null;

    // a field is either given a value or cleared, never both
    private static bool Clears(Parsed parsed) => !_clears.Any(clear => parsed.Switches.Contains(clear) && parsed.Values.ContainsKey(clear.Replace("--clear-", "--", StringComparison.Ordinal)));

    // the words in order, each valued flag with its values, and the switches; null when a flag is unknown, lacks its value or (but for --team) is given twice
    private static (List<string> Words, Dictionary<string, List<string>> Values, HashSet<string> Switches)? Split(string[] args, string[] valued, string[] clears)
    {
        var words = new List<string>();
        var values = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var switches = new HashSet<string>(StringComparer.Ordinal);
        (args, var text) = AtDashes(args);
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                words.Add(arg);
            }
            else if (_everywhere.Contains(arg, StringComparer.Ordinal) || clears.Contains(arg, StringComparer.Ordinal))
            {
                _ = switches.Add(arg);
            }
            else if (valued.Contains(arg, StringComparer.Ordinal) && i + 1 < args.Length && (arg == "--team" || !values.ContainsKey(arg)))
            {
                values[arg] = [.. values.GetValueOrDefault(arg) ?? [], args[++i]];
            }
            else
            {
                return null;
            }
        }

        words.AddRange(text);
        return (words, values, switches);
    }

    // why: what follows a bare '--' is words, whatever it starts with
    private static (string[] Flagged, string[] Words) AtDashes(string[] args)
    {
        var at = Array.IndexOf(args, "--");
        return at < 0 ? (args, []) : (args[..at], args[(at + 1)..]);
    }

    private static Error Bad() => SindriErrors.InvalidInput.With("usage: sindri " + Usage);

    /// <summary>One command as it was typed.</summary>
    /// <param name="Verb">'create', 'edit' or 'update'.</param>
    /// <param name="Words">The words: the name, or the project (and the update's text).</param>
    /// <param name="Values">Each valued flag with its values.</param>
    /// <param name="Switches">The switches given.</param>
    internal sealed record Parsed(string Verb, List<string> Words, Dictionary<string, List<string>> Values, HashSet<string> Switches)
    {
        /// <summary>The project's id for the route; empty for a create.</summary>
        internal string Project { get; init; } = string.Empty;

        internal bool Json => Switches.Contains("--json");

        internal bool NoStart => Switches.Contains("--no-start");

        /// <summary>Reads --client-id, or makes an id: a new one on every call, so a verb asks once and keeps it.</summary>
        internal string ClientId() => One("--client-id") ?? Guid.NewGuid().ToString();

        /// <summary>The health in Linear's words, or null when it is missing or not one of the three.</summary>
        internal string? Health => One("--health") switch
        {
            "on-track" => "onTrack",
            "at-risk" => "atRisk",
            "off-track" => "offTrack",
            _ => null,
        };

        internal string? One(string flag) => Values.GetValueOrDefault(flag)?[0];

        internal DateOnly? Day(string flag) => DateOnly.TryParseExact(One(flag), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
    }
}
