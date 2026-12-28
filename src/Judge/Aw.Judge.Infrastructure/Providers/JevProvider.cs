using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Aw.Judge.Core.Config;
using Aw.Judge.Core.Evaluation;
using Aw.Judge.Core.Images;
using Aw.Judge.Core.Ports;
using Aw.Judge.Core.Providers;
using Aw.Judge.Core.Questions;
using Aw.Judge.Core.Secrets;
using Aw.Kernel.Json;

namespace Aw.Judge.Infrastructure.Providers;

/// <summary>
/// Jev, the TypeSafe API (POST https://api.typesafe.ai/v1/systemone), for the text classes: one 'choice' question per
/// call whose options are the question's outputs, each with its criterion (or its own name). The API key comes from
/// the secret source; without one Jev is unavailable ('no-api-key'), which is not a failure. Everything taken from the
/// input leaves the machine for a third party, so the request's criteria are redacted, and both its state and its instructions (the question's prompt,
/// which embeds input fields word for word) are redacted, then capped at the question's own cap (QuestionRef.InputCapChars), else at
/// config.json's providers.inputCapChars (the catalog sets it on the question), else at ProvidersConfig.DefaultInputCapChars; over the cap
/// only the longest strings are cut (InputCap), and in the
/// instructions only the text inside the prompt's fenced blocks (UntrustedText.CappedPrompt), or the middle of a prompt with none. When
/// redaction makes two criteria the same, Jev is not asked ('redacted-criteria-alike'). A non-success status is
/// errored ('http-NNN'); past the budget, the key read included, it is unavailable ('timeout'); unreachable is unavailable ('network-error').
/// </summary>
/// <param name="http">Sends the request (owned: disposed with the provider).</param>
/// <param name="secrets">Reads the API key.</param>
/// <param name="redactor">Strips secrets from the input before it leaves the machine.</param>
/// <param name="scaler">Shrinks an image too big for Jev before it is sent; null sends images as they are.</param>
/// <param name="endpoint">Where requests go (JevEndpoint reads AW_JUDGE_JEV_URL); null is the real Jev.</param>
internal sealed partial class JevProvider(HttpClient http, ISecretSource secrets, IInputRedactor redactor, IImageScaler? scaler = null, Uri? endpoint = null) : IModelProvider, IDisposable
{
    /// <summary>The model.</summary>
    public const string Model = Core.Batching.JevModel.Id;

    /// <summary>The API's choice-option limit.</summary>
    public const int MaxOptions = 255;

    private const string QuestionId = "decision";

    // The least state a call is sent, and what the request's own JSON (model, keys, quotes) takes out of the cap.
    private const int MinStateChars = 1_000;

    private const int EnvelopeChars = 500;

    private const string ImagesHeader = "TypeSafe-Danger-Zone-Images";

    private const string LongContextHeader = "TypeSafe-Danger-Zone-Long-Context";

    private const string ImageSentence = "\n\nThe images are in `images`, in the order the input lists them.";

    private static readonly Uri _endpoint = new("https://api.typesafe.ai/v1/systemone");

    private readonly Uri _target = endpoint ?? _endpoint;

    /// <summary>Shrinks an image too big for Jev before it is sent; null sends images as they are.</summary>
    internal IImageScaler? Scaler { get; } = scaler;

    /// <inheritdoc />
    public ProviderName Name => ProviderName.Jev;

    /// <inheritdoc />
    public IReadOnlySet<ContentClass> Classes { get; } = new HashSet<ContentClass>(ContentClasses.All);

    // One call to Jev as the question stands (a hook's best-effort call goes through Decide in JevProvider.BestEffort first).
    private async ValueTask<ProviderResult> DecideOnce(QuestionRef question, JsonNode? input, TimeSpan budget, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);
        cancellationToken.ThrowIfCancellationRequested();
        if (Refused(question) is { } refused)
        {
            return refused;
        }

        // Two options Jev would see alike once redacted are the CLIs' to tell apart.
        if (RedactionMergesCriteria(question))
        {
            return new ProviderUnavailable(ProviderReasons.RedactedCriteriaAlike);
        }

