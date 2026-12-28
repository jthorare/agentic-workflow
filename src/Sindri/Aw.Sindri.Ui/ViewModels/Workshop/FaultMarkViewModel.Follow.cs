namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>
/// Marking by the keyboard, and a page that changes while a person marks (<see cref="FaultMarkViewModel"/>, continued).
/// A page can show another view without loading, and the engine says nothing of it. So once a second the page is asked again: another view ends the marking, and a part that moved takes its outline along.
/// </summary>
internal sealed partial class FaultMarkViewModel
{
    private static readonly TimeSpan _every = TimeSpan.FromSeconds(1);

    private string? _shown;   // the question whose answer has the outline
    private int? _number;
    private MarkedPart? _near;   // the part the line names
    private int? _view;
    private int _followed;

    /// <summary>The part the keyboard is at, in a few words, or empty.</summary>
    public string Near
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasNear));
        }
    } = string.Empty;

    /// <summary>True when the keyboard is at a part.</summary>
    public bool HasNear => Near.Length > 0;

    /// <summary>Goes to the next part in view, or to the one before.</summary>
    /// <param name="back">Whether to go back.</param>
    /// <param name="cancellationToken">Cancels the question.</param>
    /// <returns>When the page answered.</returns>
    internal async Task Step(bool back, CancellationToken cancellationToken)
    {
        if (!IsMarking || HasPart)
        {
            return;
        }

        var number = _number is { } at ? at + (back ? -1 : 1) : back ? -1 : 0;
        (_number, _next) = (number, null);
        var (round, script) = (_round, PagePartScript.Number(number));
        var part = await Ask(script, cancellationToken).ConfigureAwait(true);
        if (round == _round && _number == number)
        {
            _shown = script;
            Stand(part);
        }
    }

    /// <summary>Marks the part the keyboard is at. When the page has put another part there, that one is named and nothing is marked.</summary>
    /// <param name="cancellationToken">Cancels the question.</param>
    /// <returns>True when a part is marked.</returns>
    internal Task<bool> Take(CancellationToken cancellationToken) =>
        _number is { } number && !HasPart ? Mark(PagePartScript.Number(number), point: null, cancellationToken) : Task.FromResult(false);

    private void Forget() => (_next, _number, _near, _shown, _view, Near) = (null, null, null, null, null, string.Empty);

    // the outline and the line in the form are always about one part
    private void Stand(MarkedPart? part) => (_near, Outline, Near) = (part, part?.Box, part is null ? Labels.FaultNoneInView : FaultText.Short(part));

    // why: Enter must not take a part that the person hasn't read the name of, so another one is only shown
    private bool IsOther(MarkedPart? part, string script, int round)
    {
        if (part is null || round != _round || _near?.IsSame(part) == true)
        {
            return false;
        }

        if (_number is { } number && string.Equals(script, PagePartScript.Number(number), StringComparison.Ordinal))
        {
            _shown = script;
            Stand(part);
        }

        return true;
    }

    private async Task Follow(CancellationToken cancellationToken)
    {
        var mine = ++_followed;
        while (IsMarking && mine == _followed)
        {
            var (round, shown) = (_round, _shown);
            // why: a page that is busy now is no reason to take the form away from a person who writes
            var answer = MarkedPart.Read(await Within(ct => Run(shown ?? PagePartScript.At(0.5, 0.5), ct), static () => { }, cancellationToken).ConfigureAwait(true));
            if (answer is not null && IsMarking && mine == _followed && round == _round && !IsSending && string.Equals(shown, _shown, StringComparison.Ordinal))
            {
                See(answer, shown is not null);
            }

            await Task.Delay(_every, clock, cancellationToken).ConfigureAwait(true);
        }
    }

    private void See(MarkedPart answer, bool isOutlined)
    {
        _view ??= answer.View;
        if (_view != answer.View)
        {
            End(Labels.FaultPageWent);
        }
        else if (isOutlined && _number is not null)
        {
            Stand(answer);
        }
        else if (isOutlined)
        {
            // why: an outline round something else would say that this is the marked part
            Outline = Part is { } part && !part.IsSame(answer) ? null : answer.Box;
        }
    }
}
