using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Tests.Rules;

public sealed class HostKeyRuleTests
{
    private static readonly HostKeyOffer _offer = new("ssh-ed25519", "AbCdEfGhIjKlMnOpQrStUvWxYz0123456789abcdefg", 256);

    [Fact, Trait("Lane", "unit")]
    public void No_pin_means_ask_the_person() => Assert.Equal(HostKeyVerdict.Ask, HostKeyRule.Decide(pin: null, _offer));

    [Fact, Trait("Lane", "unit")]
    public void The_same_key_goes_on() => Assert.Equal(HostKeyVerdict.Same, HostKeyRule.Decide(new HostKeyPin(_offer.Type, _offer.Sha256), _offer));

    [Fact, Trait("Lane", "unit")]
    public void Another_fingerprint_is_a_changed_key() =>
        Assert.Equal(HostKeyVerdict.Changed, HostKeyRule.Decide(new HostKeyPin(_offer.Type, "other"), _offer));

    [Fact, Trait("Lane", "unit")]
    public void Another_key_type_with_the_same_fingerprint_text_is_a_changed_key() =>
        Assert.Equal(HostKeyVerdict.Changed, HostKeyRule.Decide(new HostKeyPin("ssh-rsa", _offer.Sha256), _offer));

    [Fact, Trait("Lane", "unit")]
    public void The_fingerprint_compares_with_case_because_base64_has_case() =>
        Assert.Equal(HostKeyVerdict.Changed, HostKeyRule.Decide(new HostKeyPin(_offer.Type, _offer.Sha256.ToUpperInvariant()), _offer));

    [Fact, Trait("Lane", "unit")]
    public void The_question_for_a_first_key_has_no_old_key()
    {
        var seen = HostKeySeen.From(_offer, pin: null);

        Assert.False(seen.IsChanged);
        Assert.Null(seen.OldSha256);
        Assert.Equal($"256 SHA256:{_offer.Sha256} (ED25519)", seen.KeygenLine());
    }

    [Fact, Trait("Lane", "unit")]
    public void The_question_for_a_changed_key_names_the_old_one()
    {
        var seen = HostKeySeen.From(_offer, new HostKeyPin("ssh-rsa", "oldprint"));

        Assert.True(seen.IsChanged);
        Assert.Equal(("ssh-rsa", "oldprint"), (seen.OldType, seen.OldSha256));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("ecdsa-sha2-nistp256", "ECDSA")]
    [InlineData("ssh-rsa", "RSA")]
    [InlineData("ssh-ed25519", "ED25519")]
    public void The_keygen_line_names_the_algorithm_the_way_ssh_keygen_does(string type, string name) =>
        Assert.EndsWith($"({name})", HostKeySeen.From(new HostKeyOffer(type, "x", 256), pin: null).KeygenLine(), StringComparison.Ordinal);

    [Fact, Trait("Lane", "unit")]
    public void Text_from_the_computer_is_cleaned_before_the_person_sees_it()
    {
        var seen = HostKeySeen.From(new HostKeyOffer("ssh-ed25519\u001b[2J", "fp\u0007print", 256), pin: null);

        Assert.DoesNotContain('\u001b', seen.Type);
        Assert.DoesNotContain('\u0007', seen.Sha256);
    }
}
