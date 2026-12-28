using Aw.Judge.Core.Images;
using Aw.Judge.Core.Providers;
using Aw.Judge.Infrastructure.Providers;
using Aw.Judge.Testing;
using Aw.Judge.Tests.Questions;
using Aw.Kernel.Testing;

namespace Aw.Judge.Tests.Providers;

[Lane(TestLane.Unit)]
public sealed class CursorImageLineTests
{
    [Fact]
    public async Task A_redacted_prompt_with_images_names_them_too()
    {
        var runner = new FakeProcessRunner().With("cursor-agent", new FakeProgram { StandardOutput = Providers.Questions.ResultText("""{"decision":"send"}""") });
        var read = await QuestionRun.ReaderWith("/evidence", "shot.png").Read(["shot.png"], "/evidence", TestContext.Current.CancellationToken);
        using var scope = new ImageScope(new FakeImageWorkspaces(), read.Images, "/evidence");
        var question = Providers.Questions.Text with { Prompt = "as sent", RedactedPrompt = "redacted", Images = read.Images, ImageScope = scope };

        _ = await new CursorCliProvider(runner, new FakeInputRedactor()).Decide(question, Providers.Questions.Input, Providers.Questions.Budget, TestContext.Current.CancellationToken);

        Assert.Contains("redacted\n\nThe images are shot.png in this directory", Assert.Single(runner.Calls).Request.Arguments[^1], StringComparison.Ordinal);
    }
}
