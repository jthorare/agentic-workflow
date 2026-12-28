using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Instructions;
using Aw.Sindri.Infrastructure.Instructions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Instructions;

/// <summary>What the two texts read like after Sindri's own message, and where they are kept.</summary>
public sealed class StandingInstructionsTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("aw-standing-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_home, recursive: true);

    [Fact, Trait("Lane", "unit")]
    public void Text_of_the_board_comes_after_the_general_one()
    {
        var message = new StandingTexts("Use tabs.", "Use spaces.").Appended("Sindri's own words.");

        Assert.StartsWith("Sindri's own words.\n\n## Standing instructions from the owner", message, StringComparison.Ordinal);
        Assert.True(message.IndexOf("Use tabs.", StringComparison.Ordinal) < message.IndexOf("Use spaces.", StringComparison.Ordinal));
        Assert.Contains("grants no permission", message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void No_text_adds_nothing() => Assert.Equal("Sindri's own words.", StandingTexts.None.Appended("Sindri's own words."), StringComparer.Ordinal);

    [Fact, Trait("Lane", "unit")]
    public async Task A_written_text_is_read_back_and_an_empty_one_takes_it_away()
    {
        var store = new FileStandingInstructions(new FakeSindriHome(_home));
        var board = BoardId.From("brd-1");

        _ = await store.Write(board: null, "general", baseVersion: null, Token);
        _ = await store.Write(board, "of the board", baseVersion: null, Token);
        var both = (await store.Read(board, Token)).Value;
        var alone = (await store.Read(board: null, Token)).Value;
        _ = await store.Write(board, string.Empty, baseVersion: null, Token);
        var cleared = (await store.Read(board, Token)).Value;

        Assert.Equal(("general", "of the board"), (both.All, both.Board));
        Assert.Equal(("general", string.Empty), (alone.All, alone.Board));
        Assert.Equal(("general", string.Empty), (cleared.All, cleared.Board));
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("too long")]
    [InlineData("a folder")]
    public async Task A_text_file_that_cant_be_used_fails_the_read(string how)
    {
        var file = Path.Combine(Directory.CreateDirectory(Path.Combine(_home, "instructions")).FullName, "all.txt");
        if (string.Equals(how, "a folder", StringComparison.Ordinal))
        {
            _ = Directory.CreateDirectory(file);
        }
        else
        {
            await File.WriteAllTextAsync(file, new string('a', StandingTexts.MaxLength + 1), Token);
        }

        var read = await new FileStandingInstructions(new FakeSindriHome(_home)).Read(board: null, Token);

        Assert.Equal(SindriErrors.ProfileUnreadable.Code, read.Error.Code);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_write_from_a_version_is_refused_like_a_read_when_the_stored_text_is_too_long()
    {
        var file = Path.Combine(Directory.CreateDirectory(Path.Combine(_home, "instructions")).FullName, "all.txt");
        var stored = new string('a', StandingTexts.MaxLength + 1);
        await File.WriteAllTextAsync(file, stored, Token);
        var store = new FileStandingInstructions(new FakeSindriHome(_home));

        var stale = await store.Write(board: null, "mine", "0000000000000000", Token);
        var same = await store.Write(board: null, "mine", StandingTexts.VersionOf(stored), Token);
        var kept = await File.ReadAllTextAsync(file, Token);
        var replaced = await store.Write(board: null, "mine", baseVersion: null, Token);

        Assert.Equal(SindriErrors.ProfileUnreadable.Code, stale.Error.Code);
        Assert.Equal(SindriErrors.ProfileUnreadable.Code, same.Error.Code);
        Assert.Equal(stored, kept);
        Assert.False(replaced.IsError);
    }
}
