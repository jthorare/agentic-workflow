using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

// Two reads can run at once, the clock's and a person's retry: only the newest one counts.
public sealed partial class PhoneWallTests
{
    private readonly List<TaskCompletionSource<Result<SessionList>>> _held = [];

    private PhoneWallViewModel HeldWall() => new(
        _ =>
        {
            var held = new TaskCompletionSource<Result<SessionList>>();
            _held.Add(held);
            return held.Task;
        },
        static target => new FakeTerminal(target.Id),
        _clock);

    private static SessionList Listed(params SessionRowView[] rows) =>
        new([.. rows], [], [], new SessionListCounts(rows.Length, 0, 0), Empty: null, DateTimeOffset.UnixEpoch);

    [Fact]
    public async Task An_older_read_that_ends_last_brings_no_ended_session_back()
    {
        using var wall = HeldWall();
        var older = wall.Refresh(Cancel);
        var newer = wall.Refresh(Cancel);

        _held[1].SetResult(Listed(Session("b")));
        await newer;
        _held[0].SetResult(Listed(Session("a"), Session("b")));
        await older;

        Assert.Equal(["t-b"], wall.Pills.Select(static p => p.Name), StringComparer.Ordinal);
    }

    [Fact]
    public async Task An_older_read_that_fails_last_says_nothing_over_the_newer_list()
    {
        using var wall = HeldWall();
        wall.Show();
        var older = wall.Refresh(Cancel);
        var newer = wall.Refresh(Cancel);

        _held[1].SetResult(Listed(Session("a")));
        await newer;
        _held[0].SetResult(new Error("SND-CLI-001", ErrorKind.Unavailable, "not running"));
        await older;

        Assert.Equal((string.Empty, false, "Running"), (wall.Message, wall.CanRetry, wall.Panes[0].State));
    }
}
