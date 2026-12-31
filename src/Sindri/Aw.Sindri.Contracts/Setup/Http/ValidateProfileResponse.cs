using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Setup.Http;

/// <summary>A valid profile's hash and where it was read from.</summary>
/// <param name="Hash">Its hash (what --if-hash checks).</param>
/// <param name="Source">The file.</param>
public sealed record ValidateProfileResponse(ProfileHash Hash, string Source)
{
    public IReadOnlyList<string>? Matches { get; init; }
    public IReadOnlyList<string>? Warnings { get; init; }
}
