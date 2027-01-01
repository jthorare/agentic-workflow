using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The prompt hook adds the brief of a card's column to exactly the text it was written for (issue 6858). It runs the real commands in 'sh'.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class PromptHookBriefTests : IDisposable
{
    private const string Context = "This brief replaces earlier column briefs.\nSay \"hi\" \\ to <all>.";

    private readonly string _home = Directory.CreateTempSubdirectory("aw-prompt-brief-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string BriefFile => FileOf(LaunchFiles.BriefSuffix);

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private string FileOf(string suffix) => Path.Combine(_home, LaunchFiles.Directory, A.FirstLaunchId.Value + suffix);

    private LaunchFileStore Files() => new(new LauncherOptions(_home));

    private Task<string> Submit(string prompt, bool markers = false) =>
        HookShell.Run(TurnHookCommands.Prompt(markers, column: true), _home, A.FirstLaunchId, resultFile: null, JsonSerializer.Serialize(new Dictionary<string, string>(StringComparer.Ordinal) { ["session_id"] = "s", ["prompt"] = prompt }), Token);

    [Theory]
    [InlineData("/prChampion 42", false)]
    [InlineData("/prChampion 42", true)]
    [InlineData("say \"yes\" and 'no' \\ back\nsecond line\n\tthird $HOME `x` é", false)]
    [InlineData("say \"yes\" and 'no' \\ back\nsecond line\n\tthird $HOME `x` é", true)]
    public async Task The_same_prompt_brings_the_brief_once(string prompt, bool markers)
    {
        Assert.True(Files().Brief(A.FirstLaunchId, prompt, Context));

        Assert.Equal(Context, (await Submit(prompt, markers)).TrimEnd('\n'));
        Assert.False(File.Exists(BriefFile));
        Assert.Empty(await Submit(prompt, markers));
    }

    [Theory]
    [InlineData("/prChampion 421")]
    [InlineData("/prChampion 4")]
    [InlineData("why did \"/prChampion 42\" run?")]
    [InlineData("/prChampion 42 ")]
    [InlineData("")]
    public async Task Another_prompt_brings_nothing_and_keeps_the_brief(string prompt)
    {
        _ = Files().Brief(A.FirstLaunchId, "/prChampion 42", Context);

        Assert.Empty(await Submit(prompt));
        Assert.True(File.Exists(BriefFile));
        Assert.True(Files().BriefWaits(A.FirstLaunchId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("""{"prompt":"/prChampion 42"}""")]
    [InlineData("""{"prompt":"/prChampion 42","context":7}""")]
    public async Task With_no_brief_or_a_broken_one_the_turn_is_marked_as_before(string? broken)
    {
        _ = Directory.CreateDirectory(Path.Combine(_home, LaunchFiles.Directory));
        await File.WriteAllTextAsync(FileOf(LaunchFiles.TurnEndedSuffix), string.Empty, Token);
        if (broken is not null)
        {
            await File.WriteAllTextAsync(BriefFile, broken, Token);
        }

        Assert.Empty(await Submit("/prChampion 42", markers: true));
        Assert.False(File.Exists(FileOf(LaunchFiles.TurnEndedSuffix)));
        Assert.True(File.Exists(FileOf(LaunchFiles.PromptedSuffix)));
    }

    [Fact]
    public async Task A_hook_input_without_a_prompt_brings_nothing()
    {
        _ = Files().Brief(A.FirstLaunchId, "/prChampion 42", Context);

        Assert.Empty(await HookShell.Run(TurnHookCommands.Prompt(markers: false, column: true), _home, A.FirstLaunchId, resultFile: null, "{}", Token));
        Assert.Empty(await HookShell.Run(TurnHookCommands.Prompt(markers: false, column: true), _home, A.FirstLaunchId, resultFile: null, string.Empty, Token));
    }

    // a sandboxed agent sees 'launches' as a link out of its session home
    [Fact]
    public async Task A_hook_that_reaches_the_folder_through_a_link_reads_the_brief()
    {
        _ = Files().Brief(A.FirstLaunchId, "/prChampion 42", Context);
        var inside = Directory.CreateDirectory(Path.Combine(_home, "session-home")).FullName;
        _ = Directory.CreateSymbolicLink(Path.Combine(inside, LaunchFiles.Directory), Path.Combine(_home, LaunchFiles.Directory));

        var said = await HookShell.Run(TurnHookCommands.Prompt(markers: false, column: true), inside, A.FirstLaunchId, resultFile: null, """{"prompt":"/prChampion 42"}""", Token);

        Assert.Equal(Context, said.TrimEnd('\n'));
        Assert.False(File.Exists(BriefFile));
    }

    [Fact]
    public void Only_the_owner_can_read_the_file_and_the_launchs_cleanup_removes_it()
    {
        _ = Files().Brief(A.FirstLaunchId, "/prChampion 42", Context);

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(BriefFile));
        Assert.Contains(A.FirstLaunchId, Files().Launches());
        Files().Forget(A.FirstLaunchId);
        Assert.False(File.Exists(BriefFile));
    }

    [Fact]
    public void A_text_without_a_brief_takes_the_old_one_away()
    {
        _ = Files().Brief(A.FirstLaunchId, "/prChampion 42", Context);

        Assert.False(Files().Brief(A.FirstLaunchId, "hello", context: null));
        Assert.False(File.Exists(BriefFile));
    }

    [Fact]
    public void A_brief_that_cannot_be_written_is_left_out()
    {
        File.WriteAllText(Path.Combine(_home, LaunchFiles.Directory), "in the way");

        Assert.False(Files().Brief(A.FirstLaunchId, "/prChampion 42", Context));
    }
}
