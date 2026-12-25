using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Testing;

/// <summary>
/// Lists of the profile in memory, over a profile whose 'context.sources.github.repos' holds "acme/web" and whose 'owner' is a single value. A plan's text has one line per list; <see cref="Save"/>
/// only counts. Kept honest by <see cref="ProfileListWriterContract"/>.
/// </summary>
public sealed class FakeProfileListWriter : IProfileListWriter, IProfileKeyWriter
{
    private const string Path = "/home/profile.yaml";

    private readonly Dictionary<string, string[]> _lists = new(StringComparer.Ordinal) { ["context.sources.github.repos"] = ["acme/web"] };

    /// <summary>Gets the keys and entries planned, in order.</summary>
    public IList<(string Key, string Item)> Planned { get; } = [];

    /// <summary>Gets how many plans were saved.</summary>
    public int Saves { get; private set; }

    /// <inheritdoc/>
    public Result<ProfileKeyEdit> PlanAdd(string keyPath, string item)
    {
        ArgumentNullException.ThrowIfNull(keyPath);
        ArgumentNullException.ThrowIfNull(item);
        if (keyPath.Split('.').Any(static p => p.Length == 0) || item.AsSpan().ContainsAny('\n', '\r'))
        {
            return SindriErrors.InvalidInput.With("a dotted key and a one-line entry");
        }

        if (keyPath.StartsWith("owner.", StringComparison.Ordinal))
        {
            return SindriErrors.ProfileInvalid.With("'owner' holds a single value");
        }

        Planned.Add((keyPath, item));
        var lists = new Dictionary<string, string[]>(_lists, StringComparer.Ordinal) { [keyPath] = [.. _lists.GetValueOrDefault(keyPath) ?? [], item] };
        return new ProfileKeyEdit(Path, string.Join('\n', lists.Select(static l => l.Key + ": [" + string.Join(", ", l.Value) + "]")), Changed: true);
    }

    /// <inheritdoc/>
    public Result<string> Save(ProfileKeyEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        Saves++;
        return edit.Path;
    }

    /// <inheritdoc/>
    public Result<ProfileKeyEdit> Plan(string keyPath, string value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public Result<ProfileKeyEdit> PlanText(string keyPath, string value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public Result<ProfileKeyEdit> PlanTexts(IReadOnlyList<(string KeyPath, string Value)> values) => throw new NotSupportedException();

    /// <inheritdoc/>
    public Result<ProfileKeyEdit> PlanRemove(string keyPath) => throw new NotSupportedException();
}
