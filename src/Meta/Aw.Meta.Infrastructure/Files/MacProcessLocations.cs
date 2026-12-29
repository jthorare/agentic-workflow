using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Infrastructure.Files;

/// <summary>
/// IProcessLocations on macOS through lsof (one call, run by <see cref="MacHostReader"/>); the invokers come from lsof's parent field,
/// with the same ancestry walk as the /proc scan. lsof gives a program's name only, so the command line of every process named
/// aw-meta comes from one ps call (<see cref="PsCommandLines"/>).
/// </summary>
/// <param name="reader">Runs lsof.</param>
/// <param name="selfPid">The scanning process's id.</param>
internal sealed class MacProcessLocations(MacHostReader reader, int selfPid) : IProcessLocations
{
    // why: on a computer full of agents some aw-meta starts or ends all the time, and ps then prints "(aw-meta)" for it; three scans took about a second and met one each time
    private const int Scans = 10;
    private const int Listings = 3;   // in each scan, so the two never multiply to more than 30 calls of lsof

    // lsof prints control characters as ^A and the like, which a name holding those two characters prints too (\b \f \n \r \t have
    // escapes of their own). Outside ASCII a disk can keep a letter and its accent apart where git writes one, and aw-meta runs with
    // invariant globalization (Directory.Build.targets), where Normalize changes nothing.
    public bool CanTell(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        return directory.All(c => char.IsAscii(c) && (c >= ' ' || c is '\b' or '\f' or '\n' or '\r' or '\t'));
    }

    // A process that lsof named aw-meta and ps does not answer for has ended, or its id went to another program, between the two
    // calls. Whether it ran a gate is then unknown, and the sweep removes trees, so the machine is scanned again; it is never read as "no gate runs".
    public async ValueTask<Result<IReadOnlyList<ProcessLocation>>> Locations(IReadOnlyList<string> directories, CancellationToken cancellationToken)
    {
        for (var scan = 1; ; scan++)
        {
            var found = await Listed(directories, cancellationToken).ConfigureAwait(false);
            if (found.IsError)
            {
                return found;
            }

            var asked = PsCommandLines.Asked(found.Value);
            if (asked.Count == 0)
            {
                return found;
            }

            // the scanner is asked about too: it runs, so ps always has a line to print and its exit 1 is a failure
            var ps = await reader.CommandLines([.. asked, selfPid], cancellationToken).ConfigureAwait(false);
            if (ps.IsError)
            {
                return ps.Error;
            }

            if (Named(found.Value, asked, PsCommandLines.Parse(ps.Value)) is { } named)
            {
                return Results.Success(named);
            }

            if (scan == Scans)
            {
                return MetaErrors.HostUnreadable.With($"unavailable on macOS: ps gave no command line for a process that lsof named aw-meta, in {Scans} scans");
            }
        }
    }

    // What lsof listed, with the command line of each process asked about; null when ps left out one of them or the scanner.
    private IReadOnlyList<ProcessLocation>? Named(IReadOnlyList<ProcessLocation> found, IReadOnlyList<int> asked, IReadOnlyDictionary<int, string> lines)
    {
        var commands = new Dictionary<int, string>();
        foreach (var pid in asked)
        {
            if (!lines.TryGetValue(pid, out var line) || PsCommandLines.FromProgram(line) is not { } command)
            {
                return null;
            }

            commands[pid] = command;
        }

        return lines.ContainsKey(selfPid) ? [.. found.Select(p => commands.TryGetValue(p.Pid, out var command) ? p with { Command = command } : p)] : null;
    }

    private async ValueTask<Result<IReadOnlyList<ProcessLocation>>> Listed(IReadOnlyList<string> directories, CancellationToken cancellationToken)
    {
        var output = await Listing(directories, cancellationToken).ConfigureAwait(false);
        if (output.IsError)
        {
            return output.Error;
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

    // One lsof listing that could be read. A text on a descriptor without a type, and an "info error" on any, can be a passing state
    // of a busy process, so the machine is listed again before the sweep gives up.
    private async ValueTask<Result<string>> Listing(IReadOnlyList<string> directories, CancellationToken cancellationToken)
    {
        for (var scan = 1; ; scan++)
        {
            var listing = new LsofListing(directories);
            var output = await reader.Lsof(listing.Keep, cancellationToken).ConfigureAwait(false);
            if (output.IsError || (listing.Refusal is null && listing.Unread is null))
            {
                return output;
            }

            if (listing.Refusal is { } refusal)
            {
                return MetaErrors.HostUnreadable.With("unavailable on macOS: " + refusal);
            }

            if (scan == Listings && listing.Unread is { } text)
            {
                return MetaErrors.HostUnreadable.With($"unavailable on macOS: lsof gave a name that is not a path: \"{MacTools.Clip(text)}\"");
            }
        }
    }
}
