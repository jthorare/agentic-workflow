using System.Globalization;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>What the readers of a draft add to: the commands that come first, the servers, the files read and the lines to check.</summary>
internal sealed class DraftParts
{
    private const int MaxServers = 8;

    private readonly HashSet<string> _names = new(StringComparer.Ordinal) { "services", "install" };

    internal List<WorkshopStep> Commands { get; } = [];

    internal List<WorkshopStep> Servers { get; } = [];

    /// <summary>The servers that show a page for sure: Vite and Next.</summary>
    internal HashSet<string> Pages { get; } = new(StringComparer.Ordinal);

    internal SortedSet<string> From { get; } = new(StringComparer.Ordinal);

    internal List<string> Notes { get; } = [];

    /// <summary>Adds a server under a name of its own, made of <paramref name="wanted"/>.</summary>
    /// <returns>The name, or null when the draft has enough servers.</returns>
    internal string? Server(string wanted, IReadOnlyList<string> run, string? dir, string? settings)
    {
        if (Servers.Count == MaxServers)
        {
            Note(string.Create(CultureInfo.InvariantCulture, $"Only the first {MaxServers} servers are drafted."));
            return null;
        }

        var name = Name(wanted);
        Servers.Add(new WorkshopStep(name, WorkshopStepKind.Server, run, dir, "/", settings));
        return name;
    }

    internal void Note(string line)
    {
        if (!Notes.Contains(line, StringComparer.Ordinal))
        {
            Notes.Add(line);
        }
    }

    private string Name(string wanted)
    {
#pragma warning disable CA1308 // why: a step's name is lower-case by the file's rule
        var letters = string.Concat(wanted.ToLowerInvariant().Select(static c => char.IsAsciiLetterOrDigit(c) ? c : '-')).Trim('-');
#pragma warning restore CA1308
        var start = letters.Length > 0 && char.IsAsciiLetter(letters[0]) ? letters : "app-" + letters;
        var name = start[..Math.Min(start.Length, 36)].Trim('-');
        var free = name;
        for (var i = 2; !_names.Add(free); i++)
        {
            free = string.Create(CultureInfo.InvariantCulture, $"{name}-{i}");
        }

        return free;
    }
}
