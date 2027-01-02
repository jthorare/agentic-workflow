namespace Aw.Sindri.Ui.Phone.Http;

/// <summary>The body of PUT /app/push. It names one phone, so it is never written out.</summary>
internal sealed record PushAddressAsk(string Token, string Environment, PushCategoriesWire Categories)
{
    /// <summary>The token stays out of the text.</summary>
    /// <returns>The name of the record.</returns>
    public override string ToString() => nameof(PushAddressAsk);
}
