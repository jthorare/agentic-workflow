namespace Aw.Sindri.Core.Messages;

/// <summary>
/// The Slack app manifest 'sindri messages connect --manifest' prints (messages spec §5.1): user scopes only, Release 1's three rows (read channels,
/// DMs and group DMs; people and emoji; search), so an admin approves a read-only app, and token rotation off, so the xoxp token does not expire. A
/// later release that needs more scopes ships a new manifest and says "Needs scope X: reconnect" (SND-MSG-003).
/// </summary>
public static class MessagesManifest
{
    /// <summary>Slack's "create app from manifest" page; the manifest goes in its 'manifest_yaml' query value (guess: P0 line 8 checks the link).</summary>
    public const string CreateAppUrl = "https://api.slack.com/apps?new_app=1&manifest_yaml=";

    /// <summary>The page that lists the owner's Slack apps, for the by-hand steps (messages spec §6.8).</summary>
    public const string AppsUrl = "https://api.slack.com/apps";

    /// <summary>The Release 1 user scopes, in the §5.1 table's order.</summary>
    public static IReadOnlyList<string> Scopes { get; } =
    [
        "channels:read", "groups:read", "im:read", "mpim:read",
        "channels:history", "groups:history", "im:history", "mpim:history",
        "users:read", "emoji:read",
        "search:read",
    ];

    /// <summary>The manifest, as YAML.</summary>
    public static string Yaml { get; } =
        "display_information:\n"
        + "  name: Sindri Messages\n"
        + "  description: Reads your Slack messages into Sindri on this computer. Read-only.\n"
        + "features: {}\n"
        + "oauth_config:\n"
        + "  scopes:\n"
        + "    user:\n"
        + string.Concat(Scopes.Select(static s => "      - " + s + "\n"))
        + "settings:\n"
        + "  interactivity:\n"
        + "    is_enabled: false\n"
        + "  org_deploy_enabled: false\n"
        + "  socket_mode_enabled: false\n"
        + "  token_rotation_enabled: false\n";

    /// <summary>The prefilled "create app from manifest" link.</summary>
    public static Uri CreateAppLink { get; } = new(CreateAppUrl + Uri.EscapeDataString(Yaml));
}
