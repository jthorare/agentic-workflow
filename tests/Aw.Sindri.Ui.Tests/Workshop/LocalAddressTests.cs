using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Which addresses the Workshop opens (issue 7046): web pages of this computer, typed short, and nothing that only looks like one.</summary>
[Lane(TestLane.Unit)]
public sealed class LocalAddressTests
{
    [Theory]
    [InlineData("localhost:5173", "http://localhost:5173/")]
    [InlineData("  localhost:5173/a?b=1  ", "http://localhost:5173/a?b=1")]
    [InlineData("5173", "http://localhost:5173/")]
    [InlineData("127.0.0.1:8080", "http://127.0.0.1:8080/")]
    [InlineData("[::1]:3000", "http://[::1]:3000/")]
    [InlineData("https://localhost:7443/x", "https://localhost:7443/x")]
    [InlineData("LOCALHOST:5173", "http://localhost:5173/")]
    public void A_typed_local_address_reads_and_is_local(string typed, string address)
    {
        var read = LocalAddress.Read(typed);

        Assert.Equal(address, read?.AbsoluteUri);
        Assert.True(LocalAddress.IsLocal(Assert.IsType<Uri>(read)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("localhost:notaport")]
    [InlineData("99999")]
    [InlineData("0")]
    [InlineData("javascript:alert(1)")]
    [InlineData("two words")]
    public void Words_that_are_no_address_read_as_none(string typed) => Assert.Null(LocalAddress.Read(typed));

    [Theory]
    [InlineData("http://example.com/")]
    [InlineData("http://localhost.example.com/")]
    [InlineData("http://localhost@example.com/")]
    [InlineData("http://127.0.0.2/")]
    [InlineData("http://0.0.0.0:5173/")]
    [InlineData("http://192.168.1.4:5173/")]
    [InlineData("ftp://localhost/")]
    [InlineData("file:///etc/hosts")]
    [InlineData("data:text/html,hello")]
    [InlineData("mailto:someone@localhost")]
    [InlineData("about:blank")]
    public void An_address_that_only_looks_local_is_not(string address) => Assert.False(LocalAddress.IsLocal(new Uri(address)));

    [Theory]
    [InlineData("http://localhost:5173/", "localhost:5173")]
    [InlineData("http://localhost:5173/a/?b=1#c", "localhost:5173/a/?b=1#c")]
    [InlineData("https://localhost:7443/", "https://localhost:7443")]
    public void An_address_is_written_as_a_person_types_it(string address, string words) => Assert.Equal(words, LocalAddress.Words(new Uri(address)));
}
