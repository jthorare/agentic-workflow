using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>
/// Headless router for Siri App Intents and background quick actions. Enforces live server-side HighRisk == false checks, LockOn gating for
/// TellMate, board automation guards for AddBoardCard, and <see cref="Redaction.IRedactor"/> scrubbing across all spoken answers.
/// </summary>
public sealed partial class PhoneIntentDispatcher
{
    private readonly PhoneIntentRunner _runner;
    private readonly PhoneBook _book;
    private readonly BoardCache _boards;
    private readonly IntentSpokenFormatter _formatter;
    private readonly TimeProvider _clock;

    internal PhoneIntentDispatcher(
        PhoneIntentRunner runner,
        PhoneBook book,
        BoardCache boards,
        IntentSpokenFormatter formatter,
        TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(boards);
        ArgumentNullException.ThrowIfNull(formatter);
        ArgumentNullException.ThrowIfNull(clock);
        (_runner, _book, _boards, _formatter, _clock) = (runner, book, boards, formatter, clock);
    }

    /// <summary>Gets or sets a value indicating whether the user explicitly opted into unlocked headless TellMate writes while LockOn is enabled.</summary>
    public bool AllowUnlockedHeadlessMate { get; set; }

    /// <summary>Decodes a UTF-8 JSON payload, dispatches it, and encodes the response within the 64 KB C ABI boundary.</summary>
    /// <param name="utf8Payload">The raw UTF-8 JSON request payload.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The encoded UTF-8 JSON response bytes.</returns>
    public Task<byte[]> DispatchUtf8Async(ReadOnlyMemory<byte> utf8Payload, CancellationToken cancellationToken = default) =>
        IntentBridgeMarshaling.InvokeAsync(utf8Payload, DispatchAsync, cancellationToken);

    /// <summary>Routes one decoded <see cref="IntentRequest"/> to its handler.</summary>
    /// <param name="request">The decoded request.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The spoken and structured response.</returns>
    public Task<IntentResponse> DispatchAsync(IntentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Intent.Trim() switch
        {
            "OpenSindri" => Task.FromResult(HandleOpenSindri(request)),
            "StartAgent" => Task.FromResult(HandleStartAgent(request)),
            "TellMate" => HandleTellMateAsync(request, cancellationToken),
            "CheckNeedsYou" => HandleCheckNeedsYouAsync(request, cancellationToken),
            "AnswerNeedsYou" => HandleAnswerNeedsYouAsync(request, cancellationToken),
            "CheckReviews" => HandleCheckReviewsAsync(request, cancellationToken),
            "CheckBoardStatus" => HandleCheckBoardStatusAsync(request, cancellationToken),
            "AddBoardCard" => HandleAddBoardCardAsync(request, cancellationToken),
            _ => Task.FromResult(IntentResponse.Failure("INTENT-UNKNOWN", "That Sindri action isn't supported yet.")),
        };
    }

    private IntentResponse HandleOpenSindri(IntentRequest request)
    {
        var resolved = _runner.ResolveComputer(request.ComputerId);
        var tab = string.IsNullOrWhiteSpace(request.Tab) ? "boards" : request.Tab.Trim();
        if (resolved.IsError)
        {
            return IntentResponse.Foreground("open_app", "Opening Sindri.", tab, request.TargetId);
        }

        var (saved, multi) = resolved.Value;
        var mac = _formatter.Scrub(saved.Computer.Name);
        var spoken = IntentSpokenFormatter.TruncateText($"Opening Sindri{_formatter.WhereSuffix(mac, multi)}.");
        return IntentResponse.Foreground("open_app", spoken, tab, request.TargetId) with
        {
            ComputerId = saved.Computer.Id.Value,
            ComputerName = mac,
        };
    }

    private IntentResponse HandleStartAgent(IntentRequest request)
    {
        var resolved = _runner.ResolveComputer(request.ComputerId);
        if (resolved.IsError)
        {
            return IntentResponse.Failure(resolved.Error.Code, _formatter.Scrub(resolved.Error.Message));
        }

        var (saved, multi) = resolved.Value;
        var mac = _formatter.Scrub(saved.Computer.Name);
        var spoken = IntentSpokenFormatter.TruncateText($"Open Sindri to confirm starting an agent{_formatter.WhereSuffix(mac, multi)}.");
        return IntentResponse.Foreground("start_agent", spoken, "boards") with
        {
            ComputerId = saved.Computer.Id.Value,
            ComputerName = mac,
        };
    }

