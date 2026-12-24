namespace Aw.Sindri.Core.Profile;

/// <summary>The 'harness:' key paths a profile sets, for the profile diff to compare. An absent key has no path, so adding one shows as a change.</summary>
internal static class HarnessDiff
{
    internal static IEnumerable<(string Key, string Value)> Keys(HarnessProfileSettings? harness) =>
        harness?.Gateway is null ? (harness is null ? [] : [("harness.gateway", "(default)")]) : [("harness.gateway.enabled", harness.Gateway.Enabled?.ToString() ?? "(default)")];   // a bare "harness: {}" changes the hash, so it shows too
}
