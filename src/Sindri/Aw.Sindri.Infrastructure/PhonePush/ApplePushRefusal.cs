using System.Text;

namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>The reason word of the last send that didn't get through, on disk so that 'sindri doctor' (its own process) can show it.</summary>
/// <param name="folder">The 'apns' folder.</param>
internal sealed class ApplePushRefusal(string folder)
{
    private string FilePath => Path.Combine(folder, "last-refusal");

    internal string? Read()
    {
        try
        {
            return File.Exists(FilePath) ? File.ReadAllText(FilePath) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // why: a note that can't be written must not fail the send that it reports on
    internal void Write(string reason)
    {
        try
        {
            OwnerOnly.WriteAtomically(FilePath, Encoding.UTF8.GetBytes(reason));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // doctor shows the last word that could be written
        }
    }

    internal void Clear() => _ = OwnerOnly.TryDelete(FilePath);
}
