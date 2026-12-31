using Aw.Sindri.Contracts.Memory;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Memory;

/// <summary>
/// One memory store: its name, description and fact count, and (open) the search, the write form and the forget actions. The page offers what the
/// memory MCP tools do and no more: search, write and three forms of forget (one fact, a tag, the expired). A store can't be deleted here and a fact can't be edited.
/// </summary>
internal sealed class MemoryStoreRowViewModel : ObservableObject
{
    private readonly ISindriApi _api;
    private readonly Func<Uri?> _url;
    private readonly TimeProvider _clock;
    private readonly BusyFlag _writing = new();
    private readonly BusyFlag _forgetting = new();
    private TargetDateReading _expiresRead = TargetDateReader.Empty;

    /// <summary>The row over a served store.</summary>
    /// <param name="store">The store.</param>
    /// <param name="api">The API.</param>
    /// <param name="url">The API's base URL, or null while it isn't known.</param>
    /// <param name="clock">The clock expiry is read against.</param>
    internal MemoryStoreRowViewModel(MemoryView store, ISindriApi api, Func<Uri?> url, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(store);
        (_api, _url, _clock, Name, FactCount) = (api, url, clock, store.Name, store.Facts);
        Description = store.Description ?? string.Empty;
        _writing.PropertyChanged += (_, _) => OnChanged(nameof(CanWrite));
        _forgetting.PropertyChanged += (_, _) => OnChanged(nameof(CanForget));
        Search = new MemorySearchViewModel(api, url, store.Name, clock, ForgetFact, ForgetTag, _forgetting);
    }

    /// <summary>The store's name.</summary>
    public string Name { get; }

    /// <summary>What the store is for; empty when it has no description.</summary>
    public string Description { get; private set; }

    /// <summary>True when the store has a description.</summary>
    public bool HasDescription => Description.Length > 0;

    /// <summary>How many facts the store holds.</summary>
    internal int FactCount { get; private set; }

    /// <summary>"3 facts".</summary>
    public string FactsText => Labels.Facts(FactCount);

    /// <summary>The row's accessible name.</summary>
    public string RowName => Name + ", " + FactsText;

    /// <summary>True while the store is open.</summary>
    public bool IsOpen { get; set { Set(ref field, value); OnChanged(nameof(ToggleText)); } }

    /// <summary>"Open" or "Close".</summary>
    public string ToggleText => IsOpen ? Labels.MemoryClose : Labels.MemoryOpen;

    /// <summary>The toggle's accessible name: it says which store.</summary>
    public string ToggleName => ToggleText + " " + Name;

    /// <summary>The store's search.</summary>
    public MemorySearchViewModel Search { get; }

    /// <summary>Updates the served fields of a store already listed.</summary>
    /// <param name="store">The store as served.</param>
    internal void Update(MemoryView store)
    {
        ArgumentNullException.ThrowIfNull(store);
        Description = store.Description ?? string.Empty;
        FactCount = store.Facts;
        OnChanged(nameof(Description));
        OnChanged(nameof(HasDescription));
        OnChanged(nameof(FactsText));
        OnChanged(nameof(RowName));
    }

    // ---- write a fact (memory_write) ----

    /// <summary>The fact being written.</summary>
    public string WriteText { get; set => Set(ref field, value ?? string.Empty); } = string.Empty;

    /// <summary>The tags being written, separated by commas.</summary>
    public string WriteTags { get; set => Set(ref field, value ?? string.Empty); } = string.Empty;

    /// <summary>The expiry being written, as a date word or yyyy-MM-dd; empty for none.</summary>
    public string WriteExpires { get; set { Set(ref field, value ?? string.Empty); ReadExpires(); } } = string.Empty;

