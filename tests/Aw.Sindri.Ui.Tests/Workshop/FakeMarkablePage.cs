using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>A page without a browser engine: it answers what a test gives it.</summary>
internal sealed class FakeMarkablePage : IMarkablePage
{
    internal List<string> Asked { get; } = [];

    /// <summary>The same questions with the whole script.</summary>
    internal List<string> Scripts { get; } = [];

    internal Func<Task<string?>> Answer { get; set; } = static () => Task.FromResult<string?>(PartAnswers.PayButton);

    internal PagePicture? Shows { get; set; }

    /// <summary>When set, how the picture comes instead of <see cref="Shows"/>.</summary>
    internal Func<Task<PagePicture?>>? Takes { get; set; }

    public Task<string?> Run(string script, CancellationToken cancellationToken)
    {
        Scripts.Add(script);
        Asked.Add(script[script.LastIndexOf('(')..]);
        return Answer();
    }

    /// <summary>Where the marked part stood for each picture.</summary>
    internal List<PartBox> Framed { get; } = [];

    public Task<PagePicture?> Picture(PartBox marked, CancellationToken cancellationToken)
    {
        Framed.Add(marked);
        return Takes?.Invoke() ?? Task.FromResult(Shows);
    }
}
