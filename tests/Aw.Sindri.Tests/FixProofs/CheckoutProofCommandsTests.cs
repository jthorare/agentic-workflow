using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Infrastructure.FixProofs;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Prepare;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>The board's command on a real checkout: it sees the commit's files and not the worktree's, no secret of Sindri's, and nothing stays behind.</summary>
[Lane(TestLane.Integration)]
public sealed class CheckoutProofCommandsTests : IDisposable
{
    private readonly TempHome _home = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    [Fact]
    public async Task The_command_runs_on_the_commits_own_files_without_a_shell_or_a_secret()
    {
        using var repo = await TempGitRepo.Create();
        var script = Path.Combine(repo.Path, "prove.sh");
        await File.WriteAllTextAsync(script, "printf '%s|' \"$1\" \"$SECRET_TOKEN\" \"$NAMED\" \"$SINDRI_PROOF_CARD\" \"$(git rev-parse HEAD)\" \"$(git status --porcelain | wc -l | tr -d ' ')\" \"$SINDRI_PROOF_POLICY\" \"$SINDRI_PROOF_DIR\"\n", Token);
        _ = await repo.Git("add", ".");
        await TempGitRepo.GitAs(repo.Path, "commit", "-qm", "prove");
        var head = (await repo.Git("rev-parse", "HEAD")).Trim();
        await File.WriteAllTextAsync(script, "echo an agent changed this\n", Token);

        var ran = (await Run(repo.Path, head, ProofRunnerMode.CliStdout, "sh", "prove.sh", "$(whoami)")).Value;

        Assert.Equal(0, ran.ExitCode);
        Assert.StartsWith($"$(whoami)|||crd-a|{head}|0|invariantOnly|", ran.Stdout, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.GetDirectoryName(ran.Stdout.TrimEnd('|').Split('|')[^1])));
    }

    [Theory]
    [InlineData("cp \"$0\" \"$SINDRI_PROOF_DIR/pack.json\"", true)]
    [InlineData("ln -s /etc/hosts \"$SINDRI_PROOF_DIR/pack.json\"", false)]
    [InlineData("true", false)]
    public async Task A_pack_is_read_only_when_it_is_an_ordinary_file_in_the_runs_own_folder(string body, bool reads)
    {
        using var repo = await TempGitRepo.Create();
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "prove.sh"), body + "\n", Token);
        _ = await repo.Git("add", ".");
        await TempGitRepo.GitAs(repo.Path, "commit", "-qm", "prove");

        var ran = await Run(repo.Path, (await repo.Git("rev-parse", "HEAD")).Trim(), ProofRunnerMode.UiEvidencePack, "sh", "prove.sh");

        Assert.Equal(reads, ran.IsSuccess);
        Assert.Equal(reads, ran.IsSuccess && ran.Value.Pack is not null);
    }

    [Fact]
    public async Task A_failed_command_hands_on_the_end_of_its_complaint_without_secrets_or_control_characters()
    {
        using var repo = await TempGitRepo.Create();
        var secret = "ghp_" + new string('a', 36);
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "prove.sh"), $"i=0; while [ $i -lt 3000 ]; do echo \"noise $i\" >&2; i=$((i+1)); done\nprintf 'token {secret}\\n\\033[31mno database\\n' >&2\nexit 1\n", Token);
        _ = await repo.Git("add", ".");
        await TempGitRepo.GitAs(repo.Path, "commit", "-qm", "prove");

        var ran = (await Run(repo.Path, (await repo.Git("rev-parse", "HEAD")).Trim(), ProofRunnerMode.CliStdout, "sh", "prove.sh")).Value;

        Assert.Equal(1, ran.ExitCode);
        Assert.EndsWith("\\x1B[31mno database", ran.Stderr, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, ran.Stderr, StringComparison.Ordinal);
        Assert.InRange(ran.Stderr.Length, 1, 1024);
    }

    [Fact]
    public async Task A_commit_the_repository_lacks_and_a_program_outside_the_checkout_never_run()
    {
        using var repo = await TempGitRepo.Create();
        var head = (await repo.Git("rev-parse", "HEAD")).Trim();

        Assert.Equal("SND-PROOF-007", (await Run(repo.Path, new string('d', 40), ProofRunnerMode.CliStdout, "true")).Error.Code);
        Assert.Equal("SND-PROOF-011", (await Run(repo.Path, head, ProofRunnerMode.CliStdout, "../evil.sh")).Error.Code);
        Assert.Equal("SND-PROOF-011", (await Run(repo.Path, head, ProofRunnerMode.CliStdout, "no-such-program-here")).Error.Code);
    }

    [Theory]
    [InlineData("../pack.json")]
    [InlineData("/etc/hosts")]
    [InlineData("file:///etc/hosts")]
    [InlineData("~/pack.json")]
    [InlineData("a//pack.json")]
    [InlineData("link/pack.json")]
    [InlineData("pack.json\0.png")]
    public void A_path_that_could_leave_the_folder_is_refused(string path)
    {
        var root = Directory.CreateDirectory(Path.Combine(_home.Path, "proofs")).FullName;
        var evil = Directory.CreateDirectory(Path.Combine(_home.Path, "proofs-evil")).FullName;
        File.WriteAllText(Path.Combine(evil, "pack.json"), "{}");
        File.WriteAllText(Path.Combine(root, "pack.json"), "{}");
        _ = Directory.CreateSymbolicLink(Path.Combine(root, "link"), evil);

        Assert.Equal("SND-PROOF-007", CanonicalProofPath.Find(root, path).Error.Code);
        Assert.True(CanonicalProofPath.Find(root, "pack.json").IsSuccess);
    }

    [Fact]
    public async Task A_command_sees_the_accepted_pictures_and_can_not_change_them_and_its_screens_come_back()
    {
        using var repo = await TempGitRepo.Create();
        var baselines = new FileProofBaselines(new FakeSindriHome(_home.Path));
        Assert.Null((await baselines.Accept("Acme/api", "home", _png, Token)).Value);
        const string Pack = """{"visuals":[{"baselineKey":"home","diffScore":0.4,"pageLintCount":0,"judgeVerdict":"looks-right"}]}""";
#pragma warning disable MA0136 // a raw string with line ends is the readable form of this script
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "prove.sh"), $"""
            cd "$SINDRI_PROOF_BASELINES_DIR" && ls
            (echo no > home.png) 2>/dev/null && echo written
            (echo no > other.png) 2>/dev/null && echo added
            cp home.png "$SINDRI_PROOF_DIR/visual-home-after.png"; cp home.png "$SINDRI_PROOF_DIR/visual-other-after.png"
            printf '%s' '{Pack}' > "$SINDRI_PROOF_DIR/pack.json"; printf '%s' "$SINDRI_PROOF_BASELINES_DIR"

            """, Token);
