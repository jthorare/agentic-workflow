using Aw.Sindri.Infrastructure.Sessions;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>A name lsof 4.91 printed under LC_ALL=C is read back as it is on disk (captured on macOS from the working folder of a sleep process).</summary>
public sealed class LsofTextTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData(@"/tmp/plain name", "/tmp/plain name")]
    [InlineData(@"/tmp/\xc3\xa9-comp", "/tmp/\u00e9-comp")]
    [InlineData(@"/tmp/e\xcc\x81-dec", "/tmp/e\u0301-dec")]
    [InlineData(@"/tmp/\xc3\xbc \xe6\x97\xa5\xe6\x9c\xac", "/tmp/\u00fc \u65e5\u672c")]
    [InlineData(@"/tmp/emoji\xf0\x9f\x98\x80", "/tmp/emoji\U0001F600")]
    [InlineData(@"/tmp/back\\slash", @"/tmp/back\slash")]
    [InlineData(@"/tmp/lit\\x41", @"/tmp/lit\x41")]
    [InlineData(@"/tmp/lit\\n", @"/tmp/lit\n")]
    [InlineData(@"/tmp/tail\\", @"/tmp/tail\")]
    [InlineData(@"/tmp/new\nline", "/tmp/new\nline")]
    [InlineData(@"/tmp/tab\there cr\rx bs\bx ff\fx", "/tmp/tab\there cr\rx bs\bx ff\fx")]
    [InlineData(@"/tmp/del\x7fx", "/tmp/del\u007fx")]
    public void A_printed_name_is_the_name_on_disk(string printed, string onDisk) => Assert.Equal(onDisk, LsofText.Decode(printed), StringComparer.Ordinal);

    // why: lsof prints the other control characters as ^A and a real caret as itself, so such a name can be either. A guessed path reads as "no agent here" and
    // the tree may be removed; no folder keeps the tree
    [Theory, Trait("Lane", "unit")]
    [InlineData("/tmp/ctl^Ax")]
    [InlineData("/tmp/vt^Kx")]
    [InlineData("/tmp/^@")]
    [InlineData("/tmp/^_")]
    [InlineData(@"/tmp/bad\qescape")]
    [InlineData(@"/tmp/bad\xZZ")]
    [InlineData(@"/tmp/cut\x4")]
    [InlineData(@"/tmp/cut\")]
    [InlineData(@"/tmp/half\xc3")]
    [InlineData(@"/tmp/no-utf8\xff")]
    public void A_name_that_cannot_be_read_back_for_sure_is_no_name(string printed)
    {
        Assert.Null(LsofText.Decode(printed));
        Assert.Null(MacLsof.Cwd($"p1\nfcwd\nn{printed}\n"));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("/tmp/a^b")]
    [InlineData("/tmp/a^?")]
    [InlineData("/tmp/a^")]
    public void A_caret_that_stands_for_no_control_character_stays(string printed) => Assert.Equal(printed, LsofText.Decode(printed), StringComparer.Ordinal);

    [Fact, Trait("Lane", "unit")]
    public void The_working_folder_open_files_and_socket_paths_are_all_read_back()
    {
        const string printed = @"/tmp/\xc3\xa9 a\\b\nc";
        const string onDisk = "/tmp/\u00e9 a\\b\nc";

        Assert.Equal(onDisk, MacLsof.Cwd($"p1\nfcwd\nn{printed}\n"), StringComparer.Ordinal);
        Assert.Equal([onDisk], MacLsof.OpenFiles($"p1\nf3\ntREG\nn{printed}\n", limit: 8), StringComparer.Ordinal);
        Assert.Equal([onDisk], MacLsof.Sockets($"p1\nf4\ntunix\nd0x1f\nn{printed}\n").Values, StringComparer.Ordinal);
    }
}
