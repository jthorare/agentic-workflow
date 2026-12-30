namespace Aw.Sindri.Host.Commands;

/// <summary>One parsed 'sindri workshop …' line.</summary>
/// <param name="Verb">show, approve or draft.</param>
/// <param name="Operand">The hash of 'approve' or 'draft'; null for show and for reading a draft.</param>
/// <param name="Repo">--repo.</param>
/// <param name="Worktree">--worktree.</param>
/// <param name="Json">--json.</param>
internal sealed record WorkshopVerbLine(string Verb, string? Operand, string? Repo, string? Worktree, bool Json)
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

    private bool Fits => Verb switch
    {
        "show" => Operand is null,
        "draft" => true,
        "approve" => Operand is not null,
        _ => false,
    };
}
