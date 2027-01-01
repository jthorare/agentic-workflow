using System.Security.Cryptography;
using System.Text;
using Aw.Sindri.Core.PhonePush;

namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>
/// For each phone, the reason word of the last send that didn't get through, on disk so that 'sindri doctor' (its own process) can show it.
/// A file is named by a hash of the address, so the address is in no name and no text.
/// </summary>
/// <param name="folder">The 'apns' folder.</param>
internal sealed class ApplePushRefusal(string folder)
{
    private string Refused { get; } = Path.Combine(folder, "refused");

    /// <summary>Gets the reasons, each once.</summary>
    /// <returns>Empty when every phone's last note got through.</returns>
    internal IReadOnlyList<string> Read()
    {
        try
        {
            // why: a name with a dot is a write that isn't finished
            return Directory.Exists(Refused)
                ? [.. Directory.EnumerateFiles(Refused)
                    .Where(static path => !Path.GetFileName(path).Contains('.', StringComparison.Ordinal))
                    .Select(static path => File.ReadAllText(path))
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)]
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // why: a note that can't be written must not fail the send that it reports on
    internal void Write(PushAddress address, string reason)
    {
        try
        {
            OwnerOnly.EnsureDirectory(Refused);
            OwnerOnly.WriteAtomically(FileOf(address), Encoding.UTF8.GetBytes(reason));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // doctor shows the words that could be written
        }
    }

    internal void Clear(PushAddress address) => _ = OwnerOnly.TryDelete(FileOf(address));

    internal void Keep(IReadOnlyCollection<PushAddress> addresses)
    {
        var kept = addresses.Select(FileOf).ToHashSet(StringComparer.Ordinal);
        try
        {
            // why: a name with a dot is a write that isn't finished
            foreach (var path in Directory.Exists(Refused) ? Directory.EnumerateFiles(Refused) : [])
            {
                if (!Path.GetFileName(path).Contains('.', StringComparison.Ordinal) && !kept.Contains(path))
                {
                    _ = OwnerOnly.TryDelete(path);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // doctor keeps showing the word until a later call can delete it
        }
    }

    private string FileOf(PushAddress address) => Path.Combine(Refused, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(address.DeviceToken))));
}
