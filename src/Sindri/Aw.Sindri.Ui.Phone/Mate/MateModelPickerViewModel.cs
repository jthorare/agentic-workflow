using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>Picks the agent and model that go on as the Mate. The switch is sent once, after the owner confirms it.</summary>
internal sealed class MateModelPickerViewModel : ObservableObject
{
    private readonly MatePorts _ports;
    private readonly PhoneMateViewModel _mate;
    private readonly Action _done;
    private IReadOnlyList<AgentChoiceView> _agents = [];
    private (string Agent, string? Model)? _picked;

    /// <summary>A picker.</summary>
    /// <param name="ports">The computer.</param>
    /// <param name="mate">The Mate that is switched.</param>
    /// <param name="done">Closes the sheet; the page then shows how the switch goes.</param>
    internal MateModelPickerViewModel(MatePorts ports, PhoneMateViewModel mate, Action done)
    {
        (_ports, _mate, _done) = (ports, mate, done);
        Reload = new PhoneCommand(Read);
        Switch = new PhoneCommand(Send);
    }

    /// <summary>Gets what reads the list again.</summary>
    public PhoneCommand Reload { get; }

    /// <summary>Gets what confirms and sends the switch.</summary>
    public PhoneCommand Switch { get; }

    /// <summary>Gets the agents.</summary>
    public IReadOnlyList<MateModelGroup> Groups { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets a value indicating whether the first read is on its way.</summary>
    public bool IsLoading { get; private set => Set(ref field, value); }

    /// <summary>Gets why there is no list, or null.</summary>
    public string? Problem { get; private set => Set(ref field, value); }

    /// <summary>Gets what became of the last tap, or null.</summary>
    public string? Status { get; private set => Set(ref field, value); }

    /// <summary>Gets the line about the owner's check.</summary>
    public string Check => _ports.Gate.Guidance ?? $"{_ports.Gate.Label} to switch.";

    /// <summary>Gets a value indicating whether the picked model can be switched to.</summary>
    public bool CanSwitch => _picked is { } picked && !IsNow(picked.Agent, picked.Model) && _mate.CanChange && _ports.Gate.Guidance is null;

    /// <summary>Forgets a pick that was not sent.</summary>
    internal void Forget()
    {
        (_picked, Status) = (null, null);
        Draw();
    }

    /// <summary>The Mate started, stopped or answered, so whether it can be switched may have changed.</summary>
    internal void MateChanged() => OnChanged(nameof(CanSwitch));

    private static string Words((string Agent, string? Model) picked) =>
        MateAgentWords.Name(picked.Agent) + (picked.Model is { } model ? " · " + model : string.Empty);

    private async Task Read()
    {
        IsLoading = _agents.Count == 0;
        Problem = null;
        var read = await _ports.Choices(CancellationToken.None).ConfigureAwait(true);
        IsLoading = false;
        if (read.IsError)
        {
            Problem = _ports.Mismatch(read.Error, "the model picker")
                ?? $"Couldn't read the models: {UntrustedText.Line(read.Error.Message)}";
            return;
        }

        _agents = read.Value.Agents ?? [];
        Problem = _agents.Count == 0 ? $"No models configured on {_ports.Computer}." : null;
        Draw();
    }

    private async Task Send()
    {
        if (!CanSwitch || _picked is not { } picked)
        {
            return;
        }

        // why: what the owner confirms is what is sent, also when the list changes meanwhile
        var body = new SwitchMateBody(picked.Agent, picked.Model);
        Status = null;
        var target = new WriteTarget("Mate", ShortSha: null, "Switch to " + Words(picked));
        if (await _ports.Gate.Confirm(target, CancellationToken.None).ConfigureAwait(true) is null)
        {
            Status = "Not confirmed. The Mate stays as it is.";
            return;
        }

        if (!_mate.CanChange)
        {
            Status = "The Mate is starting. Try again in a moment.";
            return;
        }

        _done();
        _ = await _mate.Switch(body).ConfigureAwait(true);
    }

    private bool IsNow(string agent, string? model) =>
        string.Equals(agent, _mate.Provider, StringComparison.Ordinal) && string.Equals(model, _mate.Model, StringComparison.Ordinal);

    private void Pick(string agent, string? model)
    {
        (_picked, Status) = ((agent, model), null);
        Draw();
    }

    private void Draw()
    {
        Groups = [.. _agents.Select(Group)];
        OnChanged(nameof(CanSwitch));
        OnChanged(nameof(Check));
    }

    private MateModelGroup Group(AgentChoiceView agent)
    {
        var name = VisibleText.Clean(agent.Name) is { Length: > 0 } said ? said : MateAgentWords.Name(agent.Id);
        if (!agent.CanStart)
        {
            return new MateModelGroup(name, VisibleText.Clean(agent.Why) is { Length: > 0 } why ? why : $"Can't start on {_ports.Computer}.", []);
        }

        var models = (agent.Models ?? []).Select(m => Choice(agent.Id, m.Id, VisibleText.Clean(m.Name) is { Length: > 0 } words ? words : m.Id));
        var missing = VisibleText.Clean(agent.ModelsProblem) is { Length: > 0 } problem ? problem : null;
        return new MateModelGroup(name, missing, [Choice(agent.Id, model: null, "Default model"), .. models]);
    }

    private PhoneChoice Choice(string agent, string? model, string words)
    {
        var now = IsNow(agent, model);
        var on = _picked is { } picked
            ? string.Equals(picked.Agent, agent, StringComparison.Ordinal) && string.Equals(picked.Model, model, StringComparison.Ordinal)
            : now;
        return new PhoneChoice(now ? words + " (running now)" : words, on, new PhoneCommand(() => Pick(agent, model)));
    }
}
