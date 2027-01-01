using System.Runtime.CompilerServices;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Projects;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>The Projects tab in each state, with made-up projects and issues.</summary>
internal static class ProjectFixtures
{
    private static readonly Computer _studio = new(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev");

#pragma warning disable CA2255 // why: the fixtures of a feature add themselves, so that no two features edit one list
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Register() => PhoneFixtures.Register([.. Projects(), .. Sheets(), .. Triage()]);

    private static Screen[] Projects() =>
    [
        new("P1-projects-needs-me", static () => Home(static _ => { })),
        new("P2-projects-all-folds", static () => Home(static tab =>
        {
            tab.Turn(ProjectView.All);
            tab.ToggleOptions.Execute(parameter: null);
            foreach (var fold in tab.Lines.OfType<ProjectHeading>().Where(static h => h.IsFold).ToList())
            {
                fold.Toggle?.Execute(parameter: null);
            }
        })),
        new("P6-projects-empty", static () => Home(static _ => { }, ProjectAnswers.State.Empty)),
        new("P6b-projects-no-match", static () => Home(static tab =>
        {
            tab.Turn(ProjectView.All);
            tab.Search = "payroll";
        })),
        new("P6c-projects-older-sindri", static () => Home(static _ => { }, ProjectAnswers.State.Older)),
    ];

    private static Screen[] Sheets() =>
    [
        new("P3-project-sheet-detail", static () => Home(static tab => tab.Panes.Pick("linear:project/1"))),
        new("P3b-project-notes-conflict", static () => Home(static tab => Conflict(tab))),
        new("P3c-project-remove", static () => Home(static tab =>
        {
            tab.Turn(ProjectView.All);
            tab.Panes.Pick("prj_2");
            Picked(tab).AskRemove.Execute(parameter: null);
        })),
        new("P4-project-add-linear", static () => Home(static tab => tab.OpenAdd.Execute(parameter: null))),
        new("P4b-project-add-by-hand", static () => Home(static tab =>
        {
            tab.OpenAdd.Execute(parameter: null);
            tab.Add?.Ways[1].Open.Execute(parameter: null);
            tab.Add?.Name = "Warehouse move";
            _ = tab.CloseAdd();
        })),
    ];

    private static Screen[] Triage() =>
    [
        new("P5-projects-triage", static () => Home(static tab => tab.Turn(ProjectView.Triage))),
        new("P5b-projects-triage-decline", static () => Home(static tab =>
        {
            tab.Turn(ProjectView.Triage);
            tab.Triage.Rows[0].AskDecline.Execute(parameter: null);
        })),
        new("P5c-projects-triage-no-linear", static () => Home(static tab => tab.Turn(ProjectView.Triage), ProjectAnswers.State.Empty)),
    ];

    private static PhoneProjectSheetViewModel Picked(ProjectsViewModel tab) => (PhoneProjectSheetViewModel)tab.Panes.Beside.Append(tab.Panes.Picked).First()!;   // why: each fixture picks a project first

    private static void Conflict(ProjectsViewModel tab)
    {
        tab.Panes.Pick("linear:project/1");
        var sheet = Picked(tab);
        sheet.EditNotes.Execute(parameter: null);
        sheet.Draft = "Ship the retry first. Ask Kim about the bucket limits on Friday.";
        sheet.SaveNotes.Execute(parameter: null);
    }

    private static HomeViewModel Home(Action<ProjectsViewModel> then, ProjectAnswers.State state = ProjectAnswers.State.Full)
    {
#pragma warning disable CA2000 // why: a fixture lives as long as the screen that shows it
        var api = new SindriApiClient(new HttpClient(new ProjectAnswers(state)), new NoToken(), TimeProvider.System);
#pragma warning restore CA2000
        var context = new PhoneTabContext(_studio, api, static () => new Uri("http://127.0.0.1:7415"), new YesOwner(), null!, new StillClock(), static _ => { });   // why: a fixture reads no secret
        var tab = new ProjectsViewModel(context);
        var home = new HomeViewModel(_studio, static () => Task.CompletedTask, static () => { }, _ => [.. PhoneTabs.All.Select(k => k.Page(context, k.Id == PhoneTabId.Projects ? tab : new PendingTab()))]);
        tab.Reload.Execute(parameter: null);
        home.Tab = "Projects";
        home.Follow(LinkState.Connected(7415));
        then(tab);
        return home;
    }

    private sealed class NoToken : IHumanTokenSource
    {
        public string Location => "nowhere";

        public ValueTask<string?> Read(CancellationToken cancellationToken) => new("made-up");
    }
}
