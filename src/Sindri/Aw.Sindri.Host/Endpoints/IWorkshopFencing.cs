namespace Aw.Sindri.Host.Endpoints;

/// <summary>Port: a workshop run as an agent session reads it. What the app printed is other people's text.</summary>
internal interface IWorkshopFencing
{
    /// <summary>The answer with the app's lines inside the untrusted fence.</summary>
    /// <param name="answer">The run or the runs.</param>
    /// <typeparam name="T">The answer's type.</typeparam>
    /// <returns>The JSON answer.</returns>
    public IResult Fenced<T>(T answer);
}