#pragma warning restore MA0136
        _ = await repo.Git("add", ".");
        await TempGitRepo.GitAs(repo.Path, "commit", "-qm", "prove");

        var ran = (await Run(repo.Path, (await repo.Git("rev-parse", "HEAD")).Trim(), ProofRunnerMode.UiEvidencePack, "sh", "prove.sh")).Value;

        var said = ran.Stdout.Split('\n');
        Assert.Equal(2, said.Length);
        Assert.Equal("home.png", said[0]);
        Assert.False(Directory.Exists(said[1]));
        Assert.Equal((ProofSide.New, "home"), Assert.Single(ran.Visuals).Key);
    }

    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1];

    private ValueTask<Kernel.Result<ProofCommandRun>> Run(string repo, string head, ProofRunnerMode mode, params string[] command)
    {
        // why set here: the runner removes a variable by name, so the parent must be seen to have it
        var parent = new Dictionary<string, string>(StringComparer.Ordinal) { ["PATH"] = "x", ["SECRET_TOKEN"] = "x", ["NAMED"] = "x" };
        var process = new ProofProcess(new ProcessToolRunner(), new RedactingScrubber(Redactor.Default), () => parent);
        return new CheckoutProofCommands(process, new PairedBenchmarkCommand(process, new FakeHeavySlots(), TimeProvider.System), new FileProofBaselines(new FakeSindriHome(_home.Path)))
            .Run(new ProofCommandAsk(repo, 1, head, BoardCardId.From("crd-a"), "run-1", new ProofRunnerConfig(command, mode, TimeoutSeconds: 30)) { Repo = "acme/api" }, Token);
    }
}
