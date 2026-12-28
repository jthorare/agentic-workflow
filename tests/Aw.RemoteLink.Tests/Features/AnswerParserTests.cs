using Aw.RemoteLink.Core;
using Aw.RemoteLink.Features.Answers;

namespace Aw.RemoteLink.Tests.Features;

public sealed class AnswerParserTests
{
    private readonly SindriAnswerParser _parser = new();

    [Fact, Trait("Lane", "unit")]
    public void A_status_answer_gives_the_running_flags_the_port_and_the_install_id()
    {
        var parsed = _parser.ReadStatus("{\"enabled\":true,\"running\":true,\"listening\":true,\"remotePort\":7411,\"installId\":\"0123456789abcdef0123456789abcdef\",\"devices\":[]}");

        Assert.True(parsed.IsSuccess);
        Assert.Equal((true, true, true, 7411), (parsed.Value.Enabled, parsed.Value.Running, parsed.Value.Listening, parsed.Value.RemotePort));
        Assert.Equal(FakeInstall, parsed.Value.Install);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_status_gives_the_closed_reason()
    {
        var parsed = _parser.ReadStatus("{\"enabled\":true,\"running\":true,\"listening\":false,\"closedReason\":\"port in use\",\"remotePort\":7411,\"installId\":null,\"version\":\"1\",\"tunnel\":null,\"url\":null,\"devices\":[]}");

        Assert.Equal("port in use", parsed.Value.ClosedReason);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(",\"closedCode\":\"SND-REMOTE-024\"", "SND-REMOTE-024")]
    [InlineData("", null)]
    public void A_status_gives_the_closed_code_and_an_older_sindri_gives_none(string field, string? code)
    {
        var parsed = _parser.ReadStatus("{\"enabled\":true,\"running\":true,\"listening\":false,\"closedReason\":null" + field + ",\"remotePort\":7411}");

        Assert.Equal(code, parsed.Value.ClosedCode);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_status_with_a_malformed_install_id_reads_as_no_install_id()
    {
        var parsed = _parser.ReadStatus("{\"enabled\":true,\"running\":true,\"listening\":true,\"remotePort\":7411,\"installId\":\"not-hex\"}");

        Assert.True(parsed.IsSuccess);
        Assert.Null(parsed.Value.Install);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_status_that_is_not_json_is_unreadable()
    {
        var parsed = _parser.ReadStatus("sindri: segmentation fault");

        Assert.True(parsed.IsError);
        Assert.Equal(RemoteLinkErrors.AnswerUnreadable.Code, parsed.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_object_that_does_not_say_whether_sindri_runs_is_unreadable() =>
        Assert.Equal(RemoteLinkErrors.AnswerUnreadable.Code, _parser.ReadStatus("{\"error\":\"x\"}").Error.Code);

    [Fact, Trait("Lane", "unit")]
    public void A_banner_before_the_json_is_ignored()
    {
        var parsed = _parser.ReadPairCode("Last login: Tue\nWelcome\n{\"code\":\"ABCDE\",\"expiresAt\":\"x\"}\n");

        Assert.True(parsed.IsSuccess);
        Assert.Equal("ABCDE", parsed.Value.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_pair_answer_with_no_code_is_unreadable() => Assert.True(_parser.ReadPairCode("{\"code\":\"\"}").IsError);

    private static InstallId FakeInstall => InstallId.Create("0123456789abcdef0123456789abcdef").Value;
}
