namespace Aw.Sindri.Host.Commands;

/// <summary>One parsed 'sindri workshop …' line.</summary>
/// <param name="Verb">show, approve, draft, start, status or stop.</param>
/// <param name="Operand">The hash of 'approve' or 'draft', the run of 'stop' and 'status'; null for the others.</param>
/// <param name="Repo">--repo.</param>
/// <param name="Worktree">--worktree.</param>
/// <param name="Json">--json.</param>
/// <param name="NoWait">--no-wait of 'start'.</param>
internal sealed record WorkshopVerbLine(string Verb, string? Operand, string? Repo, string? Worktree, bool Json, bool NoWait = false)
{
    /// <summary>Reads the words after 'workshop'.</summary>
    /// <param name="words">The words.</param>
    /// <returns>The line, or null when it isn't one of the verbs' forms.</returns>
    internal static WorkshopVerbLine? Parse(IReadOnlyList<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        if (words.Count == 0)
        {
            return null;
        }

        var line = new WorkshopVerbLine(words[0], Operand: null, Repo: null, Worktree: null, Json: false);
        for (var i = 1; i < words.Count; i++)
        {
            var value = i + 1 < words.Count ? words[i + 1] : null;
            var next = words[i] switch
            {
                "--json" => line with { Json = true },
                "--no-wait" => line with { NoWait = true },
                "--repo" when value is not null => line with { Repo = words[++i] },
                "--worktree" when value is not null => line with { Worktree = words[++i] },
                var word when line.Operand is null && word is not ['-', ..] => line with { Operand = word },
                _ => null,
            };
            if (next is null)
            {
                return null;
            }

            line = next;
        }

        return line.Fits ? line : null;
    }

    /// <summary>Gets whether it is about the app itself, not about its steps.</summary>
    internal bool IsRun => Verb switch
    {
        "start" or "status" or "stop" => true,
        _ => false,
    };

    private bool Fits => Verb switch
    {
        "start" => Operand is null,
        "show" => Operand is null && !NoWait,
        "draft" => !NoWait,
        "status" => !NoWait && Repo is null && Worktree is null,
        "stop" => Operand is not null && !NoWait && Repo is null && Worktree is null,
        "approve" => Operand is not null && !NoWait,
        _ => false,
    };
}
