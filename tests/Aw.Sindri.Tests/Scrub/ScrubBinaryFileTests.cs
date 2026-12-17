using System.Text;
using Aw.Redaction;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Features.Scrub;
using Aw.Sindri.Infrastructure.Setup;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Scrub;

/// <summary>
/// The staged scan reads the lines of a binary file ('--text', issue 5190), where byte noise can look like a secret to a loose rule: a font file was refused because one of its lines read like a URL with a
/// password (PR 5235 review). A file git calls binary, with a NUL byte on an added line, goes through the fixed-prefix rules only.
/// </summary>
public sealed class ScrubBinaryFileTests
{
    // Byte noise that reads like a URL with a user and a password before the host: the credentialed-url rule matches it. Built at run time so no scanner reads the source as a leak.
    private static readonly string _urlLikeNoise = string.Concat("q:", "//a:b", "@c");

    // A made-up password assignment and a made-up GitHub-token-shaped string, built at run time for the same reason.
    private static readonly string _passwordAssignment = string.Concat("pass", "word = \"", "abcdefghij0123456789xy", "\"");

    private static readonly string _token = "ghp_" + new string('a', 36);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_passes_a_binary_file_whose_byte_noise_reads_like_a_url_with_a_password()
    {
        using var repo = await TempGitRepo.Create();
        await Stage(repo, "font.ttf", FontLike());

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: repo.Path), Token);

        Assert.False(done.IsError, done.IsError ? done.Error.Message : null);
    }

    // Under diff.relative the list of binary files would leave out the font at the repo root, and the scan would refuse its noise.
    [Fact, Trait("Lane", "integration")]
    public async Task Staged_run_from_a_subfolder_passes_a_binary_file_at_the_repo_root_under_diff_relative()
    {
        using var repo = await TempGitRepo.Create();
        var sub = Directory.CreateDirectory(Path.Combine(repo.Path, "sub"));
        await Stage(repo, "font.ttf", FontLike());
        _ = await repo.Git("config", "diff.relative", "true");

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: sub.FullName), Token);

        Assert.False(done.IsError, done.IsError ? done.Error.Message : null);
    }

    // Git looks for a NUL byte in a file's first 8000 bytes only, so it calls these files text, and one stray NUL must not take the other rules off them (PR 5235 review, round 2).
    [Theory, Trait("Lane", "integration")]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Staged_refuses_a_password_in_a_text_file_with_a_late_nul_byte(bool nulOnSecretLine, bool url)
    {
        using var repo = await TempGitRepo.Create();
        await Stage(repo, "dump.sql", Text(url ? _urlLikeNoise : _passwordAssignment, nulOnSecretLine));

        await AssertRefused(repo, nulOnSecretLine ? "dump.sql:402" : "dump.sql:1");
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_refuses_a_password_and_a_late_nul_byte_added_to_a_committed_text_file()
    {
        using var repo = await TempGitRepo.Create();
        await Stage(repo, "dump.sql", Encoding.ASCII.GetBytes(Filler()));
        _ = await repo.Git("-c", "user.email=t@example.invalid", "-c", "user.name=t", "commit", "-q", "--no-verify", "-m", "dump");
        await Stage(repo, "dump.sql", Text(_passwordAssignment, nulOnSecretLine: false));

        await AssertRefused(repo, "dump.sql:1");
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_refuses_a_password_in_a_file_with_an_early_nul_byte_that_gitattributes_marks_as_text()
    {
        using var repo = await TempGitRepo.Create();
        await Stage(repo, ".gitattributes", Encoding.ASCII.GetBytes("*.sql diff\n"));
        await Stage(repo, "dump.sql", Encoding.ASCII.GetBytes($"x\0y\n{_passwordAssignment}\n"));

        await AssertRefused(repo, "dump.sql:2");
    }

    // The file is plain text that .gitattributes marks binary: no NUL byte, so every rule still runs (issue 5190 case 2).
    [Fact, Trait("Lane", "integration")]
    public async Task Staged_refuses_a_password_assignment_in_a_plain_text_file_that_gitattributes_marks_binary()
    {
        using var repo = await TempGitRepo.Create();
        await Stage(repo, ".gitattributes", Encoding.ASCII.GetBytes("*.pem binary\n"));
        await Stage(repo, "key.pem", Encoding.ASCII.GetBytes($"# notes\n{_passwordAssignment}\n"));

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: repo.Path), Token);

        Assert.True(done.IsError, "the scrub passed a password in a text file marked binary");
        Assert.Equal("SND-SCRUB-002", done.Error.Code);
        Assert.Contains("key.pem:2", done.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_refuses_a_token_with_a_fixed_prefix_inside_a_binary_file()
    {
        using var repo = await TempGitRepo.Create();
        await Stage(repo, "blob.bin", [0, 1, 0, 0, (byte)'\n', 2, (byte)' ', .. Encoding.ASCII.GetBytes(_token), (byte)'\n', 0, 0, (byte)'\n']);

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: repo.Path), Token);

        Assert.True(done.IsError, "the scrub passed a token inside a binary file");
        Assert.Equal("SND-SCRUB-002", done.Error.Code);
        Assert.Contains("blob.bin:2", done.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_token, done.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Findings_keeps_every_rule_for_a_file_with_no_nul_byte_next_to_a_binary_one()
    {
        var finder = new RedactingSecretFinder(Redactor.Default);
        AddedLine[] lines = [Binary("font.ttf", 1, "\0\0"), new("notes.txt", 1, _urlLikeNoise), new("notes.txt", 2, _passwordAssignment)];

        var found = SecretScan.Findings("X-1", lines, finder);

        Assert.Equal([("notes.txt", 1), ("notes.txt", 2)], found.Select(static f => (f.Path, f.Line)));
    }

    [Fact, Trait("Lane", "unit")]
    public void Findings_has_none_for_a_file_with_a_nul_byte_whose_noise_reads_like_a_url_with_a_password()
    {
        var finder = new RedactingSecretFinder(Redactor.Default);
        AddedLine[] lines = [Binary("font.ttf", 1, "\0\u0001\0\0"), Binary("font.ttf", 2, $"\u0002{_urlLikeNoise}"), Binary("font.ttf", 3, "\0\0")];

        var found = SecretScan.Findings("X-1", lines, finder);

        Assert.Empty(found);
    }

    private static string Filler() => string.Concat(Enumerable.Repeat("a plain line of a dump, forty bytes long\n", 400));

    // The secret on line 1 and the NUL on line 402, or both on line 402: past the 8000 bytes git looks at.
    private static byte[] Text(string secret, bool nulOnSecretLine) =>
        Encoding.ASCII.GetBytes(nulOnSecretLine ? $"-- dump\n{Filler()}{secret} \0\n" : $"{secret}\n{Filler()}x\0y\n");

    private static async Task AssertRefused(TempGitRepo repo, string where)
    {
        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: repo.Path), Token);

        Assert.True(done.IsError, "the scrub passed a secret in a file git calls text");
        Assert.Equal("SND-SCRUB-002", done.Error.Code);
        Assert.EndsWith("\n" + where, done.Error.Message, StringComparison.Ordinal);
    }

    // One sign alone is not enough: a NUL byte git calls text, or a file git calls binary with no NUL.
    [Theory, Trait("Lane", "unit")]
    [InlineData("x\0y", false)]
    [InlineData("plain", true)]
    public void Findings_keeps_every_rule_when_only_one_sign_says_binary(string other, bool gitSaysBinary)
    {
        var finder = new RedactingSecretFinder(Redactor.Default);
        AddedLine[] lines = [new("a.sql", 1, _passwordAssignment) { InBinaryFile = gitSaysBinary }, new("a.sql", 2, other) { InBinaryFile = gitSaysBinary }];

        var found = SecretScan.Findings("X-1", lines, finder);

        Assert.Equal([("a.sql", 1)], found.Select(static f => (f.Path, f.Line)));
    }

    // Git prints '<added> TAB <deleted> TAB <path>' per file, NUL-terminated, the path raw; only '-' for both counts is binary, and a name that isn't UTF-8 never is.
    [Fact, Trait("Lane", "unit")]
    public void Mark_binary_marks_only_the_paths_git_lists_as_binary()
    {
        AddedLine[] lines = [new("a b\t\"c\n.bin", 1, "\0"), new("text.sql", 1, "\0"), new("odd\uFFFD.bin", 1, "\0"), new("unlisted.bin", 1, "\0")];

        var marked = GitPreCommit.MarkBinary("repo", lines, new GitRun(0, "-\t-\ta b\t\"c\n.bin\0" + "402\t0\ttext.sql\0" + "-\t-\todd\uFFFD.bin\0", string.Empty));

        Assert.Equal([true, false, false, false], marked.Value.Select(static l => l.InBinaryFile));
    }

    // Exit -1 is also what a git that didn't answer in time gives.
    [Theory, Trait("Lane", "unit")]
    [InlineData(128)]
    [InlineData(-1)]
    public void Mark_binary_fails_when_git_does(int exit)
    {
        var marked = GitPreCommit.MarkBinary("repo", [new AddedLine("a.bin", 1, "\0")], new GitRun(exit, string.Empty, "no answer"));

        Assert.Equal("SND-SCRUB-005", marked.Error.Code);
    }

    private static AddedLine Binary(string path, int line, string text) => new(path, line, text) { InBinaryFile = true };

    // A file like a font: NUL bytes on its first and last lines, and the URL-like noise on a line with no NUL of its own.
    private static byte[] FontLike() => [0, 1, 0, 0, (byte)'\n', 2, .. Encoding.ASCII.GetBytes(_urlLikeNoise), (byte)'\n', 0, 0, (byte)'\n'];

    private static async Task Stage(TempGitRepo repo, string name, byte[] content)
    {
        await File.WriteAllBytesAsync(Path.Combine(repo.Path, name), content, Token);
        _ = await repo.Git("add", name);
    }
}
