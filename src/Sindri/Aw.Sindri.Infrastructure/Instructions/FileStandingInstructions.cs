using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Instructions;

namespace Aw.Sindri.Infrastructure.Instructions;

/// <summary><see cref="IStandingInstructions"/> as owner-only files under <c language="text">instructions/</c> in Sindri's home: <c language="text">all.txt</c> and one file per board.</summary>
internal sealed class FileStandingInstructions(ISindriHome home) : IStandingInstructions
{
    private readonly string _folder = Path.Combine(home.Path, "instructions");
    private readonly Lock _gate = new();   // why: a compare outside it would let two writes from one version both pass; serve is the only writer

    public async ValueTask<Result<StandingTexts>> Read(BoardId? board, CancellationToken cancellationToken)
    {
        try
        {
            var all = await Text(PathOf(board: null), cancellationToken).ConfigureAwait(false);
            var own = board is null ? string.Empty : await Text(PathOf(board), cancellationToken).ConfigureAwait(false);
            // why: a file changed by hand is not held to the limit by any write
            return Math.Max(all.Length, own.Length) <= StandingTexts.MaxLength
                ? new StandingTexts(all, own)
                : TooLong();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.ProfileUnreadable.With($"The standing instructions can't be read: {exception.Message}");
        }
    }

    public ValueTask<Result<Unit>> Write(BoardId? board, string text, string? baseVersion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            lock (_gate)
            {
                return ValueTask.FromResult(Replace(PathOf(board), text, baseVersion));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ValueTask.FromResult<Result<Unit>>(SindriErrors.ProfileUnwritable.With($"The standing instructions can't be written: {exception.Message}"));
        }
    }

    private Error TooLong() =>
        SindriErrors.ProfileUnreadable.With($"A standing instructions file in {_folder} holds more than {StandingTexts.MaxLength.ToString(CultureInfo.InvariantCulture)} characters; shorten it");

    // why: the refusal of a stale write names the stored text whole, so a text that a read refuses is refused here too
    private Error? Refusal(string path, string baseVersion)
    {
        var current = Stored(path);
        if (current.Length > StandingTexts.MaxLength)
        {
            return TooLong();
        }

        return string.Equals(StandingTexts.VersionOf(current), baseVersion, StringComparison.Ordinal) ? null : StandingTexts.Stale(current);
    }

    private Result<Unit> Replace(string path, string text, string? baseVersion)
    {
        if (baseVersion is not null && Refusal(path, baseVersion) is { } refusal)
        {
            return refusal;
        }

        if (text.Length > 0)
        {
            OwnerOnly.EnsureDirectory(_folder);
            OwnerOnly.WriteAtomically(path, Encoding.UTF8.GetBytes(text));
        }
        else if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Results.Success(default(Unit));
    }

    private static string Stored(string path)
    {
        try
        {
            return File.ReadAllText(path).TrimEnd();
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return string.Empty;
        }
    }

    // why: File.Exists answers false for a folder or a file that can't be looked at, and the agent would start without the text
    private static async ValueTask<string> Text(string path, CancellationToken cancellationToken)
    {
        try
        {
            return (await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false)).TrimEnd();
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return string.Empty;
        }
    }

    // a board id is escaped, so it names a file in the folder and nothing outside it
    private string PathOf(BoardId? board) =>
        Path.Combine(_folder, board is { } id ? "board-" + Uri.EscapeDataString(id.Value) + ".txt" : "all.txt");
}
