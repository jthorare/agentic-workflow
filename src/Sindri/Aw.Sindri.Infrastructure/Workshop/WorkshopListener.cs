using System.Globalization;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>A program that listens on a port.</summary>
/// <param name="Pids">Its processes; none when it belongs to another user.</param>
/// <param name="Name">Its name, when it can be read.</param>
internal sealed record WorkshopListener(IReadOnlyList<int> Pids, string? Name)
{
    /// <summary>Who it is, for a sentence.</summary>
    /// <returns>The words.</returns>
    internal string Words() => Pids.Count == 0 ? "a program of another user" : string.Create(CultureInfo.InvariantCulture, $"'{Name}' (process {Pids[0]})");
}
