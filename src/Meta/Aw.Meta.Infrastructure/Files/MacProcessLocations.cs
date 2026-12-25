using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Infrastructure.Files;

/// <summary>IProcessLocations on macOS through lsof (one call, run by <see cref="MacHostReader"/>); the invokers come from lsof's parent field, with the same ancestry walk as the /proc scan.</summary>
/// <param name="reader">Runs lsof.</param>
/// <param name="selfPid">The scanning process's id.</param>
internal sealed class MacProcessLocations(MacHostReader reader, int selfPid) : IProcessLocations
{
    // lsof prints control characters as ^A and the like, which a name holding those two characters prints too (\b \f \n \r \t have
    // escapes of their own). Outside ASCII a disk can keep a letter and its accent apart where git writes one, and aw-meta runs with
    // invariant globalization (Directory.Build.targets), where Normalize changes nothing.
    public bool CanTell(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        return directory.All(c => char.IsAscii(c) && (c >= ' ' || c is '\b' or '\f' or '\n' or '\r' or '\t'));
    }

    public async ValueTask<Result<IReadOnlyList<ProcessLocation>>> Locations(IReadOnlyList<string> directories, CancellationToken cancellationToken)
    {
        var listing = new LsofListing(directories);
        var output = await reader.Lsof(listing.Keep, cancellationToken).ConfigureAwait(false);
        if (output.IsError)
        {
            return output.Error;
        }

        if (listing.Refusal is { } refusal)
        {
            return MetaErrors.HostUnreadable.With("unavailable on macOS: " + refusal);
        }

        if (!output.Value.EndsWith('\n'))
        {
            return MetaErrors.HostUnreadable.With("unavailable on macOS: the lsof listing is empty or ends inside a line");
        }

        var found = LsofOutput.Parse(output.Value);
        if (!found.Any(e => e.Location.Pid == selfPid))
        {
            return MetaErrors.HostUnreadable.With("unavailable on macOS: lsof did not list the scanning process, so the listing is not whole");
        }

        // lsof's R field is each process's parent: the scanner and the shells that ran it are never evidence that another command is running
        var invokers = ProcessAncestry.Chain(selfPid, found.Where(e => e.Ppid > 0).ToDictionary(e => e.Location.Pid, e => e.Ppid));
        return Results.Success<IReadOnlyList<ProcessLocation>>([.. found.Select(e => invokers.Contains(e.Location.Pid) ? e.Location with { IsInvoker = true } : e.Location)]);
    }
}
