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

    public async ValueTask<Result<StandingTexts>> Read(BoardId? board, CancellationToken cancellationToken)
    {
        try
        {
            var all = await Text(PathOf(board: null), cancellationToken).ConfigureAwait(false);
            var own = board is null ? string.Empty : await Text(PathOf(board), cancellationToken).ConfigureAwait(false);
            // why: a file changed by hand is not held to the limit by any write
            return Math.Max(all.Length, own.Length) <= StandingTexts.MaxLength
                ? new StandingTexts(all, own)
                : SindriErrors.ProfileUnreadable.With($"A standing instructions file in {_folder} holds more than {StandingTexts.MaxLength.ToString(CultureInfo.InvariantCulture)} characters; shorten it");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.ProfileUnreadable.With($"The standing instructions can't be read: {exception.Message}");
        }
    }

    public ValueTask<Result<Unit>> Write(BoardId? board, string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (text.Length == 0)
            {
                if (File.Exists(PathOf(board)))
                {
                    File.Delete(PathOf(board));
                }
            }
            else
            {
                OwnerOnly.EnsureDirectory(_folder);
                OwnerOnly.WriteAtomically(PathOf(board), Encoding.UTF8.GetBytes(text));
            }

            return ValueTask.FromResult(Results.Success(default(Unit)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ValueTask.FromResult<Result<Unit>>(SindriErrors.ProfileUnwritable.With($"The standing instructions can't be written: {exception.Message}"));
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
