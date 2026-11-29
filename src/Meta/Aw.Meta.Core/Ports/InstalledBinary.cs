namespace Aw.Meta.Core.Ports;

/// <summary>One binary of the installed C# build, as scripts/install-cs.sh recorded it under bin/cs/current/inputs (issue #4249).</summary>
/// <param name="Name">The binary's name (sindri, judge, ui-evidence ...), from its inputs/&lt;name&gt;.rev file.</param>
/// <param name="Revision">The commit it was published from, with a -dirty suffix when the tree had uncommitted changes.</param>
/// <param name="Paths">The git pathspecs of its inputs (inputs/&lt;name&gt;.paths), or null when the install recorded none (an install from before #4249).</param>
public sealed record InstalledBinary(string Name, string Revision, IReadOnlyList<string>? Paths)
{
    /// <summary>True when this binary's .rev or .paths file exists but can't be read: it is listed, with no revision and no paths, so health names it unknown.</summary>
    public bool Unreadable { get; init; }
}
