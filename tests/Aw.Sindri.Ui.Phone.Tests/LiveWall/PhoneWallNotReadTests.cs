using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>The phone's Wall while the computer has not read its agent list: a calm line, no error words.</summary>
[Lane(TestLane.Unit)]
public sealed class PhoneWallNotReadTests
{
    [Fact]
    public async Task A_list_not_read_yet_says_it_is_being_read()
    {
        using var wall = new PhoneWallViewModel(
            _ => Task.FromResult<Result<SessionList>>(new Error("SND-SESSION-002", ErrorKind.Unavailable, "the agent list is not read yet")),
            static _ => throw new InvalidOperationException("no pane, so no terminal"),
            new FakeTimeProvider());
        wall.Show();

        await wall.Refresh(TestContext.Current.CancellationToken);

        Assert.Equal("Reading the agent list…", wall.Message);
    }
}
