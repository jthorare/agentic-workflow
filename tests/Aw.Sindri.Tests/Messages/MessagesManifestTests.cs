using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Tests.Messages;

/// <summary>M1d (messages spec §5.1): the Release 1 manifest asks for the first three rows of user scopes only and turns rotation off; a missing connection is SND-MSG-001.</summary>
[Lane(TestLane.Unit)]
public sealed class MessagesManifestTests
{
    [Fact]
    public void The_manifest_asks_for_release_1_user_scopes_only_with_rotation_off()
    {
        Assert.Contains("    user:\n", MessagesManifest.Yaml, StringComparison.Ordinal);
        Assert.DoesNotContain("bot:", MessagesManifest.Yaml, StringComparison.Ordinal);
        Assert.DoesNotContain("chat:write", MessagesManifest.Yaml, StringComparison.Ordinal);
        Assert.Contains("token_rotation_enabled: false", MessagesManifest.Yaml, StringComparison.Ordinal);
        Assert.Equal(11, MessagesManifest.Scopes.Count);
        Assert.All(MessagesManifest.Scopes, s => Assert.Contains("      - " + s + "\n", MessagesManifest.Yaml, StringComparison.Ordinal));
    }

    [Fact]
    public void The_create_link_carries_the_whole_manifest()
    {
        var link = MessagesManifest.CreateAppLink.AbsoluteUri;

        Assert.StartsWith(MessagesManifest.CreateAppUrl, link, StringComparison.Ordinal);
        Assert.Equal(MessagesManifest.Yaml, Uri.UnescapeDataString(link[MessagesManifest.CreateAppUrl.Length..]));
    }

    [Fact]
    public void No_stored_connection_is_SND_MSG_001()
    {
        var found = SlackMessagesConnection.Found(SindriErrors.ConnectionNotFound.With("no connection named slack:messages"));

        Assert.Equal("SND-MSG-001", found.Error.Code);
        Assert.Contains("sindri messages connect", found.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Another_store_failure_keeps_its_code_and_only_its_title()
    {
        var found = SlackMessagesConnection.Found(SindriErrors.ConnectionSecretUnavailable.With("keychain said something long"));

        Assert.Equal("SND-CONN-006", found.Error.Code);
        Assert.DoesNotContain("something long", found.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_row_with_no_workspace_takes_any_token()
    {
        var now = KnownInstants.Epoch;
        var row = new Connection(SlackMessagesConnection.Key, ConnectionKind.Rest, Preset: null, new Dictionary<string, string>(StringComparer.Ordinal), SecretPointer: null,
            ConnectionStatus.Connected, StatusReason: null, "human:cli", now, now, LastRefreshedAt: null);

        Assert.Null(SlackMessagesConnection.SameWorkspace(row, new SlackAuth("T0FERRY", "U0JOI", Enterprise: null)));
    }
}
