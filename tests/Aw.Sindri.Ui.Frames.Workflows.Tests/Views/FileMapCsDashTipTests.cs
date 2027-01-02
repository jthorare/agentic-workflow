using System.Net;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>Files view, graph off, a folder with A.cs and Empty.cs: hovering Empty.cs's dash says the index has no functions or types for it (#4438, #4586).</summary>
[Lane(TestLane.Integration)]
public sealed class FileMapCsDashTipTests : FrameHost
{
    private static readonly string[] _names = ["A.cs", "Empty.cs"];

    [Fact]
    public Task An_empty_cs_files_dash_says_it_has_no_functions_on_hover() => OnUi(async () =>
    {
        Server.FileMapAnswer = Folder();
        var (window, shell) = await Connected(width: 1440, height: 900);
        shell.GoTo(PageId.Context);
        Settle(window);
        await shell.Context.FileMap.Load("src/tabs/", Token);
        shell.Context.ChooseView(files: true);
        await Until(window, () => Visible(window, "FileRows"), "the file rows never drew: " + shell.Context.FileMap.Problem);
        Settle(window);

        var cell = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), static t => string.Equals(t.Name, "FileSymbols", StringComparison.Ordinal) && t.DataContext is FileRowViewModel row && string.Equals(row.Path, "src/tabs/Empty.cs", StringComparison.Ordinal));

        Assert.Equal(("—", Labels.ContextSymbolsNoneInFile), (cell.Text, ToolTip.GetTip(cell) as string));
    });

    private static RouteAnswer Folder()
    {
        var body = GoldenFiles.Node("context-filemap", "src-tabs");
        body["entries"] = new JsonArray([.. _names.Select(static n => JsonNode.Parse($$"""{"name":"{{n}}","path":"src/tabs/{{n}}","type":"file","status":"unmapped","files":1,"features":[],"intent":null}"""))]);
        body["symbols"] = JsonNode.Parse("""{"state":"ok","reason":"graph-off","items":[],"commit":"b3f29d6","files":[{"path":"src/tabs/A.cs","symbols":[{"ref":"r1","name":"Run","kind":"method","path":"src/tabs/A.cs","startLine":1,"endLine":2,"signature":null,"exported":true}],"commit":"b3f29d6","asOfCommit":null,"state":"ok"}]}""");
        return new RouteAnswer(HttpStatusCode.OK, body.ToJsonString());
    }
}
