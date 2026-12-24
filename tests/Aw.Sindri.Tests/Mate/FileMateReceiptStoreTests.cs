using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Infrastructure.Mate;
using Aw.Sindri.Testing.Mate;

namespace Aw.Sindri.Tests.Mate;

/// <summary>The receipts on disk (issue 5668): for the owner's eyes only, and never thrown away when they can't be read.</summary>
[Lane(TestLane.Integration)]
public sealed class FileMateReceiptStoreTests : MateReceiptStoreContract, IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("aw-mate-receipts-").FullName;

    private string File => Path.Combine(_home, "mate", "messages.json");

    public void Dispose() => Directory.Delete(_home, recursive: true);

    [Fact]
    public void The_file_is_readable_by_the_owner_only()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "file modes are a Unix thing");

        Assert.True(Open().Save(MateReceipts.None).IsSuccess);

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, Mode(File));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, Mode(Path.Combine(_home, "mate")));
        Assert.Equal([File], Directory.GetFiles(Path.Combine(_home, "mate")), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{"floor":null}""")]
    [InlineData("""{"floor":null,"receipts":[{"id":"not-an-id","fingerprint":"aa","outcome":null}]}""")]
    [InlineData("""{"floor":null,"receipts":[{"id":"0193f000-0000-7000-8000-000000000001","fingerprint":"aa","outcome":"lost"}]}""")]
    public void A_damaged_file_is_an_error_and_stays_as_it_is(string content)
    {
        _ = Directory.CreateDirectory(Path.Combine(_home, "mate"));
        System.IO.File.WriteAllText(File, content);

        var error = Open().Load().Error;

        Assert.Equal(SindriErrors.MateReceiptsInvalid.Code, error.Code);
        Assert.Contains("mate/messages.json", error.Message, StringComparison.Ordinal);
        Assert.Contains("run 'sindri mate restart', then move that file away", error.Message, StringComparison.Ordinal);   // in the other order a repeat could be typed twice
        Assert.DoesNotContain(_home, error.Message, StringComparison.Ordinal);   // a phone reads this too
        Assert.Equal(content, System.IO.File.ReadAllText(File));
    }

    [Fact]
    public void The_file_holds_no_text()
    {
        var message = MateMessageId.From("0193f000-0000-7000-8000-000000000001");

        Assert.True(Open().Save(MateReceipts.None.With(new MateReceipt(message, MateReceipt.FingerprintOf(message, "deploy the plum"), MateSend.Sent))).IsSuccess);

        Assert.DoesNotContain("plum", System.IO.File.ReadAllText(File), StringComparison.Ordinal);
    }

    protected override IMateReceiptStore Open() => new FileMateReceiptStore(File);

    private static UnixFileMode Mode(string path) => OperatingSystem.IsWindows() ? UnixFileMode.None : System.IO.File.GetUnixFileMode(path);
}
