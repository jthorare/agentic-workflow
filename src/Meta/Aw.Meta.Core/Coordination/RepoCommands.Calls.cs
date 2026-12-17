using System.Globalization;
using Aw.Kernel;
using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Watch;

namespace Aw.Meta.Core.Coordination;

// How each call runs: the heartbeat a watch poll writes before it, and the stop after a poll's first network failure (#4903).
public sealed partial class RepoCommands
{
    private Func<ValueTask>? _beat;
    private Outage? _outage;

    /// <summary>The same calls, each preceded by <paramref name="beat"/>: a watch poll makes many calls, and its heartbeat must not wait for all of them (#4903).</summary>
    /// <param name="beat">Runs before every call.</param>
    /// <returns>A copy that beats.</returns>
    public RepoCommands Beating(Func<ValueTask> beat) => new(runner, paths) { _cancellation = _cancellation, _limit = _limit, _beat = beat, _outage = _outage };

    /// <summary>
    /// The same calls, stopped by the first network failure: once a call of this copy timed out or failed on a transient network error
    /// (<see cref="TransientGhError"/>), every later call fails at once with that error instead of running to its own limit (#4903).
    /// </summary>
    /// <returns>A copy with its own failure record.</returns>
    public RepoCommands FailingFast() => new(runner, paths) { _cancellation = _cancellation, _limit = _limit, _beat = _beat, _outage = new Outage() };

    // Every call goes through here: the beat first, then the call, unless an earlier call of a failing-fast copy already met a network failure.
    // Output that reached the cap is refused here, before any caller reads it. A call that also timed out still stops a failing-fast copy.
    private async ValueTask<Result<CommandResult>> Call(CommandRequest request)
    {
        if (_beat is not null)
        {
            await _beat().ConfigureAwait(false);
        }

        if (_outage?.First is { } first)
        {
            return MetaErrors.CommandFailed.With($"{string.Join(' ', request.Argv.Take(3))}: skipped after a network failure of this poll ({first})");
        }

        var ran = await runner.Run(request, _cancellation).ConfigureAwait(false);
        if (_outage is not null && ran.IsSuccess && NetworkFailure(request, ran.Value) is { } failure)
        {
            _outage.First = failure;
        }

        return ran.IsSuccess && WholeOutput.IsCut(ran.Value) ? OverTheCap(request) : ran;
    }

    private static Error OverTheCap(CommandRequest request) => MetaErrors.CommandFailed.With(string.Create(
        CultureInfo.InvariantCulture,
        $"{string.Join(' ', request.Argv.Take(3))}: output over the cap of {WholeOutput.CharacterCap} characters, so its start is missing and it was not read"));

    // The failure text when a call timed out or failed on a transient network error; null for any other result.
    private static string? NetworkFailure(CommandRequest request, CommandResult result)
    {
        var what = string.Join(' ', request.Argv.Take(3));
        if (result.TimedOut)
        {
            return what + ": timed out";
        }

        var text = FirstLine(result.Stderr.Length > 0 ? result.Stderr : result.Stdout);
        return result.ExitCode != 0 && TransientGhError.IsTransient(result.Stderr) ? what + ": " + text : null;
    }

    // The first network failure a failing-fast copy met; shared by the copies made from it.
    private sealed class Outage
    {
        public string? First { get; set; }
    }
}
