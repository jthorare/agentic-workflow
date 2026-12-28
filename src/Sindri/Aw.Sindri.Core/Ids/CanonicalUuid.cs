namespace Aw.Sindri.Core.Ids;

/// <summary>The one check of a caller's UUID text: nonempty, lower-case, with hyphens.</summary>
internal static class CanonicalUuid
{
    internal static bool Is(string value) =>
        Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty && string.Equals(value, id.ToString("D"), StringComparison.Ordinal);
}
