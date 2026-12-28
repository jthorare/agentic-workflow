namespace Aw.Sindri.Core.Profile;

/// <summary>The 'remote:' key paths a profile sets, for the profile diff to compare. An absent key has no path, so adding one shows as a change.</summary>
internal static class RemoteDiff
{
    internal static IEnumerable<(string Key, string Value)> Keys(RemoteSettings? remote) =>
        remote?.StayAwake is { } awake ? [("remote.stayAwake", awake ? "true" : "false")] : [];
}