        // An image too big for Jev is shrunk first (once per image per call); one that still can't be sent is the CLIs' to read.
        if (Fitted(question.Images) is not { } sent)
        {
            return new ProviderUnavailable(ProviderUnavailable.ImageOutOfLimits);
        }

        question = question with { Images = sent };

        return await Ask(question, input, sent, budget, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<ProviderResult> Ask(QuestionRef question, JsonNode? input, List<ImageAttachment> sent, TimeSpan budget, CancellationToken cancellationToken)
    {
        // The key read is inside the budget: with no key in the environment it asks the keychain, which can sit on its
        // unlock prompt, and that wait must end at the budget like the call itself.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(budget);
        try
        {
            if (await secrets.Read(SecretName.TypeSafeApiKey, deadline.Token).ConfigureAwait(false) is not { } key)
            {
                return new ProviderUnavailable(ProviderReasons.NoApiKey);
            }

            var cap = question.InputCapChars ?? ProvidersConfig.DefaultInputCapChars;
            using var request = Request(question, input, cap, key);
            using var response = await http.SendAsync(request, deadline.Token).ConfigureAwait(false);
            return await Answer(response, question, sent, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return new ProviderUnavailable(ProviderUnavailable.Timeout);
        }
        catch (HttpRequestException)
        {
            return new ProviderUnavailable(ProviderReasons.NetworkError);
        }
    }

    // What Jev can't take, decided before anything is read or sent: too many options, a question that needs reasons or
    // any other extra answer field (Jev only classifies) unless the question lets Jev settle it anyway (visual-critique:
    // a page that looks right needs none).
    private static ProviderResult? Refused(QuestionRef question) =>
        question.Outputs.Count > MaxOptions ? new ProviderErrored(ProviderReasons.TooManyOptions)
        : question.JevMaySettle || question.ExtraProperties is not { Count: > 0 } extra ? null
        : extra.ContainsKey(ResolutionCheckQuestion.Reasons) ? new ProviderUnavailable(ProviderReasons.CannotExplain)
        : new ProviderUnavailable(ProviderReasons.NeedsExtraProperties);

    private bool RedactionMergesCriteria(QuestionRef question) =>
        Criteria(question).Values.Distinct(StringComparer.Ordinal).Count()
        < question.Outputs.Select(option => question.Criteria?.GetValueOrDefault(option) ?? option).Distinct(StringComparer.Ordinal).Count();

    // The answer, with the sizes of the images that were sent when the call had any.
    private static async ValueTask<ProviderResult> Answer(HttpResponseMessage response, QuestionRef question, List<ImageAttachment> sent, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            return Rejected(question, response.StatusCode);
        }

        var answer = Read(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false), question);
        return answer is ProviderDecided decided && sent.Count > 0
            ? decided with { SentImages = [.. sent.Select(static image => new ImageSize(image.Width, image.Height))] }
            : answer;
    }

    // The images as they will be sent: fitted by the scaler, or as read when there is none and they fit. Null when one can't be sent.
    private List<ImageAttachment>? Fitted(IReadOnlyList<ImageAttachment> images)
    {
        List<ImageAttachment> fitted = [];
        foreach (var image in images)
        {
            var sendable = Scaler is { } scale ? scale.Fit(image, JevLimits.Default) : JevImageLimits.Fits(image) ? image : null;
            if (sendable is null)
            {
                return null;
            }

            fitted.Add(sendable);
        }

        return fitted;
    }

    // A non-success status is errored ('http-NNN'); a 413 on a call with images says the images were too large, for the CLIs to take.
    private static ProviderResult Rejected(QuestionRef question, HttpStatusCode status) =>
        question.Images.Count > 0 && status == HttpStatusCode.RequestEntityTooLarge
            ? new ProviderUnavailable(ProviderUnavailable.ImageTooLarge)
            : new ProviderErrored(ProviderReasons.Http((int)status));

    /// <inheritdoc />
    public void Dispose() => http.Dispose();

    // Jev is a third party: it gets what decision_details would store, the redacted input capped the same way, unless the
    // question sets a cap of its own (model-pick sends a whole pack).
    private JsonNode? CappedState(JsonNode? input, int cap) => JsonNode.Parse(InputCap.Write(redactor.Redact(input), cap, WireJson.Options));

