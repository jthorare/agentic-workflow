using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>A page without a browser engine: it answers what a test gives it.</summary>
internal sealed class FakeMarkablePage : IMarkablePage
{
    internal List<string> Asked { get; } = [];

    internal Func<Task<string?>> Answer { get; set; } = static () => Task.FromResult<string?>(PartAnswers.PayButton);

    internal PagePicture? Shows { get; set; }

    /// <summary>When set, how the picture comes instead of <see cref="Shows"/>.</summary>
    internal Func<Task<PagePicture?>>? Takes { get; set; }

    public Task<string?> Run(string script, CancellationToken cancellationToken)
    {
        Asked.Add(script[script.LastIndexOf('(')..]);
        return Answer();
    }

    public Task<PagePicture?> Picture(CancellationToken cancellationToken) => Takes?.Invoke() ?? Task.FromResult(Shows);
}