    private async Task<IntentResponse> HandleTellMateAsync(IntentRequest request, CancellationToken cancellationToken)
    {
        var text = request.Text?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return IntentResponse.Failure("INTENT-INVALID-REQUEST", "Tell me what to send to Mate.");
        }

        var resolved = _runner.ResolveComputer(request.ComputerId);
        if (resolved.IsError)
        {
            return IntentResponse.Failure(resolved.Error.Code, _formatter.Scrub(resolved.Error.Message));
        }

        var (saved, multi) = resolved.Value;
        var mac = _formatter.Scrub(saved.Computer.Name);
        var optedIn = AllowUnlockedHeadlessMate || request.AllowUnlockedMate == true;
        if (_book.Data.LockOn && !optedIn)
        {
            var prompt = IntentSpokenFormatter.TruncateText($"Unlock Sindri to send that to Mate{_formatter.WhereSuffix(mac, multi)}.");
            return IntentResponse.Foreground("lock_on", prompt, "mate") with { ComputerId = saved.Computer.Id.Value, ComputerName = mac };
        }

        var run = await _runner.ExecuteAsync(
            "TellMate",
            saved.Computer.Id.Value,
            isIdempotentRead: false,
            (ctx, ct) => SendMateMessageAsync(ctx, text, request.RequestId, ct),
            cancellationToken).ConfigureAwait(false);
        return run.IsSuccess ? run.Value : ErrorResponse(run.Error, saved.Computer.Id.Value, mac);
    }

    private async Task<Result<IntentResponse>> SendMateMessageAsync(IntentRunContext ctx, string text, string? requestId, CancellationToken ct)
    {
        var mac = _formatter.Scrub(ctx.Saved.Computer.Name);
        var chat = await ctx.Api.GetMateMessages(ctx.Address, after: null, conversation: null, ct).ConfigureAwait(false);
        if (chat.IsError)
        {
            return chat.Error;
        }

        if (string.IsNullOrWhiteSpace(chat.Value.Conversation))
        {
            var prompt = IntentSpokenFormatter.TruncateText($"Open Sindri to start Mate{_formatter.WhereSuffix(mac, ctx.MultipleComputers)} first.");
            return IntentResponse.Foreground("mate_stopped", prompt, "mate") with { ComputerId = ctx.Saved.Computer.Id.Value, ComputerName = mac };
        }

        var messageId = string.IsNullOrWhiteSpace(requestId)
            ? Guid.CreateVersion7(_clock.GetUtcNow()).ToString("D")
            : requestId.Trim();
        var sent = await ctx.Api.MessageMate(ctx.Address, new MateMessageBody(messageId, text, chat.Value.Conversation), ct).ConfigureAwait(false);
        if (sent.IsError)
        {
            return sent.Error;
        }

        var spoken = IntentSpokenFormatter.TruncateText($"Sent to Mate{_formatter.WhereSuffix(mac, ctx.MultipleComputers)}.");
        return new IntentResponse(Ok: true, spoken) { ComputerId = ctx.Saved.Computer.Id.Value, ComputerName = mac };
    }

    private async Task<IntentResponse> HandleCheckReviewsAsync(IntentRequest request, CancellationToken cancellationToken)
    {
        var run = await _runner.ExecuteAsync(
            "CheckReviews",
            request.ComputerId,
            isIdempotentRead: true,
            async (ctx, ct) =>
            {
                var reviews = await ctx.Api.Reviews(ctx.Address, ct).ConfigureAwait(false);
                return reviews.IsError
                    ? (Result<IntentResponse>)reviews.Error
                    : _formatter.FormatReviews(reviews.Value, ctx.Saved.Computer.Id.Value, ctx.Saved.Computer.Name, ctx.MultipleComputers);
            },
            cancellationToken).ConfigureAwait(false);
        return run.IsSuccess ? run.Value : ErrorResponse(run.Error);
    }

    private IntentResponse ErrorResponse(Error error, string? computerId = null, string? computerName = null) =>
        IntentResponse.Failure(error.Code, IntentSpokenFormatter.TruncateText(_formatter.Scrub(error.Message))) with
        {
            ComputerId = computerId,
            ComputerName = computerName,
        };
}
