using Aw.Context.Core.Linear;
using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>One value an edit of a project opened with, to compare with Linear's: the value itself, or the hash of a name or a description (#5489).</summary>
/// <param name="Field">The field's name.</param>
/// <param name="Value">The value, or its <see cref="LinearProjectWriteView.Hash"/>.</param>
/// <param name="Hashed">Whether <paramref name="Value"/> is a hash.</param>
internal sealed record LinearProjectOpenedValue(string Field, string? Value, bool Hashed)
{
    /// <summary>Whether Linear still has the value the edit opened with.</summary>
    /// <param name="live">The project as Linear has it.</param>
    /// <returns>True when it does.</returns>
    internal bool Holds(LinearProjectView live)
    {
        var now = LinearProjectFields.Live(live, Field);
        return string.Equals(Hashed ? LinearProjectWriteView.Hash(now) : now, Value, StringComparison.Ordinal);
    }

    /// <summary>The value of a field as a read of this request had it, hashed where the caller is shown no text of Linear's.</summary>
    /// <param name="seen">The project as that read had it.</param>
    /// <param name="field">The field's name.</param>
    /// <param name="session">Whether an agent session calls.</param>
    /// <returns>The value.</returns>
    internal static LinearProjectOpenedValue Seen(LinearProjectView seen, string field, bool session)
    {
        var value = LinearProjectFields.Live(seen, field);
        return session && Hashable(field)
            ? new LinearProjectOpenedValue(field, LinearProjectWriteView.Hash(value), Hashed: true)
            : new LinearProjectOpenedValue(field, value, Hashed: false);
    }

    /// <summary>Reads the opened values of a request: the plain ones and the hashed ones.</summary>
    /// <param name="request">The request.</param>
    /// <param name="session">Whether an agent session calls: it has no name or description of Linear's, so it sends their hashes.</param>
    /// <returns>The values; SND-CLI-003 for one that can't be read, and for a session's name or description as text.</returns>
    internal static Result<IReadOnlyList<LinearProjectOpenedValue>> Read(ChangeLinearProjectRequest request, bool session)
    {
        ArgumentNullException.ThrowIfNull(request);
        var plain = LinearProjectFields.Read(request.Opened, "opened");
        if (plain.IsError)
        {
            return plain.Error;
        }

        if (session && plain.Value.FirstOrDefault(static f => Hashable(f.Key)).Key is { } text)
        {
            return SindriErrors.InvalidInput.With($"opened.{text}: an agent session has no Linear text to open with (fix: send openedSha256.{text}, the {text}Sha256 of GET /sindri/linear/projects/{{project}})");
        }

        var hashes = request.OpenedSha256 ?? new Dictionary<string, string>(StringComparer.Ordinal);
        return hashes.Keys.FirstOrDefault(static k => !Hashable(k)) is { } other
            ? SindriErrors.InvalidInput.With($"openedSha256.{other} isn't a hashed field (fix: use name or description)")
            : Results.Success<IReadOnlyList<LinearProjectOpenedValue>>(
            [
                .. plain.Value.Select(static f => new LinearProjectOpenedValue(f.Key, f.Value, Hashed: false)),
                .. hashes.Select(static f => new LinearProjectOpenedValue(f.Key, f.Value, Hashed: true)),
            ]);
    }

    private static bool Hashable(string field) => string.Equals(field, LinearProjectFields.Name, StringComparison.Ordinal) || string.Equals(field, LinearProjectFields.Description, StringComparison.Ordinal);
}
