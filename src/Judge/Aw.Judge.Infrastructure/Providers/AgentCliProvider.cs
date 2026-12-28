using System.Text.Json.Nodes;
using Aw.Judge.Core.Images;
using Aw.Judge.Core.Ports;
using Aw.Judge.Core.Processes;
using Aw.Judge.Core.Providers;
using Aw.Judge.Core.Secrets;

namespace Aw.Judge.Infrastructure.Providers;

/// <summary>
/// An agent CLI run headless on a small fast model: each question gets a fresh empty temp directory (deleted
/// afterwards) and the recursion guard AW_JUDGE_CHILD=1, which makes every aw:* hook in the child exit at once; the
/// judge's own secrets (SecretNames.Variables: a model reading untrusted text has no use for them) are removed
/// from the environment the child inherits. The model sees the question's prompt only, which carries the input's fields
/// already capped; the raw input is never sent. The subclass decides how the prompt reaches its CLI: claude and codex
/// read it on standard input, so no input size can hit the system's argument limit; cursor takes it as an argument,
/// a text prompt capped at CursorCliProvider.PromptCap.
/// The subclass says how to call its CLI and how to read its output; the run's end maps the same way for all of them:
/// a missing binary is unavailable ('not-installed'), one the system refuses to start is errored ('spawn-failed').
/// </summary>
/// <param name="runner">Runs the CLI.</param>
/// <param name="cli">Which agent CLI this is.</param>
internal abstract class AgentCliProvider(IProcessRunner runner, AgentCliName cli) : IModelProvider
{
    /// <inheritdoc />
    public ProviderName Name => AgentCliNames.Provider(cli);

    /// <inheritdoc />
    public IReadOnlySet<ContentClass> Classes { get; } = new HashSet<ContentClass>(ContentClasses.All);

    /// <inheritdoc />
    public async ValueTask<ProviderResult> Decide(QuestionRef question, JsonNode? input, TimeSpan budget, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);
        using var workspace = TempWorkspace.Create();
        var (call, failure) = BuildCall(question, input, workspace.Path);
        if (call is null)
        {
            return new ProviderErrored(failure);
        }

