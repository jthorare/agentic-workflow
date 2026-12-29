using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Words;

[Trait("Lane", "unit")]
public sealed class FailureTextTests
{
    public static TheoryData<LinkFailure> Every => [.. Enum.GetValues<LinkFailure>()];

    [Theory]
    [MemberData(nameof(Every))]
    public void Every_failure_has_a_title_a_line_one_next_step_and_short_words(LinkFailure failure)
    {
        var card = Card(failure);
        Assert.NotEmpty(card.Title);
        Assert.NotEmpty(card.Lines);
        _ = Assert.Single(card.Buttons, static b => b.Look == ButtonLook.Primary);
        Assert.NotEmpty(FailureText.Short(failure));
    }

    [Theory]
    [InlineData(LinkFailure.WrongPassword, nameof(PhoneTone.Error))]
    [InlineData(LinkFailure.HostKeyChanged, nameof(PhoneTone.Error))]
    [InlineData(LinkFailure.SavedIdentityUnreadable, nameof(PhoneTone.Error))]
    [InlineData(LinkFailure.ComputerChanged, nameof(PhoneTone.Error))]
    [InlineData(LinkFailure.PasswordsNotAllowed, nameof(PhoneTone.Warning))]
    [InlineData(LinkFailure.KeyRejected, nameof(PhoneTone.Warning))]
    [InlineData(LinkFailure.KeyRejectedAfterInstall, nameof(PhoneTone.Warning))]
    [InlineData(LinkFailure.ConnectionRefused, nameof(PhoneTone.Warning))]
    [InlineData(LinkFailure.Unreachable, nameof(PhoneTone.Warning))]
    [InlineData(LinkFailure.SindriNotInstalled, nameof(PhoneTone.Warning))]
    [InlineData(LinkFailure.RemoteOff, nameof(PhoneTone.Warning))]
    [InlineData(LinkFailure.PortClosed, nameof(PhoneTone.Warning))]
    [InlineData(LinkFailure.AccessEnded, nameof(PhoneTone.Warning))]
    [InlineData(LinkFailure.ForwardingRefused, nameof(PhoneTone.Warning))]
    [InlineData(LinkFailure.SindriNotRunning, nameof(PhoneTone.Primary))]
    public void Red_is_for_a_wrong_password_and_a_computer_that_may_be_another_one(LinkFailure failure, string tone) => Assert.Equal(tone, Card(failure).Tone.ToString());

    [Theory]
    [InlineData(LinkFailure.WrongPassword, "That password didn't work", nameof(FailureAction.EnterPassword))]
    [InlineData(LinkFailure.PasswordsNotAllowed, "studio-mac only takes keys", nameof(FailureAction.UseKey))]
    [InlineData(LinkFailure.KeyRejected, "studio-mac no longer knows this phone", nameof(FailureAction.EnterPassword))]
    [InlineData(LinkFailure.KeyRejectedAfterInstall, "studio-mac has this phone's key but refuses it", nameof(FailureAction.TryAgain))]
    [InlineData(LinkFailure.ConnectionRefused, "studio-mac refused the connection", nameof(FailureAction.TryAgain))]
    [InlineData(LinkFailure.Unreachable, "Can't reach studio-mac", nameof(FailureAction.TryAgain))]
    [InlineData(LinkFailure.SindriNotInstalled, "Sindri isn't installed on studio-mac", nameof(FailureAction.TryAgain))]
    [InlineData(LinkFailure.SindriNotRunning, "Sindri isn't running on studio-mac", nameof(FailureAction.StartSindri))]
    [InlineData(LinkFailure.RemoteOff, "Remote access is off on studio-mac", nameof(FailureAction.TryAgain))]
    [InlineData(LinkFailure.PortClosed, "studio-mac's remote port is closed", nameof(FailureAction.TryAgain))]
    [InlineData(LinkFailure.HostKeyChanged, "studio-mac's fingerprint changed", nameof(FailureAction.CompareFingerprints))]
    [InlineData(LinkFailure.SindriDataUnreadable, "Can't reach Sindri's data. Try again.", nameof(FailureAction.TryAgain))]
    [InlineData(LinkFailure.SavedIdentityUnreadable, "Can't read the saved identity of studio-mac", nameof(FailureAction.CheckAgain))]
    [InlineData(LinkFailure.ComputerChanged, "This isn't the studio-mac this phone knows", nameof(FailureAction.DontConnect))]
    [InlineData(LinkFailure.AccessEnded, "This phone's access ended", nameof(FailureAction.PairAgain))]
    [InlineData(LinkFailure.ForwardingRefused, "ssh on studio-mac doesn't allow tunnels", nameof(FailureAction.TryAgain))]
    public void The_words_and_the_next_step_are_the_approved_ones(LinkFailure failure, string title, string next)
    {
        var card = Card(failure);
        Assert.Equal(title, card.Title);
        Assert.Equal(next, card.Buttons.Single(static b => b.Look == ButtonLook.Primary).Action.ToString());
    }

