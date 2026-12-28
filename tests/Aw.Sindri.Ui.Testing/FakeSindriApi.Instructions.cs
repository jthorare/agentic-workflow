using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Instructions;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The standing instructions of the fake: one text for every agent and one per board, trimmed on write as Sindri does.</summary>
internal sealed partial class FakeSindriApi
{
    private readonly Dictionary<string, string> _standing = new(StringComparer.Ordinal);
    private readonly List<StandingTextBody> _standingWrites = [];

    /// <summary>The text for every agent, as stored.</summary>
    public string StandingAll { get; set; } = string.Empty;

    /// <summary>When set, the read answers this error.</summary>
    public Error? StandingReadError { get; set; }

    /// <summary>When set, the write answers this refusal and stores nothing.</summary>
    public Error? StandingWriteError { get; set; }

    /// <summary>When set, the next write waits for it before it answers.</summary>
    public Task? StandingWriteHold { get; set; }

    /// <summary>When set, the next read takes its answer when asked and hands it over only when this ends.</summary>
    public Task? StandingReadHold { get; set; }

    /// <summary>What each write asked for, in order.</summary>
    public IReadOnlyList<StandingTextBody> StandingWrites { get { lock (_gate) { return [.. _standingWrites]; } } }

    /// <summary>False is a Sindri from before texts had versions: it gives none and ignores the one a write names.</summary>
    public bool StandingHasVersions { get; set; } = true;

    /// <summary>The version of a stored text, as Sindri works it out.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The version.</returns>
    public static string StandingVersion(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];

    private static Error StandingStale(string current) => new Error("SND-STANDING-001", ErrorKind.Conflict, "The text changed since it was read")
        .WithExtension("currentText", JsonElement.Parse($"\"{JsonEncodedText.Encode(current)}\""))
        .WithExtension("currentVersion", JsonElement.Parse($"\"{StandingVersion(current)}\""));

    /// <summary>Stores a board's text, as the command line does.</summary>
    /// <param name="board">The board id.</param>
    /// <param name="text">Its text.</param>
    public void SetStandingBoard(string board, string text)
    {
        lock (_gate)
        {
            _standing[board] = text;
        }
    }

    public async Task<Result<StandingTextsView>> StandingInstructions(Uri api, string? board, CancellationToken cancellationToken)
    {
        var answer = StandingAnswer(api, board);
        if (StandingReadHold is { } hold)
        {
            StandingReadHold = null;
            await hold.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        return answer;
    }

    private Result<StandingTextsView> StandingAnswer(Uri api, string? board)
    {
        if (NotReceived<StandingTextsView>(api) is { } unanswered)
        {
            return unanswered;
        }

        lock (_gate)
        {
            if (StandingReadError is { } refused)
            {
                return refused;
            }

            var own = board is null ? string.Empty : _standing.GetValueOrDefault(board, string.Empty);
            return StandingHasVersions
                ? new StandingTextsView(StandingAll, own, StandingVersion(StandingAll), StandingVersion(own))
                : new StandingTextsView(StandingAll, own);
        }
    }

    public async Task<Result<StandingTextSaved>> SetStandingInstructions(Uri api, StandingTextBody body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (NotReceived<StandingTextSaved>(api) is { } unanswered)
        {
            return unanswered;
        }

        if (StandingWriteHold is { } hold)
        {
            StandingWriteHold = null;
            await hold.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        lock (_gate)
        {
            if (StandingWriteError is { } refused)
            {
                _standingWrites.Add(body);
                return refused;
            }

            var current = body.Board is { } named ? _standing.GetValueOrDefault(named, string.Empty) : StandingAll;
            if (StandingHasVersions && body.BaseVersion is { } from && !string.Equals(from, StandingVersion(current), StringComparison.Ordinal))
            {
                return StandingStale(current);
            }

            _standingWrites.Add(body);

            var text = body.Text.Trim();
            if (body.Board is { } board)
            {
                _standing[board] = text;
            }
            else
            {
                StandingAll = text;
            }

            return new StandingTextSaved(body.Board, text.Length, StandingHasVersions ? StandingVersion(text) : null);
        }
    }
}
