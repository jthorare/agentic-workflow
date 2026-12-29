using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Chat;

/// <summary>A link in a chat that doesn't open says why. Only a web page that the phone can reach is handed to it.</summary>
[Lane(TestLane.Unit)]
public sealed class ChatLinkTests
{
    private const string OnComputer = "This only opens on the computer, not on this phone. ";

    private readonly List<Uri> _asked = [];
    private readonly LinkNote _note = new();

    [Theory]
    [InlineData("http://localhost:3000/orders", "Open localhost:3000")]
    [InlineData("http://127.0.0.1:8080/", "Open 127.0.0.1:8080")]
    [InlineData("http://0.0.0.0:3000/", "Open 0.0.0.0:3000")]
    [InlineData("http://app.localhost/", "Open app.localhost")]
    [InlineData("https://localhost/", "Open localhost")]
    [InlineData("file:///Users/dev/build.log", "Open build.log")]
    public async Task An_address_of_the_computer_is_never_handed_to_the_phone(string address, string label)
    {
        var link = Assert.Single(TextLinks.LinksIn("See " + address + " now"));
        Assert.Equal(label, link.Label);

        await _note.Open(link.Address, Opens);

        Assert.Empty(_asked);
        Assert.Equal(OnComputer + address, _note.Unopened);
    }

    [Fact]
    public async Task A_page_that_the_phone_could_not_open_says_so_until_one_opens()
    {
        var page = new Uri("https://example.com/a");

        await _note.Open(page, static (_, _) => Task.FromResult(false));
        Assert.Equal("This phone couldn't open the page. https://example.com/a", _note.Unopened);

        await _note.Open(page, Opens);

        Assert.Equal(page, Assert.Single(_asked));
        Assert.Null(_note.Unopened);
    }

    [Fact]
    public async Task A_new_note_pulls_the_page_to_it_once()
    {
        await _note.Open(new Uri("file:///Users/dev/build.log"), Opens);

        Assert.Equal((true, false), (_note.TakeUnseen(), _note.TakeUnseen()));
    }

    [Fact]
    public void Files_push_no_page_out()
    {
        var links = TextLinks.LinksIn("file:///a file:///b file:///c https://example.com/p");

        Assert.Equal(["https://example.com/p", "file:///a", "file:///b"], links.Select(static l => l.Address.AbsoluteUri), StringComparer.Ordinal);
    }

    [Fact]
    public void No_other_scheme_and_no_plain_page_of_the_web_is_a_link() =>
        Assert.Empty(TextLinks.LinksIn("javascript:alert(1) ssh://studio profile://x mailto:dev@example.com http://example.com http://localhost.example.com tel:123"));

    private Task<bool> Opens(Uri address, CancellationToken cancellationToken)
    {
        _asked.Add(address);
        return Task.FromResult(true);
    }
}