    // The prompt carries the input's text too (ask-check's transcript tail, a rule-check hunk): redacted, then capped.
    private string CappedInstructions(string prompt, int cap, bool fences = false) =>
        fences ? UntrustedText.CappedPrompt(Redacted(prompt), cap) : UntrustedText.CappedMiddle(Redacted(prompt), cap);

    private string Redacted(string text) => redactor.Redact(JsonValue.Create(text))?.GetValue<string>() ?? "";

    // Each output with what it means, redacted: choose's criteria are the caller's text. The keys stay as they are, the answer is matched on them.
    private Dictionary<string, string> Criteria(QuestionRef question) => question.Outputs.ToDictionary(
        option => option,
        option => Redacted(question.Criteria?.GetValueOrDefault(option) ?? option),
        StringComparer.Ordinal);

    // State and instructions together fit the cap: the instructions take at most half of it, the state the rest less the
    // criteria and the JSON around them. Choose's instructions leave its facts out (they are in the state once).
    private HttpRequestMessage Request(QuestionRef question, JsonNode? input, int cap, string key)
    {
        var instructions = CappedInstructions(question.PromptWithoutInput ?? question.RedactedPrompt ?? question.Prompt, cap / 2, question.Fences);
        var criteriaChars = Criteria(question).Sum(static pair => pair.Key.Length + pair.Value.Length + 8);
        var stateCap = Math.Max(MinStateChars, cap - instructions.Length - criteriaChars - EnvelopeChars);
        return Request(question, CappedState(input, stateCap), instructions, key);
    }

    private HttpRequestMessage Request(QuestionRef question, JsonNode? input, string instructions, string key)
    {
        var images = question.Images;
        var references = images.Select((image, i) => Reference(i + 1, image)).ToList();
        if (images.Count > 0)
        {
            instructions += ImageSentence;
            input = JevImageReferences.Replace(input, images, references);
        }

        var body = new JevRequest(
            input,
            Model,
            new Dictionary<string, JevChoiceQuestion>(StringComparer.Ordinal) { [QuestionId] = new("choice", instructions, Criteria(question)) })
        {
            Assets = images.Count == 0 ? null : references.ToDictionary(reference => reference, reference => new JevAsset("image", reference), StringComparer.Ordinal),
        };
        var json = AwJson.Serialize(body, WireJson.Options);
        var request = new HttpRequestMessage(HttpMethod.Post, _target) { Content = images.Count == 0 ? JevMultipart.Json(json) : JevMultipart.Build(json, images, references) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (images.Count > 0)
        {
            request.Headers.Add(ImagesHeader, "true");
        }

        if (json.Length > ProvidersConfig.LongContextThresholdChars)
        {
            request.Headers.Add(LongContextHeader, "true");
        }

        return request;
    }

    // aw-image-<n>-<first 12 hex of the sha256>: unique per call, and never a string a real input holds.
    private static string Reference(int number, ImageAttachment image) =>
        string.Create(CultureInfo.InvariantCulture, $"aw-image-{number}-{image.Sha256[..12]}");

    private static ProviderResult Read(byte[] body, QuestionRef question)
    {
        var response = AwJson.Deserialize<JevResponse>(body, WireJson.Options);
        if (response.IsError || response.Value.Answers?.GetValueOrDefault(QuestionId) is not { Type: "choice", Choice: { } choice } answer)
        {
            return new ProviderErrored(ProviderReasons.UnparseableAnswer);
        }

        if (!question.Outputs.Contains(choice, StringComparer.Ordinal))
        {
            return new ProviderErrored(ProviderReasons.OutOfEnum);
        }

        // A question that asks for a confidence (choose) never takes a missing or out-of-range one as certain.
        double confidence;
        if (answer.Confidence is >= 0 and <= 1)
        {
            confidence = answer.Confidence.Value;
        }
        else if (question.AskConfidence)
        {
            return new ProviderErrored(ProviderReasons.UnparseableAnswer);
        }
        else
        {
            confidence = AgentAnswer.DefaultConfidence;
        }

        return new ProviderDecided(choice, confidence, ProviderReasons.Model) { Probabilities = answer.Probabilities };
    }
}