    [Fact]
    public void A_refused_tunnel_names_a_restarting_computer_as_a_second_cause() =>
        Assert.Contains(Card(LinkFailure.ForwardingRefused).Lines, static l => l.Contains("restarting", StringComparison.Ordinal));

    [Fact]
    public void A_home_only_host_gets_the_away_from_home_line()
    {
        Assert.Contains(Card(LinkFailure.Unreachable).Lines, static l => l.Contains("Away from home? studio-mac.local only answers on your home network", StringComparison.Ordinal));
        var abroad = FailureText.For(LinkFailure.Unreachable, PhoneRig.Studio with { Host = "mac.example.com" }, detail: null, asksForLocalNetwork: false);
        Assert.DoesNotContain(abroad.Lines, static l => l.Contains("Away from home", StringComparison.Ordinal));
    }

    [Fact]
    public void A_phone_that_asks_for_the_local_network_names_it_as_one_possible_cause()
    {
        var card = FailureText.For(LinkFailure.Unreachable, PhoneRig.Studio, detail: null, asksForLocalNetwork: true);
        Assert.Equal("Can't reach studio-mac", card.Title);
        Assert.Contains(
            "If it is awake, iPhone may be keeping Sindri off your network. Turn on Sindri in Settings › Privacy & Security › Local Network.", card.Lines, StringComparer.Ordinal);
        Assert.Equal([FailureAction.TryAgain, FailureAction.OpenSettings], card.Buttons.Select(static b => b.Action));
        var abroad = FailureText.For(LinkFailure.Unreachable, PhoneRig.Studio with { Host = "mac.example.com" }, detail: null, asksForLocalNetwork: true);
        Assert.DoesNotContain(abroad.Lines, static l => l.Contains("Local Network", StringComparison.Ordinal));
    }

    [Fact]
    public void Only_a_failure_without_words_of_its_own_shows_the_links_line()
    {
        Assert.Contains("odd answer", FailureText.For(LinkFailure.Other, PhoneRig.Studio, "odd answer", asksForLocalNetwork: false).Lines, StringComparer.Ordinal);
        Assert.DoesNotContain("odd answer", Card(LinkFailure.WrongPassword, "odd answer").Lines, StringComparer.Ordinal);
    }

    // why: such a line may be the ssh library's sentence
    [Theory]
    [InlineData("No route to STUDIO-MAC.local")]
    [InlineData("Connection to 192.168.1.20:22 failed")]
    [InlineData("connect to address fe80::1c2b:3aff:fe4d:5e6f: refused")]
    [InlineData("could not connect to [::1]:7411")]
    [InlineData("box-2:22 closed the connection")]
    [InlineData("nothing answered on port 22")]
    public void A_line_that_names_an_address_is_not_shown(string line)
    {
        Assert.Equal("It met an error that this phone can't explain. Run 'sindri doctor' on the computer.", Assert.Single(Card(LinkFailure.Other, line).Lines));
        Assert.Equal("It didn't say that the key is gone. Try again.", KeyRemovalText.WhyNot(PhoneRig.Studio, LinkState.Failed(LinkFailure.Other, line)));
    }

