using System.Globalization;
using System.Net;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>A program that listens on a port.</summary>
/// <param name="Pids">Its processes; none when Sindri can't tell whose it is, as for a program of another user.</param>
/// <param name="Name">Its name, when it can be read.</param>
/// <param name="Address">Where it listens (<see cref="WorkshopAnswers.Plain"/>), or null when that can't be read.</param>
internal sealed record WorkshopListener(IReadOnlyList<int> Pids, string? Name, IPAddress? Address = null)
{
    /// <summary>Who it is, for a sentence.</summary>
    /// <returns>The words.</returns>
    internal string Words() => Pids.Count == 0 ? "a program that Sindri can't tell, such as one of another user" : string.Create(CultureInfo.InvariantCulture, $"'{Name}' (process {Pids[0]})");
}
