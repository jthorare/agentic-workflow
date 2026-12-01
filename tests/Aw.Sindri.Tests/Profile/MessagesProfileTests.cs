using Aw.Kernel.Testing;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Profile;

namespace Aw.Sindri.Tests.Profile;

/// <summary>The 'messages:' block (messages spec §8.5): absent keeps the hash, every default value is accepted, and a value out of range is SND-MSG-029 with the key path.</summary>
[Lane(TestLane.Unit)]
public sealed class MessagesProfileTests
{
    private static readonly SindriProfile _plain = new(1, "thor");

    private static string Hash(SindriProfile profile) => ProfileHashing.Of(ProfileReading.Canonical(profile, ProfileFiles.Options)).Value;

    [Fact]
    public void A_profile_without_a_messages_block_keeps_its_hash()
    {
        var canonical = System.Text.Encoding.UTF8.GetString(ProfileReading.Canonical(_plain, ProfileFiles.Options));

        Assert.DoesNotContain("messages", canonical, StringComparison.Ordinal);
        Assert.NotEqual(Hash(_plain), Hash(_plain with { Messages = new MessagesSettings(Gist: "plain") }), StringComparer.Ordinal);
    }

    [Fact]
    public void An_empty_messages_block_is_accepted() =>
        Assert.True(ProfileRules.Check(_plain with { Messages = new MessagesSettings() }).IsSuccess);

    [Fact]
    public void The_spec_defaults_written_out_are_accepted()
    {
        var messages = new MessagesSettings(
            Sync: "auto", Backfill: new MessagesDaysSettings(14), Keywords: ["deploy", "incident"], RequestPhrases: ["can you"], SendKey: "ctrl-enter",
            SyncReadToSlack: "off", Retain: new MessagesDaysSettings(30), Connect: new MessagesConnectSettings("off"), Gist: "plain",
            Model: new MessagesModelSettings(["C0123ABCD", "G0XYZ12"]), Notify: new MessagesNotifySettings(Preview: "off"), ConfirmAboveMembers: 25,
            Away: new MessagesAwaySettings(4), Send: new MessagesSendSettings(20, 40), Files: new MessagesFilesSettings(500));

        Assert.True(ProfileRules.Check(_plain with { Messages = messages }).IsSuccess);
    }

    public static TheoryData<string, MessagesSettings> OutOfRange() => new()
    {
        { "messages.sync", new MessagesSettings(Sync: "socket") },
        { "messages.sendKey", new MessagesSettings(SendKey: "shift-enter") },
        { "messages.syncReadToSlack", new MessagesSettings(SyncReadToSlack: "yes") },
        { "messages.connect.store", new MessagesSettings(Connect: new MessagesConnectSettings("always")) },
        { "messages.gist", new MessagesSettings(Gist: "llm") },
        { "messages.notify.preview", new MessagesSettings(Notify: new MessagesNotifySettings(Preview: "full")) },
        { "messages.retain.days", new MessagesSettings(Retain: new MessagesDaysSettings(0)) },
        { "messages.backfill.days", new MessagesSettings(Backfill: new MessagesDaysSettings(31)) },
        { "messages.backfill.days", new MessagesSettings(Backfill: new MessagesDaysSettings(10), Retain: new MessagesDaysSettings(7)) },
        { "messages.confirmAboveMembers", new MessagesSettings(ConfirmAboveMembers: 1) },
        { "messages.away.hours", new MessagesSettings(Away: new MessagesAwaySettings(0)) },
        { "messages.send.dailyCap", new MessagesSettings(Send: new MessagesSendSettings(DailyCap: -1)) },
        { "messages.send.dailyCapWorkspace", new MessagesSettings(Send: new MessagesSendSettings(DailyCap: 30, DailyCapWorkspace: 20)) },
        { "messages.files.cacheMb", new MessagesSettings(Files: new MessagesFilesSettings(-5)) },
        { "messages.keywords[1]", new MessagesSettings(Keywords: ["deploy", " "]) },
        { "messages.requestPhrases[0]", new MessagesSettings(RequestPhrases: [new string('a', 101)]) },
        { "messages.model.allow[0]", new MessagesSettings(Model: new MessagesModelSettings(["D0DIRECT1"])) },
    };

    [Theory]
    [MemberData(nameof(OutOfRange), DisableDiscoveryEnumeration = true)]
    public void A_value_out_of_range_is_SND_MSG_029_naming_the_key(string key, MessagesSettings messages)
    {
        var error = ProfileRules.Check(_plain with { Messages = messages }).Error;

        Assert.Equal("SND-MSG-029", error.Code);
        Assert.StartsWith(key + " ", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Adding_a_messages_key_shows_in_the_diff() =>
        Assert.Contains(ProfileDiff.Between(_plain, _plain with { Messages = new MessagesSettings(Gist: "model") }), static c => c.Contains("messages.gist", StringComparison.Ordinal));
}
