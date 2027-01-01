using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>The sheet over the Mate tab: its model, the standing instructions, a restart, and the questions that wait for it.</summary>
internal sealed class MateOrchestratorViewModel : ObservableObject
{
    private const string Claude = "claude-";

    private readonly PhoneMateViewModel _mate;

    /// <summary>The sheet of one Mate.</summary>
    /// <param name="ports">Its computer.</param>
    /// <param name="mate">The Mate.</param>
    /// <param name="asks">The questions that wait for it.</param>
    internal MateOrchestratorViewModel(MatePorts ports, PhoneMateViewModel mate, MateAsksViewModel asks)
    {
        (_mate, Asks) = (mate, asks);
        Picker = new MateModelPickerViewModel(ports, mate, Hide);
        Instructions = new StandingInstructionsViewModel(ports);
        Open = new PhoneCommand(() => Show(MatePage.Menu));
        OpenModel = new PhoneCommand(() => Show(MatePage.Model));
        OpenInstructions = new PhoneCommand(() => Show(MatePage.Instructions));
        OpenAsks = new PhoneCommand(() => Show(MatePage.Asks));
        Back = new PhoneCommand(() => _ = Leave(MatePage.Menu));
        KeepEditing = new PhoneCommand(() => Wanted = null);
        Discard = new PhoneCommand(ThrowAway);
        HideNote = new PhoneCommand(mate.HideNote);
        Restart = new PhoneCommand(() =>
        {
            Hide();
            mate.Act.Execute(parameter: null);
        });
        Fresh = new PhoneCommand(() =>
        {
            Hide();
            mate.AskFresh();
        });
    }

    /// <summary>Gets the model picker.</summary>
    public MateModelPickerViewModel Picker { get; }

    /// <summary>Gets the standing instructions.</summary>
    public StandingInstructionsViewModel Instructions { get; }

    /// <summary>Gets the questions that wait for the Mate.</summary>
    public MateAsksViewModel Asks { get; }

    /// <summary>Gets what the sheet shows.</summary>
    public MatePage Page { get; private set => Set(ref field, value); }

    /// <summary>Gets the sheet's title.</summary>
    public string Title => Page switch
    {
        MatePage.Model => "Model",
        MatePage.Instructions => "Instructions",
        MatePage.Asks => "Questions",
        MatePage.None or MatePage.Menu or _ => "Orchestrator",
    };

    /// <summary>Gets the words of the button that opens the sheet: what runs as the Mate, as short as it goes.</summary>
    public string Label => Short(_mate.Model) ?? (_mate.Provider is { } provider ? MateAgentWords.Name(provider) : "Orchestrator");

    /// <summary>Gets what a screen reader calls that button. The words on it come first, so that Voice Control finds them.</summary>
    public string Name => $"{Label}, Mate orchestrator";

    /// <summary>Gets what runs as the Mate, in full.</summary>
    public string Summary => _mate switch
    {
        { Provider: { } provider, Model: { } model } => $"{MateAgentWords.Name(provider)} · {model}",
        { Provider: { } provider } => $"{MateAgentWords.Name(provider)} · default model",
        { IsRunning: true } => "Not named by this computer",
        _ => "Not running",
    };

    /// <summary>Gets what Sindri says about the running Mate, or null.</summary>
    public string? Note => _mate.Note;

    /// <summary>Gets the restart's words; a Mate that is stopped is started.</summary>
    public string RestartLabel => _mate.IsKnownStopped ? "Start" : "Restart";

    /// <summary>Gets a value indicating whether the question "throw it away?" shows.</summary>
    public bool IsLeaving => Wanted is not null;

    /// <summary>Gets what opens the sheet.</summary>
    public PhoneCommand Open { get; }

    /// <summary>Gets what opens the model picker.</summary>
    public PhoneCommand OpenModel { get; }

    /// <summary>Gets what opens the standing instructions.</summary>
    public PhoneCommand OpenInstructions { get; }

    /// <summary>Gets what opens the questions.</summary>
    public PhoneCommand OpenAsks { get; }

    /// <summary>Gets what goes back to the sheet's list.</summary>
    public PhoneCommand Back { get; }

    /// <summary>Gets the no to "throw it away?".</summary>
    public PhoneCommand KeepEditing { get; }

    /// <summary>Gets the yes to it.</summary>
    public PhoneCommand Discard { get; }

    /// <summary>Gets what puts the note away.</summary>
    public PhoneCommand HideNote { get; }

    /// <summary>Gets what closes the sheet and asks for a restart.</summary>
    public PhoneCommand Restart { get; }

    /// <summary>Gets what closes the sheet and asks for a new conversation.</summary>
    public PhoneCommand Fresh { get; }

    // where a discard leads
    private MatePage? Wanted
    {
        get;
        set
        {
            field = value;
            OnChanged(nameof(IsLeaving));
        }
    }

    /// <summary>Goes to another page of the sheet, or closes it. Instructions that aren't saved are asked about first.</summary>
    /// <param name="to">Where to.</param>
    /// <returns>False while that question is up.</returns>
    internal bool Leave(MatePage to)
    {
        if (Page == MatePage.Instructions && Instructions.IsDirty)
        {
            Wanted = to;
            return false;
        }

        Show(to);
        return true;
    }

    /// <summary>Closes the sheet. What is typed in it stays for the next time.</summary>
    internal void Hide() => Show(MatePage.None);

    /// <summary>The Mate started, stopped or answered.</summary>
    internal void MateChanged()
    {
        Picker.MateChanged();
        foreach (var name in (string[])[nameof(Label), nameof(Name), nameof(Summary), nameof(Note), nameof(RestartLabel)])
        {
            OnChanged(name);
        }
    }

    // why: the button shares a row with the computer's name, and every Claude model starts with the same word
    private static string? Short(string? model) =>
        model?.StartsWith(Claude, StringComparison.Ordinal) == true && model.Length > Claude.Length ? model[Claude.Length..] : model;

    private void Show(MatePage page)
    {
        Wanted = null;
        if (page == MatePage.Model)
        {
            Picker.Forget();
            Picker.Reload.Execute(parameter: null);
        }
        else if (page == MatePage.Instructions)
        {
            Instructions.Reload.Execute(parameter: null);
        }
        else if (Page == MatePage.Asks)
        {
            Asks.Forget();
        }

        Page = page;
    }

    private void ThrowAway()
    {
        if (Wanted is { } wanted)
        {
            Instructions.Discard();
            Show(wanted);
        }
    }
}