    // why: the computer's sentence holds an address, so the phone says its own, with the next step
    [Fact]
    public void A_closed_port_says_what_is_wrong_and_what_to_run_without_the_computer_s_sentence()
    {
        var card = Card(LinkFailure.PortClosed, "another program holds 127.0.0.1:7411 (fix: close that program)");

        var words = string.Join(' ', card.Lines);
        Assert.Contains("another program", words, StringComparison.Ordinal);
        Assert.Contains("'sindri remote status'", words, StringComparison.Ordinal);
        Assert.DoesNotContain("7411", words, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("'sindri remote pair --json' said: SND-STORE-001: can't open /Users/alex/.agentic-workflow/ledger.db (exit 2)")]
    [InlineData("'sindri remote status --json' said: SND-STORE-001: 127.0.0.1:7411 refused (exit 2)")]
    public void A_hidden_line_with_an_error_code_still_names_the_code(string line) => Assert.Equal(
        "It met an error (SND-STORE-001) that this phone can't explain. Run 'sindri doctor' on the computer.",
        Assert.Single(Card(LinkFailure.Other, line).Lines));

    // why: the reason stays, without the name of the person
    [Theory]
    [InlineData("can't read /home/alex/.config/sindri/profile.yaml", "can't read ~/.config/sindri/profile.yaml")]
    [InlineData("can't read /Users/dev/.ssh/authorized_keys", "can't read ~/.ssh/authorized_keys")]
    public void A_home_folder_is_written_as_a_tilde(string line, string shown)
    {
        Assert.Equal(shown, Assert.Single(Card(LinkFailure.Other, line).Lines));
        Assert.Equal(
            $"C{shown[1..]}. Try again.",
            KeyRemovalText.WhyNot(PhoneRig.Studio, LinkState.Failed(LinkFailure.Other, line)));
    }

    // why: LinkDialer's own lines say what to do; a time of day is no port
    [Theory]
    [InlineData("the ssh library gave no session and no reason")]
    [InlineData("the computer showed no host key")]
    [InlineData("the link ended up without a forward or a credential")]
    [InlineData("pairing gave no credential")]
    [InlineData("the computer's Sindri gave an answer this app doesn't take")]
    [InlineData("the computer named no install id or no usable remote port (update Sindri on the computer)")]
    [InlineData("no answer in 20 seconds, at 12:30 or at 12:30:45")]
    [InlineData("the command gave exit code:1")]
    [InlineData("the computer said std::bad_alloc")]
    public void The_link_s_own_line_is_shown_as_it_is(string line) => Assert.Equal(line, Assert.Single(Card(LinkFailure.Other, line).Lines));

    [Fact]
    public void A_stop_without_a_reason_claims_nothing_about_the_computer()
    {
        var line = Assert.Single(Card(LinkFailure.Other).Lines);
        Assert.DoesNotContain("Nothing was changed", line, StringComparison.Ordinal);
        Assert.Contains("gave no reason", line, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unreachable_computer_is_not_promised_to_stay_awake() =>
        Assert.DoesNotContain(Card(LinkFailure.Unreachable).Lines, static l => l.Contains("stays awake", StringComparison.Ordinal));

    [Theory]
    [MemberData(nameof(Every))]
    public void No_failure_claims_that_nothing_was_sent(LinkFailure failure) =>
        Assert.DoesNotContain(Card(failure).Lines, static l => l.Contains("nothing was sent", StringComparison.OrdinalIgnoreCase));

    // why: a short name is also a piece of ordinary words
    [Theory]
    [InlineData("pairing gave no credential", false)]
    [InlineData("the air-gapped step failed", false)]
    [InlineData("no route to AIR", true)]
    [InlineData("air: connection closed", true)]
    public void A_short_host_counts_only_as_a_whole_word(string line, bool names) =>
        Assert.Equal(names, FailureText.NamesAddress(line, "air"));

    // why: a name written in full ends with a dot, and ssh may write it either way
    [Theory]
    [InlineData("studio.local.", "ssh: connect to host studio.local port: timed out")]
    [InlineData("studio.local.", "no route to STUDIO.local")]
    [InlineData("studio.local.", "no route to studio.local.")]
    [InlineData("studio.local", "no route to studio.local.")]
    [InlineData("studio.local", "studio.local.: connection closed")]
    public void A_host_is_named_with_or_without_its_trailing_dot(string host, string line) => Assert.True(FailureText.NamesAddress(line, host));

    private static FailureCard Card(LinkFailure failure, string? detail = null) => FailureText.For(failure, PhoneRig.Studio, detail, asksForLocalNetwork: false);
}
