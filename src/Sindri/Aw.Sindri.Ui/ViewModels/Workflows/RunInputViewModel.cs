using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The Run now form (issue 6397): a card picker when the workflow reads 'cardId', and one JSON field for the other names it reads.</summary>
internal sealed class RunInputViewModel : ObservableObject
{
    private const string CardName = "cardId";
    private static readonly JsonSerializerOptions _indented = new() { WriteIndented = true };

    // why: a key written twice would parse, and then throw at the first use of the object
    private static readonly JsonDocumentOptions _once = new() { AllowDuplicateProperties = false };
    private readonly string[] _others;

    public RunInputViewModel(string slug, int? revision, bool reopenRunPage, WorkflowPayloadReadsView reads, JsonElement spec)
    {
        (Slug, Revision, ReopenRunPage) = (slug, revision, reopenRunPage);
        var names = reads.Names ?? [];
        HasCardPicker = names.Contains(CardName, StringComparer.Ordinal);
        _others = [.. names.Where(static n => !string.Equals(n, CardName, StringComparison.Ordinal))];
        HasJson = _others.Length > 0 || reads.Whole;
        NoteText = reads.Whole ? Labels.WfRunInputWhole : string.Empty;
        Json = Start(spec);
    }

    // the form's words: the views bind them, the app's XAML reads no static
    public string HeadText { get; } = Labels.WfRunInputHead;

    public string CardCaption { get; } = Labels.WfRunInputCardCaption;

    public string CardPlaceholder { get; } = Labels.WfRunInputCardPlaceholder;

    public string JsonCaption { get; } = Labels.WfRunInputJsonCaption;

    public string CancelText { get; } = Labels.WfRunInputCancel;

    public string StartText { get; } = Labels.WfRunInputStart;

    public string Slug { get; }

    public int? Revision { get; }

    public bool ReopenRunPage { get; }

    public bool HasCardPicker { get; }

    public bool HasJson { get; }

    public string NoteText { get; }

    public bool HasNote => NoteText.Length > 0;

    public IReadOnlyList<RunCardChoice> Cards { get; private set => Set(ref field, value); } = [];

    /// <summary>Why no card can be picked yet; empty when there are cards.</summary>
    public string CardsText { get; private set { Set(ref field, value); OnChanged(nameof(HasCardsText)); } } = string.Empty;

    public bool HasCardsText => CardsText.Length > 0;

    public RunCardChoice? SelectedCard { get; set { Set(ref field, value); OnChanged(nameof(CanStart)); } }

    public string Json
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(MissingText));
            OnChanged(nameof(HasMissing));
            OnChanged(nameof(ErrorText));
            OnChanged(nameof(HasError));
            OnChanged(nameof(CanStart));
        }
    } = string.Empty;

    /// <summary>The names the field does not give a value yet.</summary>
    public string MissingText
    {
        get
        {
            if (!HasJson || Parsed() is not { } typed)
            {
                return string.Empty;
            }

            var empty = _others.Where(n => typed[n] is not { } value || (value is JsonValue text && text.TryGetValue<string>(out var said) && said.Length == 0)).ToList();
            return empty.Count == 0 ? string.Empty : Labels.WfRunInputMissing(string.Join(", ", empty));
        }
    }

    public bool HasMissing => MissingText.Length > 0;

    public string ErrorText => HasJson && Parsed() is null ? Labels.WfRunInputNotAnObject : string.Empty;

    public bool HasError => ErrorText.Length > 0;

    public bool CanStart => (!HasCardPicker || SelectedCard is not null) && !HasError;

    public void Offer(IReadOnlyList<RunCardChoice> cards, string why)
    {
        Cards = cards;
        CardsText = why;
    }

    /// <summary>What the run is started with: the typed object, with the picked card's id.</summary>
    public string Payload()
    {
        var payload = (HasJson ? Parsed() : null) ?? [];
        if (SelectedCard is { } card)
        {
            payload[CardName] = card.Id;
        }

        return payload.ToJsonString();
    }

    // why: a name some step reads further into ('trigger.payload.pr.number') holds an object, and an empty string there would be a wrong value
    private string Start(JsonElement spec)
    {
        var written = spec.ValueKind == JsonValueKind.Undefined ? string.Empty : spec.GetRawText();
        var start = new JsonObject();
        foreach (var name in _others)
        {
            start[name] = written.Contains("trigger.payload." + name + ".", StringComparison.Ordinal) ? null : JsonValue.Create(string.Empty);
        }

        return start.ToJsonString(_indented);
    }

    private JsonObject? Parsed()
    {
        try
        {
            return JsonNode.Parse(Json, documentOptions: _once) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