    /// <summary>The date read from <see cref="WriteExpires"/> ("Sat 5 Dec 2026"), or empty.</summary>
    public string WriteExpiresPreview { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Why <see cref="WriteExpires"/> couldn't be read, or empty.</summary>
    public string WriteExpiresError { get; private set { Set(ref field, value); OnChanged(nameof(WriteExpiresInvalid)); OnChanged(nameof(CanWrite)); } } = string.Empty;

    /// <summary>True when <see cref="WriteExpires"/> holds text that doesn't read as a date.</summary>
    public bool WriteExpiresInvalid => WriteExpiresError.Length > 0;

    /// <summary>False while a write is in flight or the expiry box can't be read.</summary>
    public bool CanWrite => _writing.IsFree && WriteExpiresError.Length == 0;

    /// <summary>False while any forget of this store is in flight.</summary>
    public bool CanForget => _forgetting.IsFree;

    /// <summary>What the last write said: "Added." or "Refreshed: …"; or its error.</summary>
    public string WriteResult { get; private set { Set(ref field, value); OnChanged(nameof(HasWriteResult)); } } = string.Empty;

    /// <summary>True when there is something to say about the last write.</summary>
    public bool HasWriteResult => WriteResult.Length > 0;

    /// <summary>The write form's words.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string WriteHeading => Labels.MemoryWriteHeading;

    /// <summary>The fact field's accessible name.</summary>
    public string FactFieldName => Labels.MemoryFactField;

    /// <summary>The tags field's accessible name.</summary>
    public string TagsFieldName => Labels.MemoryTagsField;

    /// <summary>The expiry field's accessible name.</summary>
    public string ExpiresFieldName => Labels.MemoryExpiresField;

    /// <summary>The write action's words.</summary>
    public string WriteActionText => Labels.MemoryWrite;

    /// <summary>The forget-expired action's words.</summary>
    public string ForgetExpiredText => Labels.MemoryForgetExpired;
#pragma warning restore CA1822, MA0041

    /// <summary>Writes the fact in the form. The form clears only after the API answers.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal async Task Write(CancellationToken cancellationToken)
    {
        var text = WriteText.Trim();
        if (text.Length == 0)
        {
            WriteResult = Labels.MemoryFactNeeded;
            return;
        }

        if (WriteExpiresError.Length > 0)
        {
            WriteResult = WriteExpiresError;
            return;
        }

        DateTimeOffset? expires = _expiresRead.Date is { } day ? DayStart(day) : null;
        if (expires is { } at && at <= _clock.GetUtcNow())
        {
            WriteResult = Labels.MemoryExpiresPast;
            return;
        }

        if (_url() is not { } url)
        {
            WriteResult = Labels.MemoryWriteFailed(SindriUiErrors.Unreachable.With("Sindri isn't reachable yet"));
            return;
        }

        if (!_writing.TryEnter())
        {
            return;   // a write is already on its way
        }

        try
        {
            await Send(url, text, expires, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _writing.Exit();
        }
    }

    private async Task Send(Uri url, string text, DateTimeOffset? expires, CancellationToken cancellationToken)
    {
        var tags = WriteTags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var answer = await _api.WriteMemoryFact(url, Name, new WriteMemoryFactBody(text, tags, expires, Provenance: null), cancellationToken).ConfigureAwait(true);
        if (!answer.IsSuccess)
        {
            WriteResult = Labels.MemoryWriteFailed(answer.Error);   // the form keeps what was typed
            return;
        }

        var refreshed = string.Equals(answer.Value.Action, "refreshed", StringComparison.Ordinal);
        WriteResult = refreshed ? Labels.MemoryFactRefreshed : Labels.MemoryFactAdded;
        if (!refreshed)
        {
            SetFactCount(FactCount + 1);
        }

        (WriteText, WriteTags, WriteExpires) = (string.Empty, string.Empty, string.Empty);
    }

    private void ReadExpires()
    {
        _expiresRead = TargetDateReader.Read(WriteExpires, DateOnly.FromDateTime(_clock.GetLocalNow().DateTime));
        if (_expiresRead.Date is { } day && DayStart(day) <= _clock.GetUtcNow())
        {
            (WriteExpiresPreview, WriteExpiresError) = (string.Empty, Labels.MemoryExpiresPast);
            return;
        }

        (WriteExpiresPreview, WriteExpiresError) = (_expiresRead.Preview, _expiresRead.Error);
    }

    // The later of UTC's and the person's midnight: a fact's expiry is shown as its UTC date, which stays the day typed, and "tomorrow" is never already past.
    private DateTimeOffset DayStart(DateOnly day)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue);
        var offset = _clock.LocalTimeZone.GetUtcOffset(midnight);
        return new DateTimeOffset(midnight, offset < TimeSpan.Zero ? offset : TimeSpan.Zero);
    }

    // ---- forget (memory_forget): one fact, every fact with a tag, every expired fact ----

    /// <summary>What the last forget said ("Forgot 2 facts.", "Nothing was forgotten.") or its error; the rows stay on an error.</summary>
    public string ForgetResult { get; private set { Set(ref field, value); OnChanged(nameof(HasForgetResult)); } } = string.Empty;

    /// <summary>True when there is something to say about the last forget.</summary>
    public bool HasForgetResult => ForgetResult.Length > 0;

    /// <summary>Forgets one fact.</summary>
    /// <param name="factId">The fact's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal Task ForgetFact(string factId, CancellationToken cancellationToken) =>
        Forget(new MemoryForget(Name, FactId: factId), r => string.Equals(r.Key, factId, StringComparison.Ordinal), cancellationToken);

    /// <summary>Forgets every fact carrying a tag.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal Task ForgetTag(string tag, CancellationToken cancellationToken) =>
        Forget(new MemoryForget(Name, Tag: tag), r => r.Fact.Tags.Contains(tag, StringComparer.Ordinal), cancellationToken);

    /// <summary>Forgets every expired fact.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal Task ForgetExpired(CancellationToken cancellationToken) =>
        Forget(new MemoryForget(Name, Expired: true), Search.IsExpired, cancellationToken);

    // The rows go away only after the API answers with Deleted >= 1; a failure or a zero keeps them and says so.
    private async Task Forget(MemoryForget forget, Func<MemoryFactRowViewModel, bool> rows, CancellationToken cancellationToken)
    {
        if (_url() is not { } url)
        {
            ForgetResult = Labels.MemoryForgetFailed(SindriUiErrors.Unreachable.With("Sindri isn't reachable yet"));
            return;
        }

        if (!_forgetting.TryEnter())
        {
            return;   // a forget is already on its way
        }

        try
        {
            await Send(url, forget, rows, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _forgetting.Exit();
        }
    }

    private async Task Send(Uri url, MemoryForget forget, Func<MemoryFactRowViewModel, bool> rows, CancellationToken cancellationToken)
    {
        var answer = await _api.ForgetMemoryFacts(url, forget, cancellationToken).ConfigureAwait(true);
        if (!answer.IsSuccess)
        {
            ForgetResult = Labels.MemoryForgetFailed(answer.Error);
            return;
        }

        var deleted = answer.Value.Deleted;
        if (deleted < 1)
        {
            ForgetResult = Labels.MemoryForgotNothing;
            return;
        }

        Search.Remove(rows);
        SetFactCount(Math.Max(0, FactCount - deleted));
        ForgetResult = Labels.MemoryForgot(deleted);
    }

    private void SetFactCount(int count)
    {
        FactCount = count;
        OnChanged(nameof(FactsText));
        OnChanged(nameof(RowName));
    }
}
