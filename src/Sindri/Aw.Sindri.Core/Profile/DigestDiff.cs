namespace Aw.Sindri.Core.Profile;

/// <summary>The 'digest:' key paths a profile sets, for the profile diff to compare. An absent key has no path, so adding one shows as a change.</summary>
internal static class DigestDiff
{
    internal static IEnumerable<(string Key, string Value)> Keys(DigestSettings? digest)
    {
        if (digest is null)
        {
            return [];
        }

        (string Key, string? Value)[] keys =
        [
            ("digest.enabled", digest.Enabled switch { true => "true", false => "false", null => null }),
            ("digest.timezone", digest.Timezone),
            ("digest.at", digest.At),
            ("digest.quietHours", digest.QuietHours),
            ("digest.quiet", digest.Quiet is { } quiet ? string.Join(',', quiet) : null),
        ];
        return [.. keys.Where(static k => k.Value is not null).Select(static k => (k.Key, k.Value!))];
    }
}
