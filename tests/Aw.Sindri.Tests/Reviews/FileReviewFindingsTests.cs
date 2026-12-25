using Aw.Kernel.Testing;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Infrastructure.Reviews;

namespace Aw.Sindri.Tests.Reviews;

/// <summary>The saved review on this machine (issue 6742): open findings, the most serious first; no file, a broken one and a bad name are no review.</summary>
[Lane(TestLane.Integration)]
public sealed class FileReviewFindingsTests : IDisposable
{
    private readonly string _state = Directory.CreateTempSubdirectory("aw-findings").FullName;

    public void Dispose() => Directory.Delete(_state, recursive: true);

    private void Save(string json)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_state, "acme-api", "reviews")).FullName;
        File.WriteAllText(Path.Combine(folder, "7.json"), json);
    }

    private ReviewFindings? Read(string owner = "acme") => new FileReviewFindings(_state).Read(new ReviewPullRef(owner, "api", 7));

    [Fact]
    public void Open_findings_come_back_the_most_serious_first()
    {
        Save("""
            {"last_reviewed_sha":"abc1","reviewers":[{"issues":[
              {"severity":"nit","path":"a.cs","line":3,"summary":"Name","body":"Rename."},
              {"severity":"blocking","path":null,"line":null,"summary":"Loses data","body":"Keep it."},
              {"severity":"issue","summary":"Fixed already","body":"","addressed":true}]}]}
            """);

        var found = Read();

        Assert.NotNull(found);
        Assert.Equal("abc1", found.ReviewedSha);
        Assert.Equal([new ReviewFinding("blocking", Path: null, Line: null, "Loses data", "Keep it."), new ReviewFinding("nit", "a.cs", 3, "Name", "Rename.")], found.Items);
    }

    [Fact]
    public void No_file_a_broken_file_and_a_bad_name_are_no_review()
    {
        Assert.Null(Read());
        Save("{\"reviewers\":[");
        Assert.Null(Read());
        Assert.Null(Read(".."));
    }
}