        var result = await runner.Run(Request(call, question, budget), cancellationToken).ConfigureAwait(false);
        return result.End switch
        {
            ProcessEnd.NotStarted => new ProviderUnavailable(ProviderReasons.NotInstalled),
            ProcessEnd.FailedToStart => new ProviderErrored(ProviderReasons.SpawnFailed),
            ProcessEnd.TimedOut => new ProviderUnavailable(ProviderUnavailable.Timeout),
            ProcessEnd.Exited when result.ExitCode != 0 => Errored(ProviderReasons.Exit(result.ExitCode), Match(result.StandardError) ?? LimitIn(result.StandardOutput)),
            ProcessEnd.Exited => Read(result.StandardOutput, question),
            _ => throw new InvalidOperationException($"unknown process end {result.End}"),
        };
    }

    // The attachments were read once before any provider; an image call reads per-call copies of those bytes. Else an image question
    // names its screenshots in its input, and a text question has none. The call, or the reason code when there is none.
    private (AgentCliCall? Call, string Failure) BuildCall(QuestionRef question, JsonNode? input, string workspace)
    {
        if (question.Images.Count > 0)
        {
            return Opened(question) is { } images
                ? (ForImage(Named(question, images), new ImageEvidence(images.Files[0], images.Path, images.Files.Count > 1 ? images.Files[1] : null, [.. images.Files.Skip(2)]), workspace), "")
                : (null, ProviderReasons.ImageWorkspace);
        }

        if (question.ContentClass != ContentClass.Image)
        {
            return (ForText(question, input, workspace), "");
        }

        return Evidence(input) is { } evidence
            ? (ForImage(question, evidence, workspace), "")
            : (null, ProviderReasons.InvalidImageInput);
    }

    // Only visual-critique's own prompt names its screenshots; any other question that carries images gets one line naming the files, in order.
    private static QuestionRef Named(QuestionRef question, IImageFolder images)
    {
        if (question.ContentClass == ContentClass.Image)
        {
            return question;
        }

        var line = $"\n\nThe images are {string.Join(", ", images.Files)} in this directory, in the order the question lists them.";
        return question with { Prompt = question.Prompt + line, RedactedPrompt = question.RedactedPrompt is { } redacted ? redacted + line : null };
    }

    // The question's image directory, made on first use; null when there is no scope or the directory can't be written.
    private static IImageFolder? Opened(QuestionRef question)
    {
        try
        {
            return question.ImageScope?.Open();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The call for a text question, run in the fresh workspace.</summary>
    /// <param name="question">The question.</param>
    /// <param name="input">The input.</param>
    /// <param name="workspace">The fresh empty directory.</param>
    /// <returns>The call.</returns>
    protected abstract AgentCliCall ForText(QuestionRef question, JsonNode? input, string workspace);

    /// <summary>The call for an image question.</summary>
    /// <param name="question">The question.</param>
    /// <param name="evidence">The screenshots.</param>
    /// <param name="workspace">The fresh empty directory.</param>
    /// <returns>The call.</returns>
    protected abstract AgentCliCall ForImage(QuestionRef question, ImageEvidence evidence, string workspace);

    /// <summary>Reads the CLI's standard output (it exited 0).</summary>
    /// <param name="output">The output.</param>
    /// <param name="question">The question.</param>
    /// <returns>Decided, or errored with why.</returns>
    protected abstract ProviderResult Read(string output, QuestionRef question);

    /// <summary>
    /// The usage-limit pattern in what the CLI printed before a non-zero exit, on the channel it marks as an error (an error envelope,
    /// an error event); null when there is none. The default reads nothing: standard error is matched by the caller.
    /// </summary>
    /// <param name="output">The CLI's standard output.</param>
    /// <returns>The pattern's id, or null.</returns>
    protected virtual string? LimitIn(string output) => null;

    /// <summary>The usage-limit pattern in a message; the default knows Claude's and Codex's wording, the Cursor provider adds its own.</summary>
    /// <param name="message">The error text.</param>
    /// <returns>The pattern's id, or null.</returns>
    protected virtual string? Match(string? message) => UsageLimitMatcher.Match(message);

    /// <summary>An errored result, flagged as a usage limit when a pattern fired; the reason code is the same either way.</summary>
    /// <param name="reasonCode">Why, as before the flag existed ('exit-1', 'cli-reported-error').</param>
    /// <param name="limitPattern">The id of the usage-limit pattern that fired, or null.</param>
    /// <returns>The result.</returns>
    protected static ProviderErrored Errored(string reasonCode, string? limitPattern) =>
        limitPattern is null ? new ProviderErrored(reasonCode) : new ProviderErrored(reasonCode) { UsageLimit = true, LimitPattern = limitPattern };

    // Null (invalid-image-input) when the paths are missing or the directory isn't absolute, which the question's own
    // check already refuses; resolving a relative directory would throw.
    private static ImageEvidence? Evidence(JsonNode? input) =>
        input is JsonObject && WireJson.Read<ImageEvidence>(WireJson.Text(input)) is { } evidence && Path.IsPathFullyQualified(evidence.EvidenceDir)
            ? evidence
            : null;

    private ProcessRequest Request(AgentCliCall call, QuestionRef question, TimeSpan budget) => new()
    {
        FileName = AgentCliNames.Binary(cli),
        Arguments = call.Arguments,
        StandardInput = call.StandardInput,
        WorkingDirectory = call.WorkingDirectory,
        Environment = new Dictionary<string, string>(call.Environment, StringComparer.Ordinal) { ["AW_JUDGE_CHILD"] = "1" },
        InheritOnly = call.InheritOnly ?? (question.MinimalEnvironment ? AgentCliEnvironment.Minimal(cli) : null),
        Unset = SecretNames.Variables,
        Timeout = budget,
    };
}
