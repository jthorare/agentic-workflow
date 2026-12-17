using System.Text;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Features.Scrub;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Scrub;

/// <summary>
/// 'sindri scrub --pushed' treats a binary file as the staged scan does (<see cref="ScrubBinaryFileTests"/>): byte noise that reads like a password doesn't refuse the push, a token with a fixed prefix does,
/// and a file git calls text keeps every rule.
/// </summary>
public sealed class ScrubPushedBinaryTests
{
    // Made up, and built at run time so no scanner reads the source as a leak.
    private static readonly string _urlLikeNoise = string.Concat("q:", "//a:b", "@c");

    private static readonly string _passwordAssignment = string.Concat("pass", "word = \"", "abcdefghij0123456789xy", "\"");

    private static readonly string _token = "ghp_" + new string('a', 36);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "integration")]
    public async Task A_pushed_binary_file_whose_byte_noise_reads_like_a_url_with_a_password_passes()
    {
        using var repo = await TempGitRepo.Create();

        var done = await Push(repo, "font.ttf", BinaryWith(_urlLikeNoise));

        Assert.True(done.IsSuccess, done.IsError ? done.Error.Message : null);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_pushed_binary_file_that_holds_a_token_is_refused()
    {
        using var repo = await TempGitRepo.Create();

        var done = await Push(repo, "blob.bin", BinaryWith(" " + _token));

        AssertRefused(done, "blob.bin:2");
        Assert.DoesNotContain(_token, done.Error.Message, StringComparison.Ordinal);
    }

    // Git looks for a NUL byte in the first 8000 bytes only, so it calls this file text.
    [Fact, Trait("Lane", "integration")]
    public async Task A_pushed_text_file_with_a_late_nul_byte_keeps_every_rule()
    {
        using var repo = await TempGitRepo.Create();
        var filler = string.Concat(Enumerable.Repeat("-- a plain line of filler\n", 400));

        var done = await Push(repo, "dump.sql", Encoding.ASCII.GetBytes($"{_passwordAssignment}\n{filler}x\0y\n"));

        AssertRefused(done, "dump.sql:1");
    }

    private static byte[] BinaryWith(string text) => [0, 1, 0, 0, (byte)'\n', 2, .. Encoding.ASCII.GetBytes(text), (byte)'\n', 0, 0, (byte)'\n'];

    // Commits the file on top of a commit the remote has, and scans that push.
    private static async Task<Result<ScrubResponse>> Push(TempGitRepo repo, string name, byte[] content)
    {
        _ = await repo.Git("update-ref", "refs/remotes/origin/main", "HEAD");
        await File.WriteAllBytesAsync(Path.Combine(repo.Path, name), content, Token);
        _ = await repo.Git("add", name);
        _ = await repo.Git([.. IsolatedGit.NoHooks, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "-m", "change"]);
        return await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Pushed, Repo: repo.Path, Pushed: [await repo.Git("rev-parse", "HEAD")]), Token);
    }

    private static void AssertRefused(Result<ScrubResponse> done, string where)
    {
        Assert.True(done.IsError, "the pushed secret passed the scan");
        Assert.Equal("SND-SCRUB-007", done.Error.Code);
        Assert.Contains(where, done.Error.Message, StringComparison.Ordinal);
    }
}
